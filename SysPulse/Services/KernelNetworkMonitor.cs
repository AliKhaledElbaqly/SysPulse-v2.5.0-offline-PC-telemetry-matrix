// Copyright (c) 2026 @AliElbakly (alialbaqly@gmail.com). All rights reserved.
// SysPulse // PC Telemetry Matrix — 100% Built-In Windows Kernel ETW Per-Process Network Monitor
// Uses advapi32.dll Microsoft-Windows-Kernel-Network provider (TCP + UDP, IPv4 + IPv6) with zero NuGet packages.
// Activates automatically when running elevated (Administrator); falls back gracefully with zero errors otherwise.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;

namespace SysPulse.Services;

public sealed class KernelNetworkMonitor : IDisposable
{
    private const string SessionName = "SysPulse_KernelNet_Session";

    // Microsoft-Windows-Kernel-Network provider GUID: {7dd42a49-5329-4832-8dfd-43d979153a88}
    private static readonly Guid KernelNetworkProviderGuid = new("7dd42a49-5329-4832-8dfd-43d979153a88");

    private const uint WNODE_FLAG_TRACED_GUID = 0x00020000;
    private const uint EVENT_TRACE_REAL_TIME_MODE = 0x00000100;
    private const uint EVENT_TRACE_CONTROL_STOP = 1;
    private const uint EVENT_CONTROL_CODE_ENABLE_PROVIDER = 1;
    private const byte TRACE_LEVEL_INFORMATION = 4;
    private const ulong KEYWORD_IPV4_IPV6 = 0x30; // IPV4 (0x10) | IPV6 (0x20)

    private const uint PROCESS_TRACE_MODE_REAL_TIME = 0x00000100;
    private const uint PROCESS_TRACE_MODE_EVENT_RECORD = 0x10000000;
    private const uint ERROR_SUCCESS = 0;
    private const uint ERROR_ALREADY_EXISTS = 183;
    private const ulong INVALID_PROCESSTRACE_HANDLE = ulong.MaxValue;

    // Microsoft-Windows-Kernel-Network Event IDs
    private const ushort EVT_TCPV4_SEND = 10;
    private const ushort EVT_TCPV4_RECV = 11;
    private const ushort EVT_TCPV6_SEND = 26;
    private const ushort EVT_TCPV6_RECV = 27;
    private const ushort EVT_UDPV4_SEND = 42;
    private const ushort EVT_UDPV4_RECV = 43;
    private const ushort EVT_UDPV6_SEND = 58;
    private const ushort EVT_UDPV6_RECV = 59;

    private sealed class PidByteAccumulator
    {
        public long DownloadBytes;
        public long UploadBytes;
    }

    private readonly ConcurrentDictionary<int, PidByteAccumulator> _accumulators = new();
    private ulong _sessionHandle;
    private ulong _traceHandle = INVALID_PROCESSTRACE_HANDLE;
    private Thread? _processingThread;
    private EventRecordCallback? _callbackDelegate; // Prevent GC collection while native ProcessTrace runs
    private long _eventsReceived;
    private bool _isActive;
    private bool _disposed;

    public bool IsKernelExactActive => _isActive && !_disposed;
    public long TotalKernelEventsCaptured => Interlocked.Read(ref _eventsReceived);

    public static bool IsRunningAsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public bool TryStart()
    {
        if (_disposed || _isActive) return _isActive;
        if (!IsRunningAsAdministrator())
            return false;

        try
        {
            if (!StartEtwSession())
                return false;

            Guid providerGuid = KernelNetworkProviderGuid;
            uint enableErr = EnableTraceEx2(
                _sessionHandle,
                ref providerGuid,
                EVENT_CONTROL_CODE_ENABLE_PROVIDER,
                TRACE_LEVEL_INFORMATION,
                KEYWORD_IPV4_IPV6,
                0,
                0,
                IntPtr.Zero);

            if (enableErr != ERROR_SUCCESS)
            {
                StopEtwSession();
                return false;
            }

            _callbackDelegate = OnEventRecord;

            var logFile = new EVENT_TRACE_LOGFILEW
            {
                LoggerName = SessionName,
                ProcessTraceMode = PROCESS_TRACE_MODE_REAL_TIME | PROCESS_TRACE_MODE_EVENT_RECORD,
                EventRecordCallback = _callbackDelegate
            };

            _traceHandle = OpenTraceW(ref logFile);
            if (_traceHandle == INVALID_PROCESSTRACE_HANDLE || _traceHandle == 0)
            {
                _traceHandle = INVALID_PROCESSTRACE_HANDLE;
                StopEtwSession();
                return false;
            }

            _isActive = true;
            _processingThread = new Thread(RunProcessTraceLoop)
            {
                Name = "SysPulse_KernelNetETW",
                IsBackground = true
            };
            _processingThread.Start();
            return true;
        }
        catch
        {
            StopEtwSession();
            _isActive = false;
            return false;
        }
    }

