// Copyright (c) 2026 @AliElbakly (alialbaqly@gmail.com). All rights reserved.
// SysPulse // PC Telemetry Matrix — Central Offline Telemetry Orchestrator

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Microsoft.Win32;
using SysPulse.Models;

namespace SysPulse.Services;

public sealed class TelemetryOrchestrator : IDisposable
{
    private readonly object _lock = new();
    private readonly StorageService _storage = new();
    private readonly PowerEventService _powerService = new();
    private readonly NetworkTelemetryService _networkService = new();
    private readonly GameTrackerService _gameService = new();
    private readonly BrowserTrackerService _browserService = new();
    private UsageAuditLogger? _usageAuditLogger;

    private PersistedState _state = new();
    private BootInfo _cachedBoot = new();
    private ShutdownInfo _cachedShutdown = new();
    private string _cachedOsBadge = "WINDOWS";
    private DateTime _bootTimeUtc;

    private string _lastForegroundKey = "";
    private DateTime _lastForegroundLoggedUtc = DateTime.MinValue;
    private HashSet<string> _knownVisibleApps = new(StringComparer.OrdinalIgnoreCase);
    private bool _appSnapshotSeeded;
    private DateTime _lastSaveUtc = DateTime.MinValue;
    private System.Threading.Timer? _pollTimer;
    private bool _disposed;

    public event Action<TelemetrySnapshot>? SnapshotUpdated;

    public string DataDirectory => _storage.DataDirectory;
    public string UsageLogsDirectory => _usageAuditLogger?.LogsDirectory ?? System.IO.Path.Combine(_storage.DataDirectory, "UsageLogs");
    public string AppsAuditCsvPath => _usageAuditLogger?.AppsAuditFilePath ?? System.IO.Path.Combine(UsageLogsDirectory, "internet_apps_audit.csv");
    public bool IsKernelNetworkExact => _networkService.IsKernelExactActive;

    public void Initialize()
    {
        lock (_lock)
        {
            _state = _storage.Load();
            _state.Settings.Language = LocalizationService.NormalizeLanguage(_state.Settings.Language);
            LocalizationService.CurrentLanguage = _state.Settings.Language;
            _state.Settings.StartWithWindows = StartupManager.IsEnabled();
            _cachedOsBadge = _powerService.GetOsBadge();
            _bootTimeUtc = _powerService.GetSystemBootTimeUtc();

            var (boot, shutdown) = _powerService.ReadPowerLifecycle();
            _cachedBoot = boot;
            _cachedShutdown = ApplyLocalShutdownFallback(shutdown, _cachedBoot.BootTime);

            _gameService.InitializeDiscovery(_state);
            _usageAuditLogger = new UsageAuditLogger(_storage.DataDirectory);
            _networkService.StartKernelMonitorIfAvailable();

            // Seed extended activity log with recent real Windows System events (deduplicated by ID)
            SeedSystemEventsInternal(40);

            AddActivityInternal(new ActivityEventRecord
            {
                TimestampUtc = DateTime.UtcNow,
                Title = "SysPulse Telemetry Online",
                Detail = $"100% offline monitoring active ({_state.Activities.Count} historical logs loaded)",
                Badge = "MATRIX",
                Category = "SYSTEM"
            });

            _storage.Save(_state);
            _lastSaveUtc = DateTime.UtcNow;
        }

        // Hook Windows session, power, and shutdown lifecycle events
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionEnding += OnSessionEnding;

        // Poll every 2.5 seconds in the background
        _pollTimer = new System.Threading.Timer(_ => PollTick(), null, TimeSpan.FromMilliseconds(400), TimeSpan.FromMilliseconds(2500));
    }

    public AppSettings GetSettings()
    {
        lock (_lock)
        {
            return new AppSettings
            {
                StartWithWindows = StartupManager.IsEnabled(),
                MinimizeToTrayOnClose = _state.Settings.MinimizeToTrayOnClose,
                MaxActivityHistory = _state.Settings.MaxActivityHistory,
                Language = LocalizationService.NormalizeLanguage(_state.Settings.Language)
            };
        }
    }

    public void UpdateLanguage(string language)
    {
        string normalized = LocalizationService.NormalizeLanguage(language);
        LocalizationService.CurrentLanguage = normalized;
        lock (_lock)
        {
            _state.Settings.Language = normalized;
            _storage.Save(_state);
        }
    }

