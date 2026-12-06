// Copyright (c) 2026 @AliElbakly (alialbaqly@gmail.com). All rights reserved.
// SysPulse // PC Telemetry Matrix — Local Active Browser Telemetry

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using SysPulse.Models;

namespace SysPulse.Services;

public sealed class BrowserTrackerService
{
    private sealed record BrowserDef(string ProcessName, string DisplayName, string Key, string AccentStart, string AccentEnd);

    private static readonly BrowserDef[] KnownBrowsers =
    {
        new("brave", "Brave Browser", "brave", "#F97316", "#F59E0B"),
        new("chrome", "Google Chrome", "chrome", "#3B82F6", "#06B6D4"),
        new("msedge", "Microsoft Edge", "edge", "#0EA5E9", "#10B981"),
        new("firefox", "Mozilla Firefox", "firefox", "#F97316", "#EF4444"),
        new("arc", "Arc Browser", "arc", "#6366F1", "#9333EA"),
        new("opera", "Opera Browser", "opera", "#EF4444", "#BE123C"),
        new("vivaldi", "Vivaldi Browser", "vivaldi", "#EF4444", "#F43F5E"),
        new("zen", "Zen Browser", "zen", "#8B5CF6", "#06B6D4"),
        new("librewolf", "LibreWolf", "firefox", "#0284C7", "#38BDF8"),
        new("floorp", "Floorp Browser", "firefox", "#3B82F6", "#6366F1")
    };