    public Dictionary<int, (long DownloadBytes, long UploadBytes)> DrainPerPidCounters()
    {
        var snapshot = new Dictionary<int, (long DownloadBytes, long UploadBytes)>();
        if (!_isActive) return snapshot;

        foreach (var kv in _accumulators)
        {
            long dl = Interlocked.Exchange(ref kv.Value.DownloadBytes, 0);
            long ul = Interlocked.Exchange(ref kv.Value.UploadBytes, 0);
            if (dl > 0 || ul > 0)
            {
                snapshot[kv.Key] = (dl, ul);
            }
        }

        // Keep dictionary clean if many short-lived PIDs accumulated over hours
        if (_accumulators.Count > 512)
        {
            foreach (var kv in _accumulators)
            {
                if (Interlocked.Read(ref kv.Value.DownloadBytes) == 0 &&
                    Interlocked.Read(ref kv.Value.UploadBytes) == 0)
                {
                    _accumulators.TryRemove(kv.Key, out _);
                }
            }
        }

        return snapshot;
    }

    private bool StartEtwSession()
    {
        int structSize = Marshal.SizeOf<EVENT_TRACE_PROPERTIES>();
        int nameBytes = (SessionName.Length + 1) * 2;
        int totalSize = structSize + nameBytes + 128;

        IntPtr propsPtr = Marshal.AllocHGlobal(totalSize);
        try
        {
            ZeroMemory(propsPtr, totalSize);
            var props = CreateSessionProperties(totalSize, structSize);
            Marshal.StructureToPtr(props, propsPtr, false);

            uint err = StartTraceW(out _sessionHandle, SessionName, propsPtr);
            if (err == ERROR_ALREADY_EXISTS)
            {
                // Clean up stale session from an earlier abnormal exit, then retry once
                ZeroMemory(propsPtr, totalSize);
                props = CreateSessionProperties(totalSize, structSize);
                Marshal.StructureToPtr(props, propsPtr, false);
                ControlTraceW(0, SessionName, propsPtr, EVENT_TRACE_CONTROL_STOP);

                ZeroMemory(propsPtr, totalSize);
                props = CreateSessionProperties(totalSize, structSize);
                Marshal.StructureToPtr(props, propsPtr, false);
                err = StartTraceW(out _sessionHandle, SessionName, propsPtr);
            }

            return err == ERROR_SUCCESS;
        }
        finally
        {
            Marshal.FreeHGlobal(propsPtr);
        }
    }

    private static EVENT_TRACE_PROPERTIES CreateSessionProperties(int totalSize, int structSize)
    {
        return new EVENT_TRACE_PROPERTIES
        {
            Wnode = new WNODE_HEADER
            {
                BufferSize = (uint)totalSize,
                Flags = WNODE_FLAG_TRACED_GUID,
                ClientContext = 1 // QPC clock
            },
            BufferSize = 64,       // 64 KB per buffer
            MinimumBuffers = 4,
            MaximumBuffers = 16,
            LogFileMode = EVENT_TRACE_REAL_TIME_MODE,
            FlushTimer = 1,        // Flush every 1s for smooth live UI updates
            LoggerNameOffset = (uint)structSize
        };
    }

    private void RunProcessTraceLoop()
    {
        try
        {
            ulong[] handles = { _traceHandle };
            ProcessTrace(handles, 1, IntPtr.Zero, IntPtr.Zero);
        }
        catch
        {
            // Normal exit when session stops
        }
        finally
        {
            _isActive = false;
        }
    }