    public bool UpdateSettings(bool startWithWindows, bool minimizeToTray)
    {
        bool startupOk = StartupManager.SetEnabled(startWithWindows);
        lock (_lock)
        {
            _state.Settings.StartWithWindows = StartupManager.IsEnabled();
            _state.Settings.MinimizeToTrayOnClose = minimizeToTray;
            AddActivityInternal(new ActivityEventRecord
            {
                TimestampUtc = DateTime.UtcNow,
                Title = "Settings Updated",
                Detail = $"Auto-start: {(_state.Settings.StartWithWindows ? "ON" : "OFF")} • Tray mode: {(minimizeToTray ? "ON" : "OFF")}",
                Badge = "CONFIG",
                Category = "SYSTEM"
            });
            _storage.Save(_state);
        }
        return startupOk;
    }

    public void AddCustomGame(string exePathOrName, string title, string platform)
    {
        lock (_lock)
        {
            _gameService.AddCustomGame(_state, exePathOrName, title, platform);
            AddActivityInternal(new ActivityEventRecord
            {
                TimestampUtc = DateTime.UtcNow,
                Title = $"Custom Game Registered: {title}",
                Detail = $"Tracking process '{System.IO.Path.GetFileNameWithoutExtension(exePathOrName)}' ({platform})",
                Badge = "GAME_ADD",
                Category = "PROC"
            });
            _storage.Save(_state);
        }
        SnapshotUpdated?.Invoke(ForceRefresh(rescanEventLog: false));
    }

    public void ClearActivityLog()
    {
        lock (_lock)
        {
            _state.Activities.Clear();
            AddActivityInternal(new ActivityEventRecord
            {
                TimestampUtc = DateTime.UtcNow,
                Title = "Activity Log Cleared",
                Detail = "Local telemetry timeline reset by user",
                Badge = "MATRIX",
                Category = "SYSTEM"
            });
            _storage.Save(_state);
        }
        SnapshotUpdated?.Invoke(ForceRefresh(rescanEventLog: false));
    }

    public string ExportCurrentTelemetry()
    {
        var snap = ForceRefresh(rescanEventLog: false);
        return _storage.ExportSnapshotJson(snap);
    }

    public void FlushAuditLogsNow()
    {
        lock (_lock)
        {
            string todayKey = DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var todayBucket = _state.NetworkDailyBuckets.FirstOrDefault(b => b.BucketKey == todayKey);
            _usageAuditLogger?.FlushAll(todayBucket, _networkService.IsKernelExactActive, "MANUAL_FLUSH");
        }
    }

    public TelemetrySnapshot ForceRefresh(bool rescanEventLog = true)
    {
        lock (_lock)
        {
            if (rescanEventLog)
            {
                var (boot, shutdown) = _powerService.ReadPowerLifecycle();
                _cachedBoot = boot;
                _cachedShutdown = ApplyLocalShutdownFallback(shutdown, _cachedBoot.BootTime);
                SeedSystemEventsInternal(30);
            }

            var snapshot = SampleInternal(forceSave: true);
            return snapshot;
        }
    }

    private void PollTick()
    {
        if (_disposed) return;
        TelemetrySnapshot? snapshot = null;
        lock (_lock)
        {
            if (_disposed) return;
            snapshot = SampleInternal(forceSave: false);
        }
        if (snapshot != null)
        {
            SnapshotUpdated?.Invoke(snapshot);
        }
    }

