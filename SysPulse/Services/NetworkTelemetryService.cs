// Copyright (c) 2026 @AliElbakly (alialbaqly@gmail.com). All rights reserved.
// SysPulse // PC Telemetry Matrix — Read-Only Local NIC Telemetry (Sessions, 24h/7d/30d Buckets & Per-App Attribution)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net.NetworkInformation;
using SysPulse.Models;

namespace SysPulse.Services;

public sealed class NetworkTelemetryService : IDisposable
{
    public sealed record SampleResult(
        List<NetworkAppUsageEntry> AppDeltas,
        NetworkBucketRecord? TodayBucket,
        double CurrentMbps,
        bool IsKernelExact);

    private sealed record AppIdentity(
        string AppKey,
        string DisplayName,
        string Category,
        string AccentStart,
        string AccentEnd);

    private readonly record struct IoSnapshot(ulong ReadBytes, ulong WriteBytes, ulong OtherBytes);

    private static readonly string[] StreamingTitleKeywords =
    {
        "youtube", "twitch", "netflix", "shahid", "watch it", "watchit",
        "prime video", "disney+", "disney plus", "kick.com", "kick -",
        "crunchyroll", "spotify", "soundcloud", "anghami", "dailymotion",
        "hulu", "apple tv", "plex", "stremio", "iptv", "live stream", "livestream"
    };