    private void OnEventRecord(IntPtr eventRecordPtr)
    {
        if (eventRecordPtr == IntPtr.Zero || _disposed) return;

        try
        {
            var record = Marshal.PtrToStructure<EVENT_RECORD>(eventRecordPtr);
            ushort id = record.EventHeader.EventDescriptor.Id;

            bool isRecv;
            bool isIpv6;
            switch (id)
            {
                case EVT_TCPV4_RECV:
                case EVT_UDPV4_RECV:
                    isRecv = true;
                    isIpv6 = false;
                    break;
                case EVT_TCPV4_SEND:
                case EVT_UDPV4_SEND:
                    isRecv = false;
                    isIpv6 = false;
                    break;
                case EVT_TCPV6_RECV:
                case EVT_UDPV6_RECV:
                    isRecv = true;
                    isIpv6 = true;
                    break;
                case EVT_TCPV6_SEND:
                case EVT_UDPV6_SEND:
                    isRecv = false;
                    isIpv6 = true;
                    break;
                default:
                    return;
            }

            int minLen = isIpv6 ? 40 : 16;
            if (record.UserData == IntPtr.Zero || record.UserDataLength < minLen)
                return;

            // Payload layout: [0..3] PID (uint32), [4..7] size (uint32), [8..] daddr, saddr
            int pid = Marshal.ReadInt32(record.UserData, 0);
            uint size = (uint)Marshal.ReadInt32(record.UserData, 4);

            if (size == 0 || size > 16_777_216) return;

            // Skip loopback traffic (127.x.x.x or ::1) so local IPC never inflates internet totals
            if (!isIpv6)
            {
                uint daddr = (uint)Marshal.ReadInt32(record.UserData, 8);
                uint saddr = (uint)Marshal.ReadInt32(record.UserData, 12);
                if ((daddr & 0xFF) == 127 || (saddr & 0xFF) == 127)
                    return;
            }
            else
            {
                if (IsLoopbackV6(record.UserData, 8) || IsLoopbackV6(record.UserData, 24))
                    return;
            }

            if (pid <= 0 && record.EventHeader.ProcessId != 0xFFFFFFFF)
                pid = (int)record.EventHeader.ProcessId;
            if (pid < 0) pid = 0;

            var acc = _accumulators.GetOrAdd(pid, _ => new PidByteAccumulator());
            if (isRecv)
                Interlocked.Add(ref acc.DownloadBytes, size);
            else
                Interlocked.Add(ref acc.UploadBytes, size);

            Interlocked.Increment(ref _eventsReceived);
        }
        catch
        {
            // Never throw inside native ETW callback
        }
    }

    private static bool IsLoopbackV6(IntPtr basePtr, int offset)
    {
        for (int i = 0; i < 15; i++)
        {
            if (Marshal.ReadByte(basePtr, offset + i) != 0)
                return false;
        }
        return Marshal.ReadByte(basePtr, offset + 15) == 1;
    }

    private void StopEtwSession()
    {
        try
        {
            if (_sessionHandle != 0)
            {
                int structSize = Marshal.SizeOf<EVENT_TRACE_PROPERTIES>();
                int totalSize = structSize + (SessionName.Length + 1) * 2 + 128;
                IntPtr propsPtr = Marshal.AllocHGlobal(totalSize);
                try
                {
                    ZeroMemory(propsPtr, totalSize);
                    var props = CreateSessionProperties(totalSize, structSize);
                    Marshal.StructureToPtr(props, propsPtr, false);
                    ControlTraceW(_sessionHandle, SessionName, propsPtr, EVENT_TRACE_CONTROL_STOP);
                }
                finally
                {
                    Marshal.FreeHGlobal(propsPtr);
                }
                _sessionHandle = 0;
            }
        }
        catch { }

        try
        {
            if (_traceHandle != INVALID_PROCESSTRACE_HANDLE && _traceHandle != 0)
            {
                CloseTrace(_traceHandle);
                _traceHandle = INVALID_PROCESSTRACE_HANDLE;
            }
        }
        catch { }
    }

    private static void ZeroMemory(IntPtr ptr, int length)
    {
        for (int i = 0; i < length; i++)
            Marshal.WriteByte(ptr, i, 0);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _isActive = false;

        StopEtwSession();

        try
        {
            _processingThread?.Join(800);
        }
        catch { }
    }

    // --- Native ETW P/Invoke Declarations (advapi32.dll) ---

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void EventRecordCallback(IntPtr eventRecord);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern uint StartTraceW(
        out ulong sessionHandle,
        string sessionName,
        IntPtr properties);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ControlTraceW(
        ulong sessionHandle,
        string sessionName,
        IntPtr properties,
        uint controlCode);

    [DllImport("advapi32.dll")]
    private static extern uint EnableTraceEx2(
        ulong traceHandle,
        ref Guid providerId,
        uint controlCode,
        byte level,
        ulong matchAnyKeyword,
        ulong matchAllKeyword,
        uint timeout,
        IntPtr enableParameters);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern ulong OpenTraceW(ref EVENT_TRACE_LOGFILEW logFile);