    private TelemetrySnapshot SampleInternal(bool forceSave)
    {
        Process[] procs = Process.GetProcesses();
        try
        {
            // Foreground window tracking
            IntPtr fgHwnd = NativeMethods.GetForegroundWindow();
            int fgPid = 0;
            string fgTitle = "";
            if (fgHwnd != IntPtr.Zero)
            {
                NativeMethods.GetWindowThreadProcessId(fgHwnd, out uint rawPid);
                fgPid = (int)rawPid;
                fgTitle = NativeMethods.GetWindowTitle(fgHwnd);
            }

            TrackForegroundWindowSwitch(procs, fgPid, fgTitle);
            TrackVisibleDesktopApps(procs);

            // Network telemetry (sessions + 24h/7d/30d buckets + Kernel ETW exact or smart fallback + CSV audit logs)
            var netSample = _networkService.SampleAndUpdate(
                _state,
                _bootTimeUtc,
                procs,
                fgPid,
                fgTitle,
                _gameService.TryResolveGameTitle);

            if (_usageAuditLogger != null)
            {
                var surgeAlerts = _usageAuditLogger.RecordTick(
                    netSample.AppDeltas,
                    netSample.TodayBucket,
                    netSample.CurrentMbps,
                    netSample.IsKernelExact);
                foreach (var alert in surgeAlerts)
                    AddActivityInternal(alert);
            }

            // Game tracking
            var gameEvents = _gameService.SampleRunningGames(_state, procs);
            foreach (var ge in gameEvents)
                AddActivityInternal(ge);

            // Browser tracking
            var browserInfo = _browserService.Sample(_state, procs, fgPid, fgTitle);

            // Update boot relative time
            _cachedBoot.RelativeTime = PowerEventService.FormatRelativeAgo(DateTime.Now - _cachedBoot.BootTime);

            // Save every 15 seconds or on demand
            if (forceSave || (DateTime.UtcNow - _lastSaveUtc).TotalSeconds >= 15)
            {
                _storage.Save(_state);
                _lastSaveUtc = DateTime.UtcNow;
            }

            var (topGames, weeklyGaming) = _gameService.GetSummary(_state);
            var netSessions = _networkService.GetLastThreeSessions(_state);
            var net24h = _networkService.BuildRangeSummary(_state, "24H");
            var net7d = _networkService.BuildRangeSummary(_state, "7D");
            var net30d = _networkService.BuildRangeSummary(_state, "30D");

            return new TelemetrySnapshot
            {
                HostName = Environment.MachineName,
                OsBadge = _cachedOsBadge,
                CurrentUser = Environment.UserName,
                SyncedAt = DateTime.Now,
                Boot = new BootInfo
                {
                    BootTime = _cachedBoot.BootTime,
                    DisplayTime = _cachedBoot.DisplayTime,
                    RelativeTime = _cachedBoot.RelativeTime,
                    DateText = _cachedBoot.DateText,
                    Badge = _cachedBoot.Badge
                },
                Shutdown = new ShutdownInfo
                {
                    ShutdownTime = _cachedShutdown.ShutdownTime,
                    DisplayTime = _cachedShutdown.DisplayTime,
                    OffDurationText = _cachedShutdown.OffDurationText,
                    DateText = _cachedShutdown.DateText,
                    Badge = _cachedShutdown.Badge,
                    IsClean = _cachedShutdown.IsClean
                },
                SessionUptime = TimeSpan.FromMilliseconds(Environment.TickCount64),
                IdleDuration = NativeMethods.GetIdleTime(),
                TotalGamingWeekLabel = weeklyGaming,
                LastGames = topGames.Select(g => new GameRecord
                {
                    Id = g.Id,
                    Title = g.Title,
                    ProcessName = g.ProcessName,
                    Platform = g.Platform,
                    LastPlayedUtc = g.LastPlayedUtc,
                    TotalSecondsPlayed = g.TotalSecondsPlayed,
                    LastSessionSeconds = g.LastSessionSeconds,
                    WeeklySecondsPlayed = g.WeeklySecondsPlayed,
                    WeekKey = g.WeekKey,
                    IsCurrentlyRunning = g.IsCurrentlyRunning,
                    AccentStart = g.AccentStart,
                    AccentEnd = g.AccentEnd,
                    IconKind = g.IconKind
                }).ToList(),
                ActiveAdapterName = _networkService.ActiveAdapterName,
                IsKernelNetworkExact = _networkService.IsKernelExactActive,
                NetworkSessions = netSessions.Select(s => new NetworkSessionRecord
                {
                    SessionId = s.SessionId,
                    BootTimeUtc = s.BootTimeUtc,
                    StartedUtc = s.StartedUtc,
                    LastUpdatedUtc = s.LastUpdatedUtc,
                    AdapterName = s.AdapterName,
                    DownloadBytes = s.DownloadBytes,
                    UploadBytes = s.UploadBytes,
                    PeakMbps = s.PeakMbps,
                    IsCurrent = s.IsCurrent
                }).ToList(),
                Network24h = net24h,
                Network7d = net7d,
                Network30d = net30d,
                LastBrowser = browserInfo,
                Activities = _state.Activities.ToList(),
                TotalStoredActivities = _state.Activities.Count
            };
        }
        finally
        {
            foreach (var p in procs)
            {
                try { p.Dispose(); } catch { }
            }
        }
    }