    private static readonly Dictionary<string, BrowserDef> BrowserLookup =
        KnownBrowsers.ToDictionary(b => b.ProcessName, StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, string> _versionCache = new(StringComparer.OrdinalIgnoreCase);

    public BrowserInfo Sample(PersistedState state, Process[] runningProcesses, int foregroundPid, string foregroundTitle)
    {
        var grouped = new Dictionary<string, List<Process>>(StringComparer.OrdinalIgnoreCase);

        foreach (var proc in runningProcesses)
        {
            string name = proc.ProcessName;
            if (!BrowserLookup.ContainsKey(name)) continue;

            if (!grouped.TryGetValue(name, out var list))
            {
                list = new List<Process>();
                grouped[name] = list;
            }
            list.Add(proc);
        }

        if (grouped.Count == 0)
        {
            if (state.LastKnownBrowser != null)
            {
                state.LastKnownBrowser.IsRunning = false;
                state.LastKnownBrowser.IsForeground = false;
                state.LastKnownBrowser.LastActiveText = state.LastKnownBrowser.LastActiveUtc.HasValue
                    ? PowerEventService.FormatRelativeAgo(DateTime.UtcNow - state.LastKnownBrowser.LastActiveUtc.Value)
                    : "Closed";
                return state.LastKnownBrowser;
            }

            return new BrowserInfo
            {
                Name = "No Browser Running",
                Version = "Launch Chrome, Edge, Brave, or Firefox",
                LastActiveText = "Idle",
                ActiveWindowTitle = "No active browser session",
                IsRunning = false,
                IsForeground = false
            };
        }

        // Check if foreground window belongs to a known browser
        string? activeBrowserProcName = null;
        bool isForeground = false;

        foreach (var kv in grouped)
        {
            if (kv.Value.Any(p => p.Id == foregroundPid))
            {
                activeBrowserProcName = kv.Key;
                isForeground = true;
                break;
            }
        }

        // Otherwise prefer previously active browser if still running, else highest-RAM browser with a visible window
        if (activeBrowserProcName == null)
        {
            if (state.LastKnownBrowser != null &&
                !string.IsNullOrEmpty(state.LastKnownBrowser.ProcessName) &&
                grouped.ContainsKey(state.LastKnownBrowser.ProcessName))
            {
                activeBrowserProcName = state.LastKnownBrowser.ProcessName;
            }
            else
            {
                activeBrowserProcName = grouped
                    .OrderByDescending(kv => kv.Value.Any(p => !string.IsNullOrWhiteSpace(SafeGetTitle(p))) ? 1 : 0)
                    .ThenByDescending(kv => kv.Value.Sum(SafeGetWorkingSet))
                    .First().Key;
            }
        }

        var def = BrowserLookup[activeBrowserProcName];
        var procs = grouped[activeBrowserProcName];

        long totalRam = 0;
        Process? mainWindowProc = null;
        string bestTitle = "";

        foreach (var p in procs)
        {
            totalRam += SafeGetWorkingSet(p);
            string t = SafeGetTitle(p);
            if (!string.IsNullOrWhiteSpace(t))
            {
                if (p.Id == foregroundPid || mainWindowProc == null)
                {
                    mainWindowProc = p;
                    bestTitle = t;
                }
            }
        }

        if (isForeground && !string.IsNullOrWhiteSpace(foregroundTitle))
            bestTitle = foregroundTitle;

        int mainPid = mainWindowProc?.Id ?? procs[0].Id;
        string version = ReadExecutableVersion(mainPid);

        DateTime? lastActiveUtc = state.LastKnownBrowser != null &&
                                  string.Equals(state.LastKnownBrowser.ProcessName, def.ProcessName, StringComparison.OrdinalIgnoreCase)
            ? state.LastKnownBrowser.LastActiveUtc
            : DateTime.UtcNow;

        if (isForeground || lastActiveUtc == null)
            lastActiveUtc = DateTime.UtcNow;

        string cleanedTitle = CleanBrowserTitle(bestTitle, def.DisplayName);

        var info = new BrowserInfo
        {
            Name = def.DisplayName,
            ProcessName = def.ProcessName,
            Version = string.IsNullOrWhiteSpace(version) ? "Desktop Browser (64-bit)" : $"v{version}",
            LastActiveUtc = lastActiveUtc,
            LastActiveText = isForeground
                ? "Just now"
                : PowerEventService.FormatRelativeAgo(DateTime.UtcNow - lastActiveUtc.Value),
            ActiveWindowTitle = string.IsNullOrWhiteSpace(cleanedTitle) ? "Running in background" : cleanedTitle,
            ProcessCount = procs.Count,
            WorkingSetBytes = totalRam,
            MainPid = mainPid,
            IsForeground = isForeground,
            IsRunning = true,
            AccentStart = def.AccentStart,
            AccentEnd = def.AccentEnd,
            BrowserKey = def.Key
        };

        state.LastKnownBrowser = info;
        return info;
    }

    private static string CleanBrowserTitle(string raw, string browserName)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        string[] suffixes =
        {
            " - Google Chrome", " - Brave", " - Microsoft​ Edge", " - Microsoft Edge",
            " — Mozilla Firefox", " - Mozilla Firefox", " - Opera", " - Vivaldi", " - Arc", " — Zen Browser"
        };
        string cleaned = raw.Trim();
        foreach (var s in suffixes)
        {
            if (cleaned.EndsWith(s, StringComparison.OrdinalIgnoreCase))
            {
                cleaned = cleaned[..^s.Length].Trim();
                break;
            }
        }
        return cleaned.Length > 58 ? cleaned[..55] + "..." : cleaned;
    }

    private static string SafeGetTitle(Process p)
    {
        try { return p.MainWindowTitle ?? string.Empty; }
        catch { return string.Empty; }
    }

    private static long SafeGetWorkingSet(Process p)
    {
        try { return p.WorkingSet64; }
        catch { return 0; }
    }

    private string ReadExecutableVersion(int pid)
    {
        try
        {
            string? path = NativeMethods.TryGetProcessExecutablePath(pid);
            if (!string.IsNullOrEmpty(path))
            {
                if (_versionCache.TryGetValue(path, out var cached))
                    return cached;

                if (System.IO.File.Exists(path))
                {
                    var info = FileVersionInfo.GetVersionInfo(path);
                    string ver = info.ProductVersion?.Split(' ')[0] ?? info.FileVersion ?? "";
                    _versionCache[path] = ver;
                    return ver;
                }
            }
        }
        catch { }
        return "";
    }
}