    [DllImport("advapi32.dll")]
    private static extern uint ProcessTrace(
        [In] ulong[] handleArray,
        uint handleCount,
        IntPtr startTime,
        IntPtr endTime);

    [DllImport("advapi32.dll")]
    private static extern uint CloseTrace(ulong traceHandle);

    [StructLayout(LayoutKind.Sequential)]
    private struct WNODE_HEADER
    {
        public uint BufferSize;
        public uint ProviderId;
        public ulong HistoricalContext;
        public long TimeStamp;
        public Guid Guid;
        public uint ClientContext;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_TRACE_PROPERTIES
    {
        public WNODE_HEADER Wnode;
        public uint BufferSize;
        public uint MinimumBuffers;
        public uint MaximumBuffers;
        public uint MaximumFileSize;
        public uint LogFileMode;
        public uint FlushTimer;
        public uint EnableFlags;
        public int AgeLimit;
        public uint NumberOfBuffers;
        public uint FreeBuffers;
        public uint EventsLost;
        public uint BuffersWritten;
        public uint LogBuffersLost;
        public uint RealTimeBuffersLost;
        public IntPtr LoggerThreadId;
        public uint LogFileNameOffset;
        public uint LoggerNameOffset;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_DESCRIPTOR
    {
        public ushort Id;
        public byte Version;
        public byte Channel;
        public byte Level;
        public byte Opcode;
        public ushort Task;
        public ulong Keyword;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_HEADER
    {
        public ushort Size;
        public ushort HeaderType;
        public ushort Flags;
        public ushort EventProperty;
        public uint ThreadId;
        public uint ProcessId;
        public long TimeStamp;
        public Guid ProviderId;
        public EVENT_DESCRIPTOR EventDescriptor;
        public ulong ProcessorTime;
        public Guid ActivityId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ETW_BUFFER_CONTEXT
    {
        public byte ProcessorNumber;
        public byte Alignment;
        public ushort LoggerId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_RECORD
    {
        public EVENT_HEADER EventHeader;
        public ETW_BUFFER_CONTEXT BufferContext;
        public ushort ExtendedDataCount;
        public ushort UserDataLength;
        public IntPtr ExtendedData;
        public IntPtr UserData;
        public IntPtr UserContext;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_TRACE_HEADER
    {
        public ushort Size;
        public ushort FieldTypeFlags;
        public uint Version;
        public uint ThreadId;
        public uint ProcessId;
        public long TimeStamp;
        public Guid Guid;
        public uint ClientContext;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_TRACE
    {
        public EVENT_TRACE_HEADER Header;
        public uint InstanceId;
        public uint ParentInstanceId;
        public Guid ParentGuid;
        public IntPtr MofData;
        public uint MofLength;
        public uint BufferContext;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEMTIME
    {
        public ushort Year;
        public ushort Month;
        public ushort DayOfWeek;
        public ushort Day;
        public ushort Hour;
        public ushort Minute;
        public ushort Second;
        public ushort Milliseconds;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct TIME_ZONE_INFORMATION
    {
        public int Bias;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string StandardName;
        public SYSTEMTIME StandardDate;
        public int StandardBias;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DaylightName;
        public SYSTEMTIME DaylightDate;
        public int DaylightBias;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TRACE_LOGFILE_HEADER
    {
        public uint BufferSize;
        public uint Version;
        public uint ProviderVersion;
        public uint NumberOfProcessors;
        public long EndTime;
        public uint TimerResolution;
        public uint MaximumFileSize;
        public uint LogFileMode;
        public uint BuffersWritten;
        public Guid LogInstanceGuid;
        public IntPtr LoggerName;
        public IntPtr LogFileName;
        public TIME_ZONE_INFORMATION TimeZone;
        public long BootTime;
        public long PerfFreq;
        public long StartTime;
        public uint ReservedFlags;
        public uint BuffersLost;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct EVENT_TRACE_LOGFILEW
    {
        public IntPtr LogFileName;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string LoggerName;
        public long CurrentTime;
        public uint BuffersRead;
        public uint ProcessTraceMode;
        public EVENT_TRACE CurrentEvent;
        public TRACE_LOGFILE_HEADER LogfileHeader;
        public IntPtr BufferCallback;
        public uint BufferSize;
        public uint Filled;
        public uint EventsLost;
        public EventRecordCallback EventRecordCallback;
        public uint IsKernelTrace;
        public IntPtr Context;
    }
}