    private void TrackForegroundWindowSwitch(Process[] procs, int fgPid, string fgTitle)
    {
        if (fgPid <= 4 || string.IsNullOrWhiteSpace(fgTitle)) return;

        var proc = procs.FirstOrDefault(p => p.Id == fgPid);
        string procName = proc?.ProcessName ?? "";
        if (string.IsNullOrWhiteSpace(procName)) return;

        // Skip noisy shell internals & self
        if (procName.Equals("SysPulse", StringComparison.OrdinalIgnoreCase) ||
            procName.Equals("ShellExperienceHost", StringComparison.OrdinalIgnoreCase) ||
            procName.Equals("SearchHost", StringComparison.OrdinalIgnoreCase) ||
            procName.Equals("StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase))
            return;

        string shortTitle = fgTitle.Length > 72 ? fgTitle[..69] + "..." : fgTitle;
        string key = $"{procName}|{shortTitle}";

        if (string.Equals(key, _lastForegroundKey, StringComparison.OrdinalIgnoreCase))
            return;

        // Avoid rapid sub-2-second spam
        if ((DateTime.UtcNow - _lastForegroundLoggedUtc).TotalSeconds < 2.0 &&
            _lastForegroundKey.StartsWith(procName + "|", StringComparison.OrdinalIgnoreCase))
            return;

        _lastForegroundKey = key;
        _lastForegroundLoggedUtc = DateTime.UtcNow;

        AddActivityInternal(new ActivityEventRecord
        {
            TimestampUtc = DateTime.UtcNow,
            Title = $"{FormatProcessFriendly(procName)} focused",
            Detail = shortTitle,
            Badge = "WINDOW",
            Category = "WINDOW"
        });
    }

    private void TrackVisibleDesktopApps(Process[] procs)
    {
        var currentVisible = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in procs)
        {
            try
            {
                if (p.MainWindowHandle != IntPtr.Zero && !string.IsNullOrWhiteSpace(p.MainWindowTitle))
                {
                    string name = p.ProcessName;
                    if (!name.Equals("SysPulse", StringComparison.OrdinalIgnoreCase) &&
                        !name.Equals("TextInputHost", StringComparison.OrdinalIgnoreCase) &&
                        !name.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
                    {
                        currentVisible.Add(name);
                    }
                }
            }
            catch { }
        }

        if (!_appSnapshotSeeded)
        {
            _knownVisibleApps = currentVisible;
            _appSnapshotSeeded = true;
            return;
        }

        foreach (var started in currentVisible.Where(n => !_knownVisibleApps.Contains(n)))
        {
            AddActivityInternal(new ActivityEventRecord
            {
                TimestampUtc = DateTime.UtcNow,
                Title = "Application Launched",
                Detail = $"{FormatProcessFriendly(started)} ({started}.exe) opened",
                Badge = "PROC_RUN",
                Category = "PROC"
            });
        }

        foreach (var closed in _knownVisibleApps.Where(n => !currentVisible.Contains(n)))
        {
            AddActivityInternal(new ActivityEventRecord
            {
                TimestampUtc = DateTime.UtcNow,
                Title = "Application Closed",
                Detail = $"{FormatProcessFriendly(closed)} ({closed}.exe) exited",
                Badge = "PROC_EXIT",
                Category = "PROC"
            });
        }

        _knownVisibleApps = currentVisible;
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        var (title, detail, badge) = e.Reason switch
        {
            SessionSwitchReason.SessionLock => ("Workstation Locked", $"User {Environment.UserName} locked desktop", "AUTH_LOCK"),
            SessionSwitchReason.SessionUnlock => ("Workstation Unlocked", $"User {Environment.UserName} authenticated session", "AUTH_OK"),
            SessionSwitchReason.SessionLogon => ("Windows Session Logon", $"Active login for {Environment.UserName}", "AUTH_OK"),
            SessionSwitchReason.SessionLogoff => ("Windows Session Logoff", $"Session closing for {Environment.UserName}", "AUTH_OFF"),
            SessionSwitchReason.RemoteConnect => ("Remote Session Connected", "RDP / remote desktop connected", "REMOTE"),
            SessionSwitchReason.RemoteDisconnect => ("Remote Session Disconnected", "RDP / remote desktop disconnected", "REMOTE"),
            _ => ("Session State Changed", e.Reason.ToString(), "SESSION")
        };

        lock (_lock)
        {
            AddActivityInternal(new ActivityEventRecord
            {
                TimestampUtc = DateTime.UtcNow,
                Title = title,
                Detail = detail,
                Badge = badge,
                Category = "POWER"
            });
            _storage.Save(_state);
        }
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        var (title, detail, badge) = e.Mode switch
        {
            PowerModes.Suspend => ("System Suspending", "Entering sleep / standby state", "PWR_SLEEP"),
            PowerModes.Resume => ("System Resumed", "Returned from sleep / standby", "PWR_WAKE"),
            PowerModes.StatusChange => ("Power Status Changed", "AC adapter / battery / power plan updated", "PWR_PLAN"),
            _ => ("Power Event", e.Mode.ToString(), "PWR_PLAN")
        };

        lock (_lock)
        {
            AddActivityInternal(new ActivityEventRecord
            {
                TimestampUtc = DateTime.UtcNow,
                Title = title,
                Detail = detail,
                Badge = badge,
                Category = "POWER"
            });
            _storage.Save(_state);
        }
    }

    private void SeedSystemEventsInternal(int count)
    {
        var sysEvents = _powerService.ReadRecentSystemActivityEvents(count);
        var existingIds = new HashSet<string>(_state.Activities.Select(a => a.Id), StringComparer.OrdinalIgnoreCase);

        bool addedAny = false;
        foreach (var ev in sysEvents)
        {
            if (existingIds.Add(ev.Id))
            {
                _state.Activities.Add(ev);
                addedAny = true;
            }
        }

        if (addedAny)
        {
            int max = Math.Max(500, _state.Settings.MaxActivityHistory);
            _state.Activities = _state.Activities
                .OrderByDescending(a => a.TimestampUtc)
                .Take(max)
                .ToList();
        }
    }

    private void AddActivityInternal(ActivityEventRecord item)
    {
        _state.Activities.Insert(0, item);
        int max = Math.Max(500, _state.Settings.MaxActivityHistory);
        if (_state.Activities.Count > max)
        {
            _state.Activities.RemoveRange(max, _state.Activities.Count - max);
        }
    }

    private static string FormatProcessFriendly(string procName)
    {
        return procName.ToLowerInvariant() switch
        {
            "chrome" => "Google Chrome",
            "msedge" => "Microsoft Edge",
            "brave" => "Brave Browser",
            "firefox" => "Mozilla Firefox",
            "explorer" => "File Explorer",
            "code" => "VS Code",
            "devenv" => "Visual Studio",
            "discord" => "Discord",
            "steam" or "steamwebhelper" => "Steam",
            "spotify" => "Spotify",
            "windowsterminal" => "Windows Terminal",
            "powershell" or "pwsh" => "PowerShell",
            "cmd" => "Command Prompt",
            "notepad" => "Notepad",
            "taskmgr" => "Task Manager",
            "obs64" => "OBS Studio",
            _ => procName
        };
    }

    private ShutdownInfo ApplyLocalShutdownFallback(ShutdownInfo eventLogShutdown, DateTime currentBootLocal)
    {
        if (eventLogShutdown.ShutdownTime.HasValue || !_state.LastLocalShutdownUtc.HasValue)
            return eventLogShutdown;

        DateTime lastLocal = _state.LastLocalShutdownUtc.Value.ToLocalTime();
        if (lastLocal >= currentBootLocal)
            return eventLogShutdown;

        TimeSpan offDuration = currentBootLocal - lastLocal;
        return new ShutdownInfo
        {
            ShutdownTime = lastLocal,
            DisplayTime = PowerEventService.FormatFriendlyDayTime(lastLocal),
            OffDurationText = $"Off duration: {PowerEventService.FormatCompactSpan(offDuration)}",
            DateText = lastLocal.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            Badge = _state.LastLocalShutdownReason ?? "Clean Local Shutdown",
            IsClean = true
        };
    }

    private void OnSessionEnding(object sender, SessionEndingEventArgs e)
    {
        lock (_lock)
        {
            _state.LastLocalShutdownUtc = DateTime.UtcNow;
            _state.LastLocalShutdownReason = e.Reason == SessionEndReasons.SystemShutdown
                ? "Clean ACPI S5"
                : "Windows Logoff";
            AddActivityInternal(new ActivityEventRecord
            {
                TimestampUtc = DateTime.UtcNow,
                Title = "System Session Ending",
                Detail = $"Recorded clean {_state.LastLocalShutdownReason}",
                Badge = "SYS_OFF",
                Category = "POWER"
            });
            string todayKey = DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var todayBucket = _state.NetworkDailyBuckets.FirstOrDefault(b => b.BucketKey == todayKey);
            _usageAuditLogger?.FlushAll(todayBucket, _networkService.IsKernelExactActive, "WINDOWS_SHUTDOWN");
            _storage.Save(_state);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionEnding -= OnSessionEnding;

        _pollTimer?.Dispose();
        lock (_lock)
        {
            string todayKey = DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var todayBucket = _state.NetworkDailyBuckets.FirstOrDefault(b => b.BucketKey == todayKey);
            _usageAuditLogger?.FlushAll(todayBucket, _networkService.IsKernelExactActive, "APP_EXIT");
            _storage.Save(_state);
        }
        _networkService.Dispose();
    }
}
