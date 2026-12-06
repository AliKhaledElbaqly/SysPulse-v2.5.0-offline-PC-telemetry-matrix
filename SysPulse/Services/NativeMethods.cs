// Copyright (c) 2026 @AliElbakly (alialbaqly@gmail.com). All rights reserved.
// SysPulse // PC Telemetry Matrix — Native Win32 & Event Log P/Invoke Layer

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace SysPulse.Services;

internal static class NativeMethods
{
    // --- Dark Window Title Bar (Windows 10 2004+ / Windows 11) ---
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMWA_CAPTION_COLOR = 35;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static void EnableDarkTitleBar(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        int dark = 1;
        if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int)) != 0)
        {
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref dark, sizeof(int));
        }

        // Caption background: #09090B (COLORREF is 0x00BBGGRR)
        int captionColor = 0x000B0909;
        DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref captionColor, sizeof(int));

        // Subtle dark border: #27272A
        int borderColor = 0x002A2727;
        DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref borderColor, sizeof(int));
    }

    // --- Idle Time (GetLastInputInfo) ---
    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO
    {
        public uint cbSize;
        public uint dwTime;
    }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

    public static TimeSpan GetIdleTime()
    {
        var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref info))
            return TimeSpan.Zero;

        uint tickCount = unchecked((uint)Environment.TickCount64);
        uint elapsedMs = unchecked(tickCount - info.dwTime);
        return TimeSpan.FromMilliseconds(elapsedMs);
    }

    // --- Foreground Window & Process Info ---
    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    public static string GetWindowTitle(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero) return string.Empty;
        int len = GetWindowTextLength(hWnd);
        if (len <= 0) return string.Empty;
        var sb = new StringBuilder(len + 1);
        GetWindowText(hWnd, sb, sb.Capacity);
        return sb.ToString();
    }

    // --- QueryFullProcessImageName (works even for elevated/protected processes more gracefully than MainModule) ---
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    public static string? TryGetProcessExecutablePath(int pid)
    {
        IntPtr handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            uint capacity = 1024;
            var sb = new StringBuilder((int)capacity);
            if (QueryFullProcessImageName(handle, 0, sb, ref capacity))
            {
                return sb.ToString();
            }
            return null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    // --- Windows Event Log API (wevtapi.dll) — 100% Built-In, Zero NuGet ---
    public const uint EvtQueryChannelPath = 0x1;
    public const uint EvtQueryReverseDirection = 0x200;
    public const int EvtRenderEventXml = 1;
    public const int ERROR_INSUFFICIENT_BUFFER = 122;
    public const int ERROR_NO_MORE_ITEMS = 259;

    [DllImport("wevtapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr EvtQuery(
        IntPtr session,
        string path,
        string query,
        uint flags);

    [DllImport("wevtapi.dll", SetLastError = true)]
    public static extern bool EvtNext(
        IntPtr resultSet,
        int eventArraySize,
        [Out] IntPtr[] eventArray,
        int timeout,
        uint flags,
        out int returned);

    [DllImport("wevtapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool EvtRender(
        IntPtr context,
        IntPtr fragment,
        int flags,
        int bufferSize,
        [Out] byte[]? buffer,
        out int bufferUsed,
        out int propertyCount);

    [DllImport("wevtapi.dll", SetLastError = true)]
    public static extern bool EvtClose(IntPtr handle);

    // --- Bring existing window to foreground (single-instance activation) ---
    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    public const int SW_RESTORE = 9;

    // --- Per-Process Network Sockets (iphlpapi.dll) & Process I/O Counters (kernel32.dll) — Zero Admin, Zero NuGet ---
    private const int AF_INET = 2;
    private const int AF_INET6 = 23;
    private const int TCP_TABLE_OWNER_PID_ALL = 5;
    private const int UDP_TABLE_OWNER_PID = 1;
    private const uint MIB_TCP_STATE_ESTAB = 5;

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(
        IntPtr pTcpTable,
        ref int pdwSize,
        bool bOrder,
        int ulAf,
        int tableClass,
        uint reserved);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedUdpTable(
        IntPtr pUdpTable,
        ref int pdwSize,
        bool bOrder,
        int ulAf,
        int tableClass,
        uint reserved);

    [StructLayout(LayoutKind.Sequential)]
    public struct IO_COUNTERS
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessIoCounters(IntPtr hProcess, out IO_COUNTERS lpIoCounters);

    public readonly record struct PidSocketStats(int EstablishedTcpCount, int ActiveUdpCount);

    public static bool TryGetProcessIoCounters(int pid, out IO_COUNTERS counters)
    {
        counters = default;
        if (pid <= 4) return false;
        IntPtr handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle == IntPtr.Zero) return false;
        try
        {
            return GetProcessIoCounters(handle, out counters);
        }
        catch
        {
            return false;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    public static Dictionary<int, PidSocketStats> GetActiveNetworkSocketsByPid()
    {
        var tcpCounts = new Dictionary<int, int>();
        var udpCounts = new Dictionary<int, int>();

        ReadTcpV4(tcpCounts);
        ReadTcpV6(tcpCounts);
        ReadUdpV4(udpCounts);
        ReadUdpV6(udpCounts);

        var result = new Dictionary<int, PidSocketStats>();
        foreach (var kv in tcpCounts)
        {
            udpCounts.TryGetValue(kv.Key, out int udp);
            result[kv.Key] = new PidSocketStats(kv.Value, udp);
        }
        foreach (var kv in udpCounts)
        {
            if (!result.ContainsKey(kv.Key))
            {
                result[kv.Key] = new PidSocketStats(0, kv.Value);
            }
        }
        return result;
    }

    private static void ReadTcpV4(Dictionary<int, int> counts)
    {
        int size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_ALL, 0);
        if (size <= 4) return;

        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (GetExtendedTcpTable(buffer, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_ALL, 0) != 0)
                return;

            int numEntries = Marshal.ReadInt32(buffer);
            IntPtr rowPtr = IntPtr.Add(buffer, 4);
            const int rowSize = 24;

            for (int i = 0; i < numEntries; i++)
            {
                uint state = (uint)Marshal.ReadInt32(rowPtr, 0);
                uint remoteAddr = (uint)Marshal.ReadInt32(rowPtr, 12);
                int pid = Marshal.ReadInt32(rowPtr, 20);

                // Count active remote connections (exclude loopback 127.x.x.x and unspecified 0.0.0.0)
                if (state == MIB_TCP_STATE_ESTAB && pid > 0 && remoteAddr != 0 && (remoteAddr & 0xFF) != 127)
                {
                    counts[pid] = counts.TryGetValue(pid, out int c) ? c + 1 : 1;
                }

                rowPtr = IntPtr.Add(rowPtr, rowSize);
            }
        }
        catch { }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static void ReadTcpV6(Dictionary<int, int> counts)
    {
        int size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, false, AF_INET6, TCP_TABLE_OWNER_PID_ALL, 0);
        if (size <= 4) return;

        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (GetExtendedTcpTable(buffer, ref size, false, AF_INET6, TCP_TABLE_OWNER_PID_ALL, 0) != 0)
                return;

            int numEntries = Marshal.ReadInt32(buffer);
            IntPtr rowPtr = IntPtr.Add(buffer, 4);
            const int rowSize = 56;
            byte[] remoteAddr = new byte[16];

            for (int i = 0; i < numEntries; i++)
            {
                uint state = (uint)Marshal.ReadInt32(rowPtr, 48);
                int pid = Marshal.ReadInt32(rowPtr, 52);

                if (state == MIB_TCP_STATE_ESTAB && pid > 0)
                {
                    Marshal.Copy(IntPtr.Add(rowPtr, 24), remoteAddr, 0, 16);
                    if (!IsIpv6LoopbackOrZero(remoteAddr))
                    {
                        counts[pid] = counts.TryGetValue(pid, out int c) ? c + 1 : 1;
                    }
                }

                rowPtr = IntPtr.Add(rowPtr, rowSize);
            }
        }
        catch { }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static void ReadUdpV4(Dictionary<int, int> counts)
    {
        int size = 0;
        GetExtendedUdpTable(IntPtr.Zero, ref size, false, AF_INET, UDP_TABLE_OWNER_PID, 0);
        if (size <= 4) return;

        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (GetExtendedUdpTable(buffer, ref size, false, AF_INET, UDP_TABLE_OWNER_PID, 0) != 0)
                return;

            int numEntries = Marshal.ReadInt32(buffer);
            IntPtr rowPtr = IntPtr.Add(buffer, 4);
            const int rowSize = 12;

            for (int i = 0; i < numEntries; i++)
            {
                uint localAddr = (uint)Marshal.ReadInt32(rowPtr, 0);
                int pid = Marshal.ReadInt32(rowPtr, 8);
                if (pid > 4 && (localAddr & 0xFF) != 127)
                {
                    counts[pid] = counts.TryGetValue(pid, out int c) ? c + 1 : 1;
                }
                rowPtr = IntPtr.Add(rowPtr, rowSize);
            }
        }
        catch { }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static void ReadUdpV6(Dictionary<int, int> counts)
    {
        int size = 0;
        GetExtendedUdpTable(IntPtr.Zero, ref size, false, AF_INET6, UDP_TABLE_OWNER_PID, 0);
        if (size <= 4) return;

        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (GetExtendedUdpTable(buffer, ref size, false, AF_INET6, UDP_TABLE_OWNER_PID, 0) != 0)
                return;

            int numEntries = Marshal.ReadInt32(buffer);
            IntPtr rowPtr = IntPtr.Add(buffer, 4);
            const int rowSize = 28;
            byte[] localAddr = new byte[16];

            for (int i = 0; i < numEntries; i++)
            {
                int pid = Marshal.ReadInt32(rowPtr, 24);
                if (pid > 4)
                {
                    Marshal.Copy(rowPtr, localAddr, 0, 16);
                    if (!IsIpv6Loopback(localAddr))
                    {
                        counts[pid] = counts.TryGetValue(pid, out int c) ? c + 1 : 1;
                    }
                }
                rowPtr = IntPtr.Add(rowPtr, rowSize);
            }
        }
        catch { }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static bool IsIpv6LoopbackOrZero(byte[] addr)
    {
        for (int i = 0; i < 15; i++)
        {
            if (addr[i] != 0) return false;
        }
        return addr[15] == 0 || addr[15] == 1;
    }

    private static bool IsIpv6Loopback(byte[] addr)
    {
        for (int i = 0; i < 15; i++)
        {
            if (addr[i] != 0) return false;
        }
        return addr[15] == 1;
    }
}
