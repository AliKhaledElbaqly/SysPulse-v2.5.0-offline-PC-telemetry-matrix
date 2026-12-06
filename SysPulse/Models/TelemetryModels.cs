// Copyright (c) 2026 @AliElbakly (alialbaqly@gmail.com). All rights reserved.
// SysPulse // PC Telemetry Matrix — 100% Offline Windows Telemetry Engine

using System;
using System.Collections.Generic;

namespace SysPulse.Models;

public sealed class TelemetrySnapshot
{
    public string HostName { get; set; } = Environment.MachineName;
    public string OsBadge { get; set; } = "WINDOWS";
    public string CurrentUser { get; set; } = Environment.UserName;
    public DateTime SyncedAt { get; set; } = DateTime.Now;

    public BootInfo Boot { get; set; } = new();
    public ShutdownInfo Shutdown { get; set; } = new();
    public TimeSpan SessionUptime { get; set; }
    public TimeSpan IdleDuration { get; set; }

    public string TotalGamingWeekLabel { get; set; } = "0.0h this week";
    public List<GameRecord> LastGames { get; set; } = new();

    public string ActiveAdapterName { get; set; } = "Detecting adapter...";
    public bool IsKernelNetworkExact { get; set; }
    public List<NetworkSessionRecord> NetworkSessions { get; set; } = new();
    public NetworkRangeSummary Network24h { get; set; } = new();
    public NetworkRangeSummary Network7d { get; set; } = new();
    public NetworkRangeSummary Network30d { get; set; } = new();

    public BrowserInfo LastBrowser { get; set; } = new();
    public List<ActivityEventRecord> Activities { get; set; } = new();
    public int TotalStoredActivities { get; set; }
}

public sealed class BootInfo
{
    public DateTime BootTime { get; set; } = DateTime.Now;
    public string DisplayTime { get; set; } = "Unknown";
    public string RelativeTime { get; set; } = "";
    public string DateText { get; set; } = "";
    public string Badge { get; set; } = "Cold Boot";
}

public sealed class ShutdownInfo
{
    public DateTime? ShutdownTime { get; set; }
    public string DisplayTime { get; set; } = "No prior record";
    public string OffDurationText { get; set; } = "Off duration: N/A";
    public string DateText { get; set; } = "--";
    public string Badge { get; set; } = "Clean ACPI S5";
    public bool IsClean { get; set; } = true;
}

public sealed class GameRecord
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string ProcessName { get; set; } = "";
    public string Platform { get; set; } = "Local";
    public DateTime LastPlayedUtc { get; set; }
    public long TotalSecondsPlayed { get; set; }
    public long LastSessionSeconds { get; set; }
    public long WeeklySecondsPlayed { get; set; }
    public string WeekKey { get; set; } = "";
    public bool IsCurrentlyRunning { get; set; }

    // UI hint fields
    public string AccentStart { get; set; } = "#8B5CF6";
    public string AccentEnd { get; set; } = "#6366F1";
    public string IconKind { get; set; } = "gamepad";
}

public sealed class CustomGameDefinition
{
    public string ProcessName { get; set; } = "";
    public string Title { get; set; } = "";
    public string Platform { get; set; } = "Local";
}

public sealed class NetworkSessionRecord
{
    public string SessionId { get; set; } = "";
    public DateTime BootTimeUtc { get; set; }
    public DateTime StartedUtc { get; set; }
    public DateTime LastUpdatedUtc { get; set; }
    public string AdapterName { get; set; } = "";
    public long DownloadBytes { get; set; }
    public long UploadBytes { get; set; }
    public double PeakMbps { get; set; }
    public bool IsCurrent { get; set; }
}

public sealed class NetworkAppUsageEntry
{
    public string AppKey { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Category { get; set; } = "APP"; // BROWSER, GAME, STREAMING, APP, SYSTEM
    public long DownloadBytes { get; set; }
    public long UploadBytes { get; set; }
    public string AccentStart { get; set; } = "#06B6D4";
    public string AccentEnd { get; set; } = "#3B82F6";
}

public sealed class NetworkBucketRecord
{
    public string BucketKey { get; set; } = "";
    public DateTime BucketStartUtc { get; set; }
    public long DownloadBytes { get; set; }
    public long UploadBytes { get; set; }
    public double PeakMbps { get; set; }
    public List<NetworkAppUsageEntry> Apps { get; set; } = new();
}

public sealed class NetworkChartPoint
{
    public DateTime BucketStartLocal { get; set; }
    public bool IsHourly { get; set; }
    public long DownloadBytes { get; set; }
    public long UploadBytes { get; set; }
    public double PeakMbps { get; set; }
}

public sealed class NetworkRangeSummary
{
    public string RangeKey { get; set; } = "24H"; // 24H, 7D, 30D
    public long TotalDownloadBytes { get; set; }
    public long TotalUploadBytes { get; set; }
    public double PeakMbps { get; set; }
    public List<NetworkChartPoint> Points { get; set; } = new();
    public List<NetworkAppUsageEntry> TopApps { get; set; } = new();
}

public sealed class BrowserInfo
{
    public string Name { get; set; } = "No Browser Detected";
    public string ProcessName { get; set; } = "";
    public string Version { get; set; } = "Waiting for browser activity";
    public DateTime? LastActiveUtc { get; set; }
    public string LastActiveText { get; set; } = "Idle";
    public string ActiveWindowTitle { get; set; } = "No active window";
    public int ProcessCount { get; set; }
    public long WorkingSetBytes { get; set; }
    public int MainPid { get; set; }
    public bool IsForeground { get; set; }
    public bool IsRunning { get; set; }
    public string AccentStart { get; set; } = "#F59E0B";
    public string AccentEnd { get; set; } = "#EA580C";
    public string BrowserKey { get; set; } = "generic";
}

public sealed class ActivityEventRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
    public string Title { get; set; } = "";
    public string Detail { get; set; } = "";
    public string Badge { get; set; } = "SYSTEM";
    public string Category { get; set; } = "SYSTEM"; // WINDOW, PROC, SYSTEM, POWER, NETWORK
}

public sealed class AppSettings
{
    public bool StartWithWindows { get; set; } = false;
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public int MaxActivityHistory { get; set; } = 500;
    public string Language { get; set; } = "ar";
}

public sealed class PersistedState
{
    public AppSettings Settings { get; set; } = new();
    public DateTime? LastLocalShutdownUtc { get; set; }
    public string? LastLocalShutdownReason { get; set; }
    public List<GameRecord> Games { get; set; } = new();
    public List<CustomGameDefinition> CustomGames { get; set; } = new();
    public List<NetworkSessionRecord> NetworkSessions { get; set; } = new();
    public List<NetworkBucketRecord> NetworkHourlyBuckets { get; set; } = new();
    public List<NetworkBucketRecord> NetworkDailyBuckets { get; set; } = new();
    public BrowserInfo? LastKnownBrowser { get; set; }
    public List<ActivityEventRecord> Activities { get; set; } = new();
}