    private static readonly HashSet<string> BrowserProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "brave", "msedge", "firefox", "opera", "vivaldi", "arc", "zen", "librewolf", "floorp"
    };

    private static readonly HashSet<string> StreamingAppProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "obs64", "obs32", "obs", "streamlabs obs", "streamlabs desktop", "twitchstudio",
        "vlc", "spotify", "tidal", "stremio", "plex", "plex media player", "mpv", "kodi",
        "netflix", "primevideo", "disneyplus", "twitch", "youtube music"
    };

    private static readonly HashSet<string> SystemProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "svchost", "system", "deliveryoptimization", "tiworker", "trustedinstaller",
        "msmpeng", "wuauclt", "usoclient", "searchhost", "widgets", "backgroundtaskhost",
        "winstore.app", "runtimebroker", "dashost", "lsass", "services", "wininit",
        "spoolsv", "smartscreen", "nissrv", "securityhealthservice", "compattelrunner",
        "mousocoreworker", "sedlauncher", "waasmedicagent", "syspulse"
    };

    private readonly KernelNetworkMonitor _kernelMonitor = new();
    private readonly Dictionary<int, string> _pidNameCache = new();
    private readonly Dictionary<int, IoSnapshot> _lastIoByPid = new();
    private long _lastRawRx;
    private long _lastRawTx;
    private DateTime _lastSampleUtc = DateTime.MinValue;
    private string _activeAdapterName = "Offline / No Active Adapter";
    private bool _initialized;

    public string ActiveAdapterName => _activeAdapterName;
    public bool IsKernelExactActive => _kernelMonitor.IsKernelExactActive;

    public bool StartKernelMonitorIfAvailable()
    {
        return _kernelMonitor.TryStart();
    }

    public void Dispose()
    {
        _kernelMonitor.Dispose();
    }

    public SampleResult SampleAndUpdate(
        PersistedState state,
        DateTime bootTimeUtc,
        Process[] runningProcesses,
        int foregroundPid,
        string foregroundTitle,
        Func<string, string?> resolveGameTitle)
    {
        SeedDailyHistoryIfEmpty(state);

        var (adapterName, rxBytes, txBytes) = ReadActiveAdapterCounters();
        if (!string.IsNullOrWhiteSpace(adapterName))
        {
            _activeAdapterName = adapterName;
        }

        DateTime nowUtc = DateTime.UtcNow;

        // Match or create current boot session
        string sessionId = bootTimeUtc.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);
        var currentSession = state.NetworkSessions.FirstOrDefault(s => s.SessionId == sessionId);
        bool isBrandNewSession = currentSession == null;

        long deltaRx = 0;
        long deltaTx = 0;
        double currentMbps = 0;

        if (currentSession == null)
        {
            foreach (var old in state.NetworkSessions)
                old.IsCurrent = false;

            currentSession = new NetworkSessionRecord
            {
                SessionId = sessionId,
                BootTimeUtc = bootTimeUtc,
                StartedUtc = bootTimeUtc,
                LastUpdatedUtc = nowUtc,
                AdapterName = _activeAdapterName,
                DownloadBytes = Math.Max(0, rxBytes),
                UploadBytes = Math.Max(0, txBytes),
                PeakMbps = 0,
                IsCurrent = true
            };

            state.NetworkSessions.Insert(0, currentSession);
            if (state.NetworkSessions.Count > 25)
                state.NetworkSessions.RemoveRange(25, state.NetworkSessions.Count - 25);

            // Credit initial boot traffic once so 24h/7d/30d reflects today's active session immediately
            deltaRx = Math.Max(0, rxBytes);
            deltaTx = Math.Max(0, txBytes);
        }
        else
        {
            currentSession.IsCurrent = true;
            currentSession.AdapterName = _activeAdapterName;
            currentSession.LastUpdatedUtc = nowUtc;
        }

        if (!_initialized)
        {
            _initialized = true;
            _lastRawRx = rxBytes;
            _lastRawTx = txBytes;
            _lastSampleUtc = nowUtc;

            if (!isBrandNewSession)
            {
                if (rxBytes > currentSession.DownloadBytes)
                {
                    deltaRx = rxBytes - currentSession.DownloadBytes;
                    currentSession.DownloadBytes = rxBytes;
                }
                if (txBytes > currentSession.UploadBytes)
                {
                    deltaTx = txBytes - currentSession.UploadBytes;
                    currentSession.UploadBytes = txBytes;
                }
            }
        }
        else
        {
            double elapsedSec = (nowUtc - _lastSampleUtc).TotalSeconds;
            if (elapsedSec > 0.2)
            {
                deltaRx = rxBytes >= _lastRawRx ? rxBytes - _lastRawRx : rxBytes;
                deltaTx = txBytes >= _lastRawTx ? txBytes - _lastRawTx : txBytes;

                if (deltaRx > 0) currentSession.DownloadBytes = Math.Max(currentSession.DownloadBytes + deltaRx, rxBytes);
                if (deltaTx > 0) currentSession.UploadBytes = Math.Max(currentSession.UploadBytes + deltaTx, txBytes);

                double totalDeltaBits = (deltaRx + deltaTx) * 8.0;
                double mbps = totalDeltaBits / (elapsedSec * 1_000_000.0);
                if (mbps < 100_000) // sanity bound
                {
                    currentMbps = Math.Round(mbps, 1);
                    if (currentMbps > currentSession.PeakMbps)
                        currentSession.PeakMbps = currentMbps;
                }
            }

            _lastRawRx = rxBytes;
            _lastRawTx = txBytes;
            _lastSampleUtc = nowUtc;
        }

        // Prefer 100% exact Windows Kernel ETW per-PID byte counters when elevated; otherwise fall back cleanly
        bool kernelExact = _kernelMonitor.IsKernelExactActive;
        List<NetworkAppUsageEntry> appDeltas;

        if (kernelExact)
        {
            var kernelPerPid = _kernelMonitor.DrainPerPidCounters();
            if (kernelPerPid.Count > 0)
            {
                appDeltas = BuildExactAppDeltasFromKernel(
                    kernelPerPid,
                    runningProcesses,
                    foregroundPid,
                    foregroundTitle,
                    resolveGameTitle);

                // If this was a brand-new session with pre-launch boot traffic not seen by ETW yet,
                // keep total NIC counters accurate while preserving exact live ETW attribution
                if (isBrandNewSession && (deltaRx > 0 || deltaTx > 0))
                {
                    long etwDl = appDeltas.Sum(a => a.DownloadBytes);
                    long etwUl = appDeltas.Sum(a => a.UploadBytes);
                    if (etwDl < deltaRx || etwUl < deltaTx)
                    {
                        var preLaunch = AttributeTrafficToApps(
                            runningProcesses, foregroundPid, foregroundTitle, resolveGameTitle,
                            Math.Max(0, deltaRx - etwDl), Math.Max(0, deltaTx - etwUl));
                        appDeltas.AddRange(preLaunch);
                    }
                }
            }
            else if (isBrandNewSession && (deltaRx > 0 || deltaTx > 0))
            {
                // Initial pre-launch boot bytes before ETW started
                appDeltas = AttributeTrafficToApps(
                    runningProcesses, foregroundPid, foregroundTitle, resolveGameTitle, deltaRx, deltaTx);
            }
            else
            {
                appDeltas = new List<NetworkAppUsageEntry>();
            }
        }
        else
        {
            appDeltas = AttributeTrafficToApps(
                runningProcesses,
                foregroundPid,
                foregroundTitle,
                resolveGameTitle,
                deltaRx,
                deltaTx);
        }

        NetworkBucketRecord? todayBucket = null;
        if (deltaRx > 0 || deltaTx > 0 || appDeltas.Count > 0 || state.NetworkHourlyBuckets.Count == 0)
        {
            todayBucket = RecordIntoBuckets(state, nowUtc, deltaRx, deltaTx, currentMbps, appDeltas);
        }
        else
        {
            string todayKey = nowUtc.ToLocalTime().Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            todayBucket = state.NetworkDailyBuckets.FirstOrDefault(b => b.BucketKey == todayKey);
        }

        return new SampleResult(appDeltas, todayBucket, currentMbps, kernelExact);
    }

    private List<NetworkAppUsageEntry> BuildExactAppDeltasFromKernel(
        Dictionary<int, (long DownloadBytes, long UploadBytes)> kernelPerPid,
        Process[] runningProcesses,
        int foregroundPid,
        string foregroundTitle,
        Func<string, string?> resolveGameTitle)
    {
        var streamingBrowserNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool foregroundIsStreaming = IsStreamingTitle(foregroundTitle);

        foreach (var p in runningProcesses)
        {
            try
            {
                _pidNameCache[p.Id] = p.ProcessName;
                if (BrowserProcessNames.Contains(p.ProcessName))
                {
                    if ((p.Id == foregroundPid && foregroundIsStreaming) || IsStreamingTitle(SafeGetMainTitle(p)))
                        streamingBrowserNames.Add(p.ProcessName);
                }
            }
            catch { }
        }

        if (_pidNameCache.Count > 1024)
        {
            var alive = new HashSet<int>();
            foreach (var p in runningProcesses)
            {
                try { alive.Add(p.Id); } catch { }
            }
            var stale = _pidNameCache.Keys.Where(id => !alive.Contains(id)).ToList();
            foreach (var id in stale) _pidNameCache.Remove(id);
        }

        var merged = new Dictionary<string, NetworkAppUsageEntry>(StringComparer.OrdinalIgnoreCase);

        foreach (var kv in kernelPerPid)
        {
            int pid = kv.Key;
            long dl = kv.Value.DownloadBytes;
            long ul = kv.Value.UploadBytes;
            if (dl <= 0 && ul <= 0) continue;

            string procName = _pidNameCache.TryGetValue(pid, out var cached) ? cached : "system";
            string? knownGameTitle = resolveGameTitle(procName);
            bool isBrowserStreaming = BrowserProcessNames.Contains(procName) && streamingBrowserNames.Contains(procName);
            var identity = ClassifyProcess(procName, knownGameTitle, isBrowserStreaming);

            if (!merged.TryGetValue(identity.AppKey, out var entry))
            {
                entry = new NetworkAppUsageEntry
                {
                    AppKey = identity.AppKey,
                    DisplayName = identity.DisplayName,
                    Category = identity.Category,
                    AccentStart = identity.AccentStart,
                    AccentEnd = identity.AccentEnd
                };
                merged[identity.AppKey] = entry;
            }

            entry.DownloadBytes += dl;
            entry.UploadBytes += ul;
        }

        return merged.Values.ToList();
    }

    public List<NetworkSessionRecord> GetLastThreeSessions(PersistedState state)
    {
        return state.NetworkSessions
            .OrderByDescending(s => s.StartedUtc)
            .Take(3)
            .ToList();
    }

    public NetworkRangeSummary BuildRangeSummary(PersistedState state, string rangeKey)
    {
        DateTime nowLocal = DateTime.Now;

        if (rangeKey.Equals("24H", StringComparison.OrdinalIgnoreCase))
        {
            DateTime currentHourUtc = new DateTime(
                DateTime.UtcNow.Year, DateTime.UtcNow.Month, DateTime.UtcNow.Day, DateTime.UtcNow.Hour,
                0, 0, DateTimeKind.Utc);

            var lookup = state.NetworkHourlyBuckets
                .GroupBy(b => b.BucketKey, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

            var points = new List<NetworkChartPoint>(24);
            var matchedBuckets = new List<NetworkBucketRecord>();
            long totalDl = 0;
            long totalUl = 0;
            double peak = 0;

            for (int offset = 23; offset >= 0; offset--)
            {
                DateTime slotUtc = currentHourUtc.AddHours(-offset);
                string key = slotUtc.ToString("yyyy-MM-dd HH", CultureInfo.InvariantCulture);

                if (lookup.TryGetValue(key, out var rec))
                {
                    matchedBuckets.Add(rec);
                    totalDl += rec.DownloadBytes;
                    totalUl += rec.UploadBytes;
                    if (rec.PeakMbps > peak) peak = rec.PeakMbps;

                    points.Add(new NetworkChartPoint
                    {
                        BucketStartLocal = slotUtc.ToLocalTime(),
                        IsHourly = true,
                        DownloadBytes = rec.DownloadBytes,
                        UploadBytes = rec.UploadBytes,
                        PeakMbps = rec.PeakMbps
                    });
                }
                else
                {
                    points.Add(new NetworkChartPoint
                    {
                        BucketStartLocal = slotUtc.ToLocalTime(),
                        IsHourly = true,
                        DownloadBytes = 0,
                        UploadBytes = 0,
                        PeakMbps = 0
                    });
                }
            }

            return new NetworkRangeSummary
            {
                RangeKey = "24H",
                TotalDownloadBytes = totalDl,
                TotalUploadBytes = totalUl,
                PeakMbps = Math.Round(peak, 1),
                Points = points,
                TopApps = AggregateTopApps(matchedBuckets, maxApps: 8)
            };
        }
        else
        {
            int days = rangeKey.Equals("7D", StringComparison.OrdinalIgnoreCase) ? 7 : 30;
            string normalizedKey = days == 7 ? "7D" : "30D";
            DateTime todayLocal = nowLocal.Date;

            var lookup = state.NetworkDailyBuckets
                .GroupBy(b => b.BucketKey, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

            var points = new List<NetworkChartPoint>(days);
            var matchedBuckets = new List<NetworkBucketRecord>();
            long totalDl = 0;
            long totalUl = 0;
            double peak = 0;

            for (int offset = days - 1; offset >= 0; offset--)
            {
                DateTime slotDate = todayLocal.AddDays(-offset);
                string key = slotDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

                if (lookup.TryGetValue(key, out var rec))
                {
                    matchedBuckets.Add(rec);
                    totalDl += rec.DownloadBytes;
                    totalUl += rec.UploadBytes;
                    if (rec.PeakMbps > peak) peak = rec.PeakMbps;

                    points.Add(new NetworkChartPoint
                    {
                        BucketStartLocal = slotDate,
                        IsHourly = false,
                        DownloadBytes = rec.DownloadBytes,
                        UploadBytes = rec.UploadBytes,
                        PeakMbps = rec.PeakMbps
                    });
                }
                else
                {
                    points.Add(new NetworkChartPoint
                    {
                        BucketStartLocal = slotDate,
                        IsHourly = false,
                        DownloadBytes = 0,
                        UploadBytes = 0,
                        PeakMbps = 0
                    });
                }
            }

            return new NetworkRangeSummary
            {
                RangeKey = normalizedKey,
                TotalDownloadBytes = totalDl,
                TotalUploadBytes = totalUl,
                PeakMbps = Math.Round(peak, 1),
                Points = points,
                TopApps = AggregateTopApps(matchedBuckets, maxApps: 8)
            };
        }
    }

    private void SeedDailyHistoryIfEmpty(PersistedState state)
    {
        if (state.NetworkDailyBuckets.Count > 0 || state.NetworkSessions.Count == 0)
            return;

        DateTime cutoffDate = DateTime.Today.AddDays(-34);
        foreach (var session in state.NetworkSessions)
        {
            DateTime localDay = session.LastUpdatedUtc.ToLocalTime().Date;
            if (localDay < cutoffDate) continue;

            string dayKey = localDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var bucket = state.NetworkDailyBuckets.FirstOrDefault(b => b.BucketKey == dayKey);
            if (bucket == null)
            {
                bucket = new NetworkBucketRecord
                {
                    BucketKey = dayKey,
                    BucketStartUtc = DateTime.SpecifyKind(localDay, DateTimeKind.Local).ToUniversalTime()
                };
                state.NetworkDailyBuckets.Add(bucket);
            }

            bucket.DownloadBytes += Math.Max(0, session.DownloadBytes);
            bucket.UploadBytes += Math.Max(0, session.UploadBytes);
            if (session.PeakMbps > bucket.PeakMbps)
                bucket.PeakMbps = session.PeakMbps;
        }
    }

    private NetworkBucketRecord RecordIntoBuckets(
        PersistedState state,
        DateTime nowUtc,
        long deltaRx,
        long deltaTx,
        double currentMbps,
        List<NetworkAppUsageEntry> appDeltas)
    {
        // 1. Hourly bucket (UTC key: yyyy-MM-dd HH)
        DateTime hourStartUtc = new DateTime(nowUtc.Year, nowUtc.Month, nowUtc.Day, nowUtc.Hour, 0, 0, DateTimeKind.Utc);
        string hourKey = hourStartUtc.ToString("yyyy-MM-dd HH", CultureInfo.InvariantCulture);
        var hourBucket = state.NetworkHourlyBuckets.FirstOrDefault(b => b.BucketKey == hourKey);
        if (hourBucket == null)
        {
            hourBucket = new NetworkBucketRecord
            {
                BucketKey = hourKey,
                BucketStartUtc = hourStartUtc
            };
            state.NetworkHourlyBuckets.Add(hourBucket);
        }

        ApplyDeltaToBucket(hourBucket, deltaRx, deltaTx, currentMbps, appDeltas, maxApps: 16);

        DateTime hourCutoffUtc = hourStartUtc.AddHours(-48);
        if (state.NetworkHourlyBuckets.Count > 52)
        {
            state.NetworkHourlyBuckets = state.NetworkHourlyBuckets
                .Where(b => b.BucketStartUtc >= hourCutoffUtc)
                .OrderBy(b => b.BucketStartUtc)
                .ToList();
        }

        // 2. Daily bucket (Local date key: yyyy-MM-dd)
        DateTime localDay = nowUtc.ToLocalTime().Date;
        string dayKey = localDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var dayBucket = state.NetworkDailyBuckets.FirstOrDefault(b => b.BucketKey == dayKey);
        if (dayBucket == null)
        {
            dayBucket = new NetworkBucketRecord
            {
                BucketKey = dayKey,
                BucketStartUtc = DateTime.SpecifyKind(localDay, DateTimeKind.Local).ToUniversalTime()
            };
            state.NetworkDailyBuckets.Add(dayBucket);
        }

        ApplyDeltaToBucket(dayBucket, deltaRx, deltaTx, currentMbps, appDeltas, maxApps: 22);

        DateTime dayCutoffUtc = DateTime.SpecifyKind(localDay.AddDays(-35), DateTimeKind.Local).ToUniversalTime();
        if (state.NetworkDailyBuckets.Count > 40)
        {
            state.NetworkDailyBuckets = state.NetworkDailyBuckets
                .Where(b => b.BucketStartUtc >= dayCutoffUtc)
                .OrderBy(b => b.BucketStartUtc)
                .ToList();
        }

        return dayBucket;
    }

    private static void ApplyDeltaToBucket(
        NetworkBucketRecord bucket,
        long deltaRx,
        long deltaTx,
        double currentMbps,
        List<NetworkAppUsageEntry> appDeltas,
        int maxApps)
    {
        bucket.DownloadBytes += Math.Max(0, deltaRx);
        bucket.UploadBytes += Math.Max(0, deltaTx);
        if (currentMbps > bucket.PeakMbps)
            bucket.PeakMbps = currentMbps;

        if (appDeltas.Count == 0) return;

        foreach (var d in appDeltas)
        {
            if (d.DownloadBytes <= 0 && d.UploadBytes <= 0) continue;

            var existing = bucket.Apps.FirstOrDefault(a => a.AppKey.Equals(d.AppKey, StringComparison.OrdinalIgnoreCase));
            if (existing == null)
            {
                bucket.Apps.Add(new NetworkAppUsageEntry
                {
                    AppKey = d.AppKey,
                    DisplayName = d.DisplayName,
                    Category = d.Category,
                    DownloadBytes = d.DownloadBytes,
                    UploadBytes = d.UploadBytes,
                    AccentStart = d.AccentStart,
                    AccentEnd = d.AccentEnd
                });
            }
            else
            {
                existing.DownloadBytes += d.DownloadBytes;
                existing.UploadBytes += d.UploadBytes;
                existing.DisplayName = d.DisplayName;
                existing.Category = d.Category;
            }
        }

        if (bucket.Apps.Count > maxApps)
        {
            bucket.Apps = bucket.Apps
                .OrderByDescending(a => a.DownloadBytes + a.UploadBytes)
                .Take(maxApps)
                .ToList();
        }
    }

    private static List<NetworkAppUsageEntry> AggregateTopApps(List<NetworkBucketRecord> buckets, int maxApps)
    {
        var merged = new Dictionary<string, NetworkAppUsageEntry>(StringComparer.OrdinalIgnoreCase);

        foreach (var b in buckets)
        {
            if (b.Apps == null) continue;
            foreach (var app in b.Apps)
            {
                if (!merged.TryGetValue(app.AppKey, out var acc))
                {
                    acc = new NetworkAppUsageEntry
                    {
                        AppKey = app.AppKey,
                        DisplayName = app.DisplayName,
                        Category = app.Category,
                        DownloadBytes = 0,
                        UploadBytes = 0,
                        AccentStart = app.AccentStart,
                        AccentEnd = app.AccentEnd
                    };
                    merged[app.AppKey] = acc;
                }

                acc.DownloadBytes += app.DownloadBytes;
                acc.UploadBytes += app.UploadBytes;
            }
        }

        return merged.Values
            .Where(a => a.DownloadBytes + a.UploadBytes > 0)
            .OrderByDescending(a => a.DownloadBytes + a.UploadBytes)
            .Take(maxApps)
            .ToList();
    }

    private List<NetworkAppUsageEntry> AttributeTrafficToApps(
        Process[] runningProcesses,
        int foregroundPid,
        string foregroundTitle,
        Func<string, string?> resolveGameTitle,
        long deltaRx,
        long deltaTx)
    {
        var result = new List<NetworkAppUsageEntry>();
        var activeSockets = NativeMethods.GetActiveNetworkSocketsByPid();
        var seenPids = new HashSet<int>();

        // Detect whether any browser currently has a streaming tab open (YouTube, Twitch, Netflix, Shahid, etc.)
        var streamingBrowserNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool foregroundIsStreaming = IsStreamingTitle(foregroundTitle);

        foreach (var p in runningProcesses)
        {
            try
            {
                if (BrowserProcessNames.Contains(p.ProcessName))
                {
                    if ((p.Id == foregroundPid && foregroundIsStreaming) ||
                        IsStreamingTitle(SafeGetMainTitle(p)))
                    {
                        streamingBrowserNames.Add(p.ProcessName);
                    }
                }
            }
            catch { }
        }

        var groupedWeights = new Dictionary<string, (AppIdentity Identity, double RxWeight, double TxWeight)>(StringComparer.OrdinalIgnoreCase);

        foreach (var proc in runningProcesses)
        {
            int pid;
            string procName;
            try
            {
                pid = proc.Id;
                procName = proc.ProcessName;
            }
            catch
            {
                continue;
            }

            seenPids.Add(pid);

            bool hasSocket = activeSockets.TryGetValue(pid, out var sock);
            string? knownGameTitle = resolveGameTitle(procName);
            bool isRunningGame = knownGameTitle != null;

            // Update I/O snapshot for connected processes & running games
            ulong dRead = 0, dWrite = 0, dOther = 0;
            if ((hasSocket || isRunningGame) && NativeMethods.TryGetProcessIoCounters(pid, out var io))
            {
                var snap = new IoSnapshot(io.ReadTransferCount, io.WriteTransferCount, io.OtherTransferCount);
                if (_lastIoByPid.TryGetValue(pid, out var prev))
                {
                    dRead = snap.ReadBytes >= prev.ReadBytes ? snap.ReadBytes - prev.ReadBytes : 0;
                    dWrite = snap.WriteBytes >= prev.WriteBytes ? snap.WriteBytes - prev.WriteBytes : 0;
                    dOther = snap.OtherBytes >= prev.OtherBytes ? snap.OtherBytes - prev.OtherBytes : 0;
                }
                _lastIoByPid[pid] = snap;
            }

            if (deltaRx <= 0 && deltaTx <= 0)
                continue;

            // Only attribute network traffic to processes with active remote TCP/UDP sockets (or active online games)
            if (!hasSocket && !isRunningGame)
                continue;

            bool isBrowserStreaming = BrowserProcessNames.Contains(procName) && streamingBrowserNames.Contains(procName);
            var identity = ClassifyProcess(procName, knownGameTitle, isBrowserStreaming);

            // Calculate physically bounded weight combining active sockets + socket/device I/O delta
            double socketScore = (sock.EstablishedTcpCount * 5.0) + (Math.Min(sock.ActiveUdpCount, 10) * 2.5);
            if (isRunningGame && socketScore < 4.0) socketScore = 4.0;

            double rxIoSignal = Math.Sqrt(dOther + (dWrite * 0.45) + (dRead * 0.15));
            double txIoSignal = Math.Sqrt(dOther + (dRead * 0.45) + (dWrite * 0.15));

            // Cap extreme local disk bursts so one disk-heavy app cannot swallow unrelated network traffic
            rxIoSignal = Math.Min(rxIoSignal, 3500.0);
            txIoSignal = Math.Min(txIoSignal, 3500.0);

            double rxWeight = socketScore + (rxIoSignal * 0.18);
            double txWeight = socketScore + (txIoSignal * 0.18);

            if (pid == foregroundPid || isRunningGame || identity.Category == "STREAMING")
            {
                rxWeight *= 1.45;
                txWeight *= 1.35;
            }

            if (identity.Category == "SYSTEM")
            {
                // System background sockets shouldn't overshadow active user apps unless system I/O is genuinely active
                rxWeight *= (dOther + dWrite > 65536) ? 0.85 : 0.35;
                txWeight *= (dOther + dRead > 65536) ? 0.85 : 0.35;
            }

            if (groupedWeights.TryGetValue(identity.AppKey, out var existing))
            {
                groupedWeights[identity.AppKey] = (existing.Identity, existing.RxWeight + rxWeight, existing.TxWeight + txWeight);
            }
            else
            {
                groupedWeights[identity.AppKey] = (identity, rxWeight, txWeight);
            }
        }

        // Prune exited PIDs from I/O cache
        if (_lastIoByPid.Count > seenPids.Count + 64)
        {
            var dead = _lastIoByPid.Keys.Where(id => !seenPids.Contains(id)).ToList();
            foreach (var id in dead) _lastIoByPid.Remove(id);
        }

        if (deltaRx <= 0 && deltaTx <= 0)
            return result;

        if (groupedWeights.Count == 0)
        {
            result.Add(new NetworkAppUsageEntry
            {
                AppKey = "system:windows",
                DisplayName = "Windows System",
                Category = "SYSTEM",
                DownloadBytes = Math.Max(0, deltaRx),
                UploadBytes = Math.Max(0, deltaTx),
                AccentStart = "#64748B",
                AccentEnd = "#475569"
            });
            return result;
        }

        double totalRxW = groupedWeights.Values.Sum(v => v.RxWeight);
        double totalTxW = groupedWeights.Values.Sum(v => v.TxWeight);
        if (totalRxW <= 0) totalRxW = 1;
        if (totalTxW <= 0) totalTxW = 1;

        foreach (var entry in groupedWeights.Values)
        {
            long appRx = deltaRx > 0 ? (long)Math.Round(deltaRx * (entry.RxWeight / totalRxW)) : 0;
            long appTx = deltaTx > 0 ? (long)Math.Round(deltaTx * (entry.TxWeight / totalTxW)) : 0;
            if (appRx <= 0 && appTx <= 0) continue;

            result.Add(new NetworkAppUsageEntry
            {
                AppKey = entry.Identity.AppKey,
                DisplayName = entry.Identity.DisplayName,
                Category = entry.Identity.Category,
                DownloadBytes = appRx,
                UploadBytes = appTx,
                AccentStart = entry.Identity.AccentStart,
                AccentEnd = entry.Identity.AccentEnd
            });
        }

        return result;
    }

    private static AppIdentity ClassifyProcess(string procName, string? knownGameTitle, bool isBrowserStreaming)
    {
        if (isBrowserStreaming || StreamingAppProcesses.Contains(procName))
        {
            return new AppIdentity("streaming", "Streaming", "STREAMING", "#EC4899", "#F43F5E");
        }

        if (!string.IsNullOrWhiteSpace(knownGameTitle))
        {
            return new AppIdentity($"game:{knownGameTitle.ToLowerInvariant()}", knownGameTitle, "GAME", "#8B5CF6", "#EC4899");
        }

        string lower = procName.ToLowerInvariant();
        return lower switch
        {
            // Browsers
            "chrome" => new AppIdentity("browser:chrome", "Google Chrome", "BROWSER", "#3B82F6", "#06B6D4"),
            "brave" => new AppIdentity("browser:brave", "Brave Browser", "BROWSER", "#F97316", "#F59E0B"),
            "msedge" => new AppIdentity("browser:edge", "Microsoft Edge", "BROWSER", "#0EA5E9", "#10B981"),
            "firefox" => new AppIdentity("browser:firefox", "Mozilla Firefox", "BROWSER", "#F97316", "#EF4444"),
            "opera" => new AppIdentity("browser:opera", "Opera Browser", "BROWSER", "#EF4444", "#BE123C"),
            "vivaldi" => new AppIdentity("browser:vivaldi", "Vivaldi Browser", "BROWSER", "#EF4444", "#F43F5E"),
            "arc" => new AppIdentity("browser:arc", "Arc Browser", "BROWSER", "#6366F1", "#9333EA"),
            "zen" => new AppIdentity("browser:zen", "Zen Browser", "BROWSER", "#8B5CF6", "#06B6D4"),
            "librewolf" => new AppIdentity("browser:librewolf", "LibreWolf", "BROWSER", "#0284C7", "#38BDF8"),
            "floorp" => new AppIdentity("browser:floorp", "Floorp Browser", "BROWSER", "#3B82F6", "#6366F1"),

            // Game Platforms & Downloaders
            "steam" or "steamwebhelper" or "steamservice" => new AppIdentity("launcher:steam", "Steam", "GAME", "#38BDF8", "#2563EB"),
            "epicgameslauncher" or "epicwebhelper" => new AppIdentity("launcher:epic", "Epic Games", "GAME", "#64748B", "#334155"),
            "riotclientservices" or "riotclientux" or "riotclientuxrender" => new AppIdentity("launcher:riot", "Riot Client", "GAME", "#F43F5E", "#BE123C"),
            "battle.net" or "agent" => new AppIdentity("launcher:battlenet", "Battle.net", "GAME", "#3B82F6", "#1D4ED8"),
            "eadesktop" or "eabackgroundservice" => new AppIdentity("launcher:ea", "EA App", "GAME", "#F97316", "#EA580C"),
            "xboxpcapp" or "gamingservices" => new AppIdentity("launcher:xbox", "Xbox App", "GAME", "#10B981", "#059669"),
            "upc" or "ubisoftconnect" => new AppIdentity("launcher:ubisoft", "Ubisoft Connect", "GAME", "#38BDF8", "#1E3A8A"),

            // Chat, Downloads, Cloud & Dev Apps
            "discord" or "discordptb" or "discordcanary" => new AppIdentity("app:discord", "Discord", "APP", "#6366F1", "#8B5CF6"),
            "telegram" => new AppIdentity("app:telegram", "Telegram", "APP", "#38BDF8", "#0284C7"),
            "whatsapp" => new AppIdentity("app:whatsapp", "WhatsApp", "APP", "#22C55E", "#15803D"),
            "ms-teams" or "teams" => new AppIdentity("app:teams", "Microsoft Teams", "APP", "#6366F1", "#4F46E5"),
            "zoom" => new AppIdentity("app:zoom", "Zoom", "APP", "#3B82F6", "#2563EB"),
            "slack" => new AppIdentity("app:slack", "Slack", "APP", "#A855F7", "#7E22CE"),
            "idman" => new AppIdentity("app:idm", "Internet Download Manager", "APP", "#10B981", "#06B6D4"),
            "qbittorrent" => new AppIdentity("app:qbittorrent", "qBittorrent", "APP", "#38BDF8", "#1D4ED8"),
            "utorrent" or "bittorrent" => new AppIdentity("app:torrent", "BitTorrent", "APP", "#22C55E", "#16A34A"),
            "fdm" => new AppIdentity("app:fdm", "Free Download Manager", "APP", "#06B6D4", "#0284C7"),
            "onedrive" => new AppIdentity("app:onedrive", "OneDrive", "APP", "#0EA5E9", "#2563EB"),
            "googledrivefs" => new AppIdentity("app:gdrive", "Google Drive", "APP", "#10B981", "#3B82F6"),
            "dropbox" => new AppIdentity("app:dropbox", "Dropbox", "APP", "#3B82F6", "#1D4ED8"),
            "code" => new AppIdentity("app:vscode", "VS Code", "APP", "#0EA5E9", "#2563EB"),
            "cursor" => new AppIdentity("app:cursor", "Cursor", "APP", "#8B5CF6", "#06B6D4"),
            "devenv" => new AppIdentity("app:vs", "Visual Studio", "APP", "#8B5CF6", "#6D28D9"),

            _ when SystemProcessNames.Contains(procName) =>
                new AppIdentity("system:windows", "Windows System", "SYSTEM", "#64748B", "#475569"),

            _ => new AppIdentity(
                $"app:{lower}",
                FormatFriendlyFallbackName(procName),
                "APP",
                "#06B6D4",
                "#3B82F6")
        };
    }

    private static string FormatFriendlyFallbackName(string procName)
    {
        if (string.IsNullOrWhiteSpace(procName)) return "App";
        string clean = procName.Replace('_', ' ').Replace('-', ' ').Trim();
        if (clean.Length == 0) return procName;
        return char.ToUpperInvariant(clean[0]) + (clean.Length > 1 ? clean[1..] : "");
    }

    private static bool IsStreamingTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return false;
        string lower = title.ToLowerInvariant();
        foreach (var kw in StreamingTitleKeywords)
        {
            if (lower.Contains(kw, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static string SafeGetMainTitle(Process p)
    {
        try { return p.MainWindowTitle ?? ""; }
        catch { return ""; }
    }

    private static (string AdapterName, long RxBytes, long TxBytes) ReadActiveAdapterCounters()
    {
        try
        {
            var interfaces = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                .ToList();

            if (interfaces.Count == 0)
                return ("No Active Network Adapter", 0, 0);

            // Prefer primary physical Ethernet / Wi-Fi with the highest cumulative IPv4+IPv6 bytes
            var ranked = interfaces
                .Select(nic =>
                {
                    var stats = nic.GetIPStatistics();
                    long total = stats.BytesReceived + stats.BytesSent;
                    bool isVirtual = nic.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase) ||
                                     nic.Description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase) ||
                                     nic.Description.Contains("Loopback", StringComparison.OrdinalIgnoreCase) ||
                                     nic.Description.Contains("Pseudo", StringComparison.OrdinalIgnoreCase) ||
                                     nic.Description.Contains("WSL", StringComparison.OrdinalIgnoreCase);
                    return (nic, stats, total, isVirtual);
                })
                .OrderBy(x => x.isVirtual ? 1 : 0)
                .ThenByDescending(x => x.total)
                .ToList();

            var primary = ranked[0];
            long totalRx = ranked.Where(x => !x.isVirtual).Sum(x => x.stats.BytesReceived);
            long totalTx = ranked.Where(x => !x.isVirtual).Sum(x => x.stats.BytesSent);

            if (totalRx == 0 && totalTx == 0)
            {
                totalRx = primary.stats.BytesReceived;
                totalTx = primary.stats.BytesSent;
            }

            return (primary.nic.Description, totalRx, totalTx);
        }
        catch
        {
            return ("Network Interface", 0, 0);
        }
    }
}
