// Copyright (c) 2026 @AliElbakly (alialbaqly@gmail.com). All rights reserved.
// SysPulse // PC Telemetry Matrix — Windows System Event Log & Power Lifecycle Service

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32;
using SysPulse.Models;

namespace SysPulse.Services;

public sealed class PowerEventService
{
    public sealed record RawWindowsEvent(
        int EventId,
        string Provider,
        DateTime TimeCreatedUtc,
        Dictionary<string, string> DataFields);

    public string GetOsBadge()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (key != null)
            {
                string productName = key.GetValue("ProductName")?.ToString() ?? "Windows";
                string displayVersion = key.GetValue("DisplayVersion")?.ToString() ?? "";
                string currentBuildStr = key.GetValue("CurrentBuildNumber")?.ToString()
                                      ?? key.GetValue("CurrentBuild")?.ToString() ?? "";

                if (int.TryParse(currentBuildStr, out int buildNum) && buildNum >= 22000)
                {
                    productName = productName.Replace("Windows 10", "Windows 11", StringComparison.OrdinalIgnoreCase);
                }

                string shortEdition = productName
                    .Replace("Windows 11 ", "WIN11-", StringComparison.OrdinalIgnoreCase)
                    .Replace("Windows 10 ", "WIN10-", StringComparison.OrdinalIgnoreCase)
                    .Replace("Professional", "PRO", StringComparison.OrdinalIgnoreCase)
                    .Replace("Enterprise", "ENT", StringComparison.OrdinalIgnoreCase)
                    .Replace("Home", "HOME", StringComparison.OrdinalIgnoreCase)
                    .Trim()
                    .ToUpperInvariant();

                if (!string.IsNullOrWhiteSpace(displayVersion))
                    return $"{shortEdition} • {displayVersion}";
                if (!string.IsNullOrWhiteSpace(currentBuildStr))
                    return $"{shortEdition} • Build {currentBuildStr}";
                return shortEdition;
            }
        }
        catch
        {
            // Fallback below
        }

        return $"WINDOWS • {Environment.OSVersion.Version.Build}";
    }

    public DateTime GetSystemBootTimeUtc()
    {
        long uptimeMs = Environment.TickCount64;
        return DateTime.UtcNow - TimeSpan.FromMilliseconds(uptimeMs);
    }

    public (BootInfo Boot, ShutdownInfo Shutdown) ReadPowerLifecycle()
    {
        DateTime bootUtc = GetSystemBootTimeUtc();
        DateTime bootLocal = bootUtc.ToLocalTime();

        var powerEvents = QueryEvents(
            "System",
            "*[System[(EventID=12 or EventID=13 or EventID=27 or EventID=41 or EventID=109 or EventID=1074 or EventID=6005 or EventID=6006 or EventID=6008)]]",
            60);

        // Determine boot type from Kernel-Boot Event ID 27 near boot time
        string bootType = "Cold Boot";
        var bootTypeEvt = powerEvents.FirstOrDefault(e =>
            e.EventId == 27 &&
            Math.Abs((e.TimeCreatedUtc - bootUtc).TotalMinutes) < 10);

        if (bootTypeEvt != null && bootTypeEvt.DataFields.TryGetValue("BootType", out var btVal))
        {
            bootType = btVal switch
            {
                "0" or "0x0" => "Cold Boot",
                "1" or "0x1" => "Fast Startup",
                "2" or "0x2" => "Hibernate Resume",
                _ => "System Boot"
            };
        }

        // Check if previous shutdown was a restart (1074 with restart)
        var recent1074 = powerEvents.FirstOrDefault(e =>
            e.EventId == 1074 &&
            e.TimeCreatedUtc <= bootUtc.AddMinutes(1) &&
            (bootUtc - e.TimeCreatedUtc).TotalMinutes <= 15);

        if (recent1074 != null)
        {
            string joined = string.Join(" ", recent1074.DataFields.Values).ToLowerInvariant();
            if (joined.Contains("restart") || joined.Contains("reboot"))
                bootType = "Warm Reboot";
        }

        // Try reading last boot duration from Diagnostics-Performance (EventID 100) if accessible
        string bootBadge = bootType;
        var perfEvents = QueryEvents(
            "Microsoft-Windows-Diagnostics-Performance/Operational",
            "*[System[EventID=100]]",
            3);
        var lastPerf = perfEvents.FirstOrDefault(e => Math.Abs((e.TimeCreatedUtc - bootUtc).TotalMinutes) < 20);
        if (lastPerf != null && lastPerf.DataFields.TryGetValue("BootTime", out var bootMsStr) &&
            double.TryParse(bootMsStr, NumberStyles.Any, CultureInfo.InvariantCulture, out double bootMs) &&
            bootMs > 0)
        {
            bootBadge = $"{bootType} • {bootMs / 1000.0:0.0}s";
        }

        TimeSpan sinceBoot = DateTime.Now - bootLocal;
        var bootInfo = new BootInfo
        {
            BootTime = bootLocal,
            DisplayTime = FormatFriendlyDayTime(bootLocal),
            RelativeTime = FormatRelativeAgo(sinceBoot),
            DateText = bootLocal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Badge = bootBadge
        };

        // Find last shutdown BEFORE current boot
        DateTime cutoffUtc = bootUtc.AddSeconds(15);
        var priorShutdownEvents = powerEvents
            .Where(e => e.TimeCreatedUtc < cutoffUtc &&
                        (e.EventId == 13 || e.EventId == 6006 || e.EventId == 1074 || e.EventId == 6008 || e.EventId == 41 || e.EventId == 109))
            .OrderByDescending(e => e.TimeCreatedUtc)
            .ToList();

        var shutdownInfo = new ShutdownInfo();

        if (priorShutdownEvents.Count > 0)
        {
            // Prefer exact clean shutdown timestamp (13 / 6006 / 1074) closest before boot, unless an unexpected shutdown (6008/41) occurred more recently
            var lastShutdown = priorShutdownEvents.FirstOrDefault(e => e.EventId == 13 || e.EventId == 6006 || e.EventId == 1074)
                               ?? priorShutdownEvents[0];

            var unexpected = priorShutdownEvents.FirstOrDefault(e => e.EventId == 6008 || e.EventId == 41);
            bool wasUnexpected = unexpected != null && unexpected.TimeCreatedUtc >= lastShutdown.TimeCreatedUtc.AddMinutes(-2);

            DateTime shutdownLocal = lastShutdown.TimeCreatedUtc.ToLocalTime();
            TimeSpan offDuration = bootLocal > shutdownLocal ? bootLocal - shutdownLocal : TimeSpan.Zero;

            string badge = "Clean ACPI S5";
            bool isClean = true;

            if (wasUnexpected)
            {
                badge = "Unexpected Power Loss";
                isClean = false;
            }
            else if (recent1074 != null)
            {
                string allData = string.Join(" ", recent1074.DataFields.Values);
                if (allData.Contains("Update", StringComparison.OrdinalIgnoreCase))
                    badge = "Windows Update";
                else if (allData.Contains("restart", StringComparison.OrdinalIgnoreCase))
                    badge = "Clean Restart";
                else
                    badge = "Clean ACPI S5";
            }

            shutdownInfo = new ShutdownInfo
            {
                ShutdownTime = shutdownLocal,
                DisplayTime = FormatFriendlyDayTime(shutdownLocal),
                OffDurationText = $"Off duration: {FormatCompactSpan(offDuration)}",
                DateText = shutdownLocal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Badge = badge,
                IsClean = isClean
            };
        }

        return (bootInfo, shutdownInfo);
    }

    public List<ActivityEventRecord> ReadRecentSystemActivityEvents(int maxEvents = 40)
    {
        var results = new List<ActivityEventRecord>();
        var raw = QueryEvents(
            "System",
            "*[System[(EventID=1 or EventID=12 or EventID=13 or EventID=41 or EventID=42 or EventID=107 or EventID=109 or EventID=1074 or EventID=6005 or EventID=6006 or EventID=6008 or EventID=7036 or EventID=20001 or EventID=20003 or EventID=27 or EventID=32)]]",
            maxEvents);

        foreach (var ev in raw)
        {
            var (title, detail, badge, category) = DescribeSystemEvent(ev);
            if (string.IsNullOrEmpty(title)) continue;

            results.Add(new ActivityEventRecord
            {
                Id = $"winlog_{ev.EventId}_{ev.TimeCreatedUtc.Ticks}",
                TimestampUtc = ev.TimeCreatedUtc,
                Title = title,
                Detail = detail,
                Badge = badge,
                Category = category
            });
        }

        return results;
    }

    private static (string Title, string Detail, string Badge, string Category) DescribeSystemEvent(RawWindowsEvent ev)
    {
        return ev.EventId switch
        {
            12 or 6005 => ("Windows Kernel Booted", $"OS startup initialized ({ev.Provider})", "SYS_BOOT", "POWER"),
            13 or 6006 => ("System Shutdown Recorded", $"Clean ACPI shutdown ({ev.Provider})", "SYS_OFF", "POWER"),
            6008 => ("Unexpected Shutdown Detected", "Previous session ended unexpectedly", "PWR_WARN", "POWER"),
            41 => ("Kernel Power Recovery", "System rebooted without clean shutdown", "PWR_CRIT", "POWER"),
            42 => ("System Entered Sleep", "Low-power standby mode initiated", "PWR_SLEEP", "POWER"),
            1 or 107 => ("System Resumed from Sleep", "Workstation woke from standby state", "PWR_WAKE", "POWER"),
            1074 => ("Power Transition Requested", Format1074Detail(ev), "PWR_PLAN", "POWER"),
            20001 or 20003 => ("PnP Device Driver Event", FormatFirstUsefulField(ev, "Hardware/USB driver configured"), "USB_PNP", "SYSTEM"),
            7036 => ("Windows Service State", FormatServiceDetail(ev), "SERVICE", "SYSTEM"),
            _ => ("", "", "", "")
        };
    }

    private static string Format1074Detail(RawWindowsEvent ev)
    {
        ev.DataFields.TryGetValue("param5", out var action);
        ev.DataFields.TryGetValue("param3", out var reason);
        string a = string.IsNullOrWhiteSpace(action) ? "Shutdown/Restart" : action;
        string r = string.IsNullOrWhiteSpace(reason) ? "Initiated by system/user" : reason;
        return $"{a} — {r}";
    }

    private static string FormatServiceDetail(RawWindowsEvent ev)
    {
        ev.DataFields.TryGetValue("param1", out var svc);
        ev.DataFields.TryGetValue("param2", out var state);
        if (string.IsNullOrWhiteSpace(svc)) return "Background service updated";
        return $"{svc} entered {state ?? "new"} state";
    }

    private static string FormatFirstUsefulField(RawWindowsEvent ev, string fallback)
    {
        foreach (var kv in ev.DataFields)
        {
            if (!string.IsNullOrWhiteSpace(kv.Value) && kv.Value.Length > 3 && kv.Value.Length < 120)
                return kv.Value;
        }
        return fallback;
    }

    public static List<RawWindowsEvent> QueryEvents(string channel, string xpathQuery, int maxCount)
    {
        var list = new List<RawWindowsEvent>();
        IntPtr queryHandle = IntPtr.Zero;

        try
        {
            queryHandle = NativeMethods.EvtQuery(
                IntPtr.Zero,
                channel,
                xpathQuery,
                NativeMethods.EvtQueryChannelPath | NativeMethods.EvtQueryReverseDirection);

            if (queryHandle == IntPtr.Zero)
                return list;

            IntPtr[] batch = new IntPtr[Math.Min(maxCount, 32)];

            while (list.Count < maxCount)
            {
                int remaining = maxCount - list.Count;
                int toFetch = Math.Min(batch.Length, remaining);

                if (!NativeMethods.EvtNext(queryHandle, toFetch, batch, 2000, 0, out int returned))
                {
                    break;
                }

                if (returned <= 0) break;

                for (int i = 0; i < returned; i++)
                {
                    IntPtr evtHandle = batch[i];
                    try
                    {
                        string? xml = RenderEventXml(evtHandle);
                        if (!string.IsNullOrEmpty(xml))
                        {
                            var parsed = ParseEventXml(xml);
                            if (parsed != null)
                                list.Add(parsed);
                        }
                    }
                    finally
                    {
                        NativeMethods.EvtClose(evtHandle);
                    }
                }
            }
        }
        catch
        {
            // Never crash on restricted or missing channels
        }
        finally
        {
            if (queryHandle != IntPtr.Zero)
                NativeMethods.EvtClose(queryHandle);
        }

        return list;
    }

    private static string? RenderEventXml(IntPtr eventHandle)
    {
        NativeMethods.EvtRender(IntPtr.Zero, eventHandle, NativeMethods.EvtRenderEventXml, 0, null, out int bufferUsed, out _);
        int err = Marshal.GetLastWin32Error();
        if (err != NativeMethods.ERROR_INSUFFICIENT_BUFFER || bufferUsed <= 0)
            return null;

        byte[] buffer = new byte[bufferUsed];
        if (!NativeMethods.EvtRender(IntPtr.Zero, eventHandle, NativeMethods.EvtRenderEventXml, buffer.Length, buffer, out int used, out _))
            return null;

        return Encoding.Unicode.GetString(buffer, 0, used).TrimEnd('\0');
    }

    private static RawWindowsEvent? ParseEventXml(string xml)
    {
        try
        {
            var doc = XDocument.Parse(xml);
            var root = doc.Root;
            if (root == null) return null;

            XNamespace ns = root.Name.Namespace;
            var sys = root.Element(ns + "System");
            if (sys == null) return null;

            int eventId = int.TryParse(sys.Element(ns + "EventID")?.Value, out int id) ? id : 0;
            string provider = sys.Element(ns + "Provider")?.Attribute("Name")?.Value ?? "Windows";
            string? timeStr = sys.Element(ns + "TimeCreated")?.Attribute("SystemTime")?.Value;

            DateTime timeUtc = DateTime.UtcNow;
            if (!string.IsNullOrEmpty(timeStr) &&
                DateTime.TryParse(timeStr, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsedDt))
            {
                timeUtc = parsedDt;
            }

            var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var eventData = root.Element(ns + "EventData");
            if (eventData != null)
            {
                int idx = 0;
                foreach (var dataEl in eventData.Elements(ns + "Data"))
                {
                    string key = dataEl.Attribute("Name")?.Value ?? $"param{++idx}";
                    fields[key] = dataEl.Value;
                }
            }

            return new RawWindowsEvent(eventId, provider, timeUtc, fields);
        }
        catch
        {
            return null;
        }
    }

    public static string FormatFriendlyDayTime(DateTime localTime)
    {
        DateTime today = DateTime.Today;
        string timePart = localTime.ToString("hh:mm tt", CultureInfo.InvariantCulture);
        if (localTime.Date == today)
            return $"Today, {timePart}";
        if (localTime.Date == today.AddDays(-1))
            return $"Yesterday, {timePart}";
        return $"{localTime.ToString("MMM dd", CultureInfo.InvariantCulture)}, {timePart}";
    }

    public static string FormatRelativeAgo(TimeSpan span)
    {
        if (span.TotalSeconds < 60) return "Just now";
        if (span.TotalHours < 1) return $"{(int)span.TotalMinutes} mins ago";
        if (span.TotalDays < 1) return $"{(int)span.TotalHours} hrs {span.Minutes:D2} mins ago";
        return $"{(int)span.TotalDays}d {span.Hours}h {span.Minutes}m ago";
    }

    public static string FormatCompactSpan(TimeSpan span)
    {
        if (span.TotalSeconds < 60) return $"{(int)span.TotalSeconds}s";
        if (span.TotalHours < 1) return $"{(int)span.TotalMinutes}m {span.Seconds}s";
        if (span.TotalDays < 1) return $"{(int)span.TotalHours}h {span.Minutes}m";
        return $"{(int)span.TotalDays}d {span.Hours}h {span.Minutes}m";
    }
}
