// Copyright (c) 2026 @AliElbakly (alialbaqly@gmail.com). All rights reserved.
// SysPulse // PC Telemetry Matrix — Local Game Library Discovery & Playtime Tracker

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using SysPulse.Models;

namespace SysPulse.Services;

public sealed class GameTrackerService
{
    private sealed record KnownGameDef(
        string ProcessName,
        string Title,
        string Platform,
        string AccentStart,
        string AccentEnd,
        string IconKind);

    private static readonly KnownGameDef[] BuiltInGames =
    {
        new("Cyberpunk2077", "Cyberpunk 2077", "Steam", "#FACC15", "#D97706", "zap"),
        new("cs2", "Counter-Strike 2", "Steam", "#F97316", "#DC2626", "crosshair"),
        new("csgo", "Counter-Strike", "Steam", "#F97316", "#DC2626", "crosshair"),
        new("eldenring", "Elden Ring", "Steam", "#FCD34D", "#A16207", "sword"),
        new("VALORANT-Win64-Shipping", "Valorant", "Riot Client", "#F43F5E", "#B91C1C", "target"),
        new("VALORANT", "Valorant", "Riot Client", "#F43F5E", "#B91C1C", "target"),
        new("ForzaHorizon5", "Forza Horizon 5", "Xbox App", "#EC4899", "#9333EA", "gauge"),
        new("helldivers2", "Helldivers 2", "Steam", "#EAB308", "#57534E", "shield"),
        new("r5apex", "Apex Legends", "EA App", "#EF4444", "#BE123C", "flame"),
        new("bg3", "Baldur's Gate 3", "Steam", "#A855F7", "#4338CA", "sparkles"),
        new("bg3_dx11", "Baldur's Gate 3", "Steam", "#A855F7", "#4338CA", "sparkles"),
        new("RocketLeague", "Rocket League", "Epic Games", "#60A5FA", "#4F46E5", "trophy"),
        new("Overwatch", "Overwatch 2", "Battle.net", "#FBBF24", "#EA580C", "crosshair"),
        new("cod", "Call of Duty", "Battle.net", "#F59E0B", "#3F3F46", "crosshair"),
        new("Hades2", "Hades II", "Steam", "#34D399", "#0F766E", "flame"),
        new("Hades", "Hades", "Steam", "#F87171", "#991B1B", "flame"),
        new("League of Legends", "League of Legends", "Riot Client", "#06B6D4", "#1D4ED8", "sword"),
        new("dota2", "Dota 2", "Steam", "#EF4444", "#7F1D1D", "sword"),
        new("Starfield", "Starfield", "Xbox App", "#818CF8", "#1E293B", "sparkles"),
        new("Diablo IV", "Diablo IV", "Battle.net", "#DC2626", "#292524", "flame"),
        new("GTA5", "Grand Theft Auto V", "Rockstar", "#22C55E", "#15803D", "gauge"),
        new("GTA5_Enhanced", "Grand Theft Auto V", "Rockstar", "#22C55E", "#15803D", "gauge"),
        new("RDR2", "Red Dead Redemption 2", "Rockstar", "#DC2626", "#7C2D12", "target"),
        new("witcher3", "The Witcher 3", "GOG Galaxy", "#94A3B8", "#334155", "sword"),
        new("FortniteClient-Win64-Shipping", "Fortnite", "Epic Games", "#38BDF8", "#7C3AED", "zap"),
        new("RobloxPlayerBeta", "Roblox", "Roblox", "#3B82F6", "#1D4ED8", "gamepad"),
        new("Minecraft.Windows", "Minecraft", "Xbox App", "#22C55E", "#166534", "gamepad"),
        new("javaw", "Minecraft (Java)", "Local", "#22C55E", "#15803D", "gamepad"),
        new("GenshinImpact", "Genshin Impact", "HoYoPlay", "#38BDF8", "#6366F1", "sparkles"),
        new("StarRail", "Honkai: Star Rail", "HoYoPlay", "#818CF8", "#4C1D95", "sparkles"),
        new("PathOfExileSteam", "Path of Exile", "Steam", "#D97706", "#78350F", "sword"),
        new("PathOfExile_x64Steam", "Path of Exile 2", "Steam", "#F59E0B", "#7C2D12", "sword"),
        new("RustClient", "Rust", "Steam", "#EA580C", "#7C2D12", "shield"),
        new("TslGame", "PUBG: Battlegrounds", "Steam", "#F59E0B", "#92400E", "crosshair"),
        new("RainbowSix", "Rainbow Six Siege", "Ubisoft", "#38BDF8", "#1E3A8A", "shield"),
        new("destiny2", "Destiny 2", "Steam", "#60A5FA", "#312E81", "sparkles"),
        new("Warframe.x64", "Warframe", "Steam", "#06B6D4", "#0E7490", "zap"),
        new("Palworld-Win64-Shipping", "Palworld", "Steam", "#38BDF8", "#10B981", "sparkles"),
        new("Terraria", "Terraria", "Steam", "#10B981", "#047857", "sword"),
        new("Stardew Valley", "Stardew Valley", "Steam", "#F59E0B", "#16A34A", "sparkles"),
        new("Hollow Knight", "Hollow Knight", "Steam", "#6366F1", "#1E1B4B", "sword"),
        new("MonsterHunterWorld", "Monster Hunter: World", "Steam", "#D97706", "#451A03", "sword"),
        new("MonsterHunterWilds", "Monster Hunter Wilds", "Steam", "#EA580C", "#431407", "sword"),
        new("BlackMythWukong-Win64-Shipping", "Black Myth: Wukong", "Steam", "#F59E0B", "#78350F", "sword"),
        new("Marvel-Win64-Shipping", "Marvel Rivals", "Steam", "#FACC15", "#DC2626", "zap"),
        new("FC25", "EA SPORTS FC 25", "EA App", "#10B981", "#047857", "trophy"),
        new("FC24", "EA SPORTS FC 24", "EA App", "#10B981", "#065F46", "trophy"),
        new("EscapeFromTarkov", "Escape from Tarkov", "Local", "#78716C", "#292524", "crosshair"),
        new("Deadlock", "Deadlock", "Steam", "#A855F7", "#581C87", "target"),
        new("Subnautica", "Subnautica", "Steam", "#06B6D4", "#0369A1", "sparkles"),
        new("NMS", "No Man's Sky", "Steam", "#F43F5E", "#6366F1", "sparkles"),
        new("Factorio", "Factorio", "Steam", "#F97316", "#7C2D12", "zap"),
        new("Satisfactory-Win64-Shipping", "Satisfactory", "Steam", "#F59E0B", "#B45309", "zap"),
        new("FactoryGameSteam-Win64-Shipping", "Satisfactory", "Steam", "#F59E0B", "#B45309", "zap"),
        new("hl2", "Half-Life 2 / Source", "Steam", "#F97316", "#9A3412", "zap"),
        new("SkyrimSE", "Skyrim Special Edition", "Steam", "#94A3B8", "#1E293B", "sword"),
        new("Fallout4", "Fallout 4", "Steam", "#38BDF8", "#1D4ED8", "shield")
    };

    private static readonly (string Start, string End, string Icon)[] Palette =
    {
        ("#FACC15", "#D97706", "zap"),
        ("#F97316", "#DC2626", "crosshair"),
        ("#A855F7", "#4F46E5", "sparkles"),
        ("#F43F5E", "#BE123C", "target"),
        ("#10B981", "#0D9488", "gauge"),
        ("#38BDF8", "#2563EB", "shield"),
        ("#EC4899", "#9333EA", "flame")
    };

    private readonly Dictionary<string, KnownGameDef> _processToGame = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _activeSessionStartUtc = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _currentlyRunningIds = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _lastTickUtc = DateTime.UtcNow;

    public GameTrackerService()
    {
        foreach (var g in BuiltInGames)
        {
            _processToGame[g.ProcessName] = g;
        }
    }

    public string? TryResolveGameTitle(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return null;
        return _processToGame.TryGetValue(processName, out var def) ? def.Title : null;
    }

    public void InitializeDiscovery(PersistedState state)
    {
        // Register user's custom games
        foreach (var custom in state.CustomGames)
        {
            RegisterCustomGameInternal(custom);
        }

        // Discover installed Steam & Epic games locally (100% offline file reads)
        DiscoverSteamGames(state);
        DiscoverEpicGames(state);
    }

    public void AddCustomGame(PersistedState state, string exePathOrName, string title, string platform)
    {
        string procName = Path.GetFileNameWithoutExtension(exePathOrName.Trim());
        if (string.IsNullOrWhiteSpace(procName)) return;

        var existing = state.CustomGames.FirstOrDefault(c =>
            c.ProcessName.Equals(procName, StringComparison.OrdinalIgnoreCase));

        if (existing != null)
        {
            existing.Title = title;
            existing.Platform = platform;
        }
        else
        {
            var def = new CustomGameDefinition
            {
                ProcessName = procName,
                Title = string.IsNullOrWhiteSpace(title) ? procName : title.Trim(),
                Platform = string.IsNullOrWhiteSpace(platform) ? "Local" : platform.Trim()
            };
            state.CustomGames.Add(def);
            RegisterCustomGameInternal(def);
        }

        // Also seed into game records so user sees it confirmed immediately if desired
        string id = $"custom_{procName.ToLowerInvariant()}";
        if (!state.Games.Any(g => g.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
        {
            var colors = PickPalette(title);
            state.Games.Add(new GameRecord
            {
                Id = id,
                Title = string.IsNullOrWhiteSpace(title) ? procName : title.Trim(),
                ProcessName = procName,
                Platform = string.IsNullOrWhiteSpace(platform) ? "Local" : platform.Trim(),
                LastPlayedUtc = DateTime.UtcNow,
                TotalSecondsPlayed = 0,
                LastSessionSeconds = 0,
                WeeklySecondsPlayed = 0,
                WeekKey = GetCurrentWeekKey(),
                AccentStart = colors.Start,
                AccentEnd = colors.End,
                IconKind = colors.Icon
            });
        }
    }

    private void RegisterCustomGameInternal(CustomGameDefinition custom)
    {
        var colors = PickPalette(custom.Title);
        _processToGame[custom.ProcessName] = new KnownGameDef(
            custom.ProcessName,
            custom.Title,
            custom.Platform,
            colors.Start,
            colors.End,
            colors.Icon);
    }

    public List<ActivityEventRecord> SampleRunningGames(PersistedState state, Process[] runningProcesses)
    {
        var newEvents = new List<ActivityEventRecord>();
        DateTime nowUtc = DateTime.UtcNow;
        long deltaSecs = (long)Math.Clamp((nowUtc - _lastTickUtc).TotalSeconds, 0, 15);
        _lastTickUtc = nowUtc;

        string weekKey = GetCurrentWeekKey();
        var detectedThisTick = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var proc in runningProcesses)
        {
            string procName = proc.ProcessName;

            // Special check: skip generic javaw unless window title mentions Minecraft
            if (procName.Equals("javaw", StringComparison.OrdinalIgnoreCase))
            {
                string title = "";
                try { title = proc.MainWindowTitle ?? ""; } catch { }
                if (!title.Contains("Minecraft", StringComparison.OrdinalIgnoreCase))
                    continue;
            }

            if (!_processToGame.TryGetValue(procName, out var def))
                continue;

            string gameId = $"game_{def.Title.ToLowerInvariant()}";
            if (!detectedThisTick.Add(gameId)) continue;

            var record = state.Games.FirstOrDefault(g =>
                g.Id.Equals(gameId, StringComparison.OrdinalIgnoreCase) ||
                g.Title.Equals(def.Title, StringComparison.OrdinalIgnoreCase));

            if (record == null)
            {
                record = new GameRecord
                {
                    Id = gameId,
                    Title = def.Title,
                    ProcessName = def.ProcessName,
                    Platform = def.Platform,
                    LastPlayedUtc = nowUtc,
                    TotalSecondsPlayed = 0,
                    LastSessionSeconds = 0,
                    WeeklySecondsPlayed = 0,
                    WeekKey = weekKey,
                    AccentStart = def.AccentStart,
                    AccentEnd = def.AccentEnd,
                    IconKind = def.IconKind
                };
                state.Games.Add(record);
            }

            if (record.WeekKey != weekKey)
            {
                record.WeekKey = weekKey;
                record.WeeklySecondsPlayed = 0;
            }

            if (!_currentlyRunningIds.Contains(gameId))
            {
                _currentlyRunningIds.Add(gameId);
                _activeSessionStartUtc[gameId] = nowUtc;
                record.LastSessionSeconds = 0;
                record.LastPlayedUtc = nowUtc;
                record.IsCurrentlyRunning = true;

                newEvents.Add(new ActivityEventRecord
                {
                    TimestampUtc = nowUtc,
                    Title = $"Game Launched: {def.Title}",
                    Detail = $"{def.ProcessName}.exe started ({def.Platform})",
                    Badge = "GAME_RUN",
                    Category = "PROC"
                });
            }
            else
            {
                record.IsCurrentlyRunning = true;
                record.LastPlayedUtc = nowUtc;
                record.TotalSecondsPlayed += deltaSecs;
                record.LastSessionSeconds += deltaSecs;
                record.WeeklySecondsPlayed += deltaSecs;
            }
        }

        // Detect exited games
        var exited = _currentlyRunningIds.Where(id => !detectedThisTick.Contains(id)).ToList();
        foreach (var id in exited)
        {
            _currentlyRunningIds.Remove(id);
            _activeSessionStartUtc.Remove(id);
            var rec = state.Games.FirstOrDefault(g => g.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (rec != null)
            {
                rec.IsCurrentlyRunning = false;
                rec.LastPlayedUtc = nowUtc;
                newEvents.Add(new ActivityEventRecord
                {
                    TimestampUtc = nowUtc,
                    Title = "Process Terminated",
                    Detail = $"{rec.ProcessName}.exe exited ({FormatDurationShort(rec.LastSessionSeconds)} played)",
                    Badge = "PROC_EXIT",
                    Category = "PROC"
                });
            }
        }

        // Ensure non-running flags are cleared
        foreach (var g in state.Games)
        {
            if (!detectedThisTick.Contains(g.Id))
                g.IsCurrentlyRunning = false;
        }

        return newEvents;
    }

    public (List<GameRecord> TopFive, string WeeklyTotalLabel) GetSummary(PersistedState state)
    {
        string weekKey = GetCurrentWeekKey();
        long weeklySeconds = state.Games
            .Where(g => g.WeekKey == weekKey)
            .Sum(g => g.WeeklySecondsPlayed);

        double hours = weeklySeconds / 3600.0;
        string weeklyLabel = hours < 0.1 && weeklySeconds > 0
            ? $"{Math.Max(1, weeklySeconds / 60)}m this week"
            : $"{hours:0.0}h this week";

        var top5 = state.Games
            .OrderByDescending(g => g.IsCurrentlyRunning ? 1 : 0)
            .ThenByDescending(g => g.LastPlayedUtc)
            .Take(5)
            .ToList();

        return (top5, weeklyLabel);
    }

    private void DiscoverSteamGames(PersistedState state)
    {
        try
        {
            string? steamPath = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath")?.ToString()
                             ?? Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam")?.GetValue("InstallPath")?.ToString()
                             ?? @"C:\Program Files (x86)\Steam";

            if (string.IsNullOrWhiteSpace(steamPath) || !Directory.Exists(steamPath))
                return;

            var libraryPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                Path.Combine(steamPath, "steamapps")
            };

            string vdfPath = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdfPath))
            {
                string vdfText = File.ReadAllText(vdfPath);
                foreach (Match m in Regex.Matches(vdfText, "\"path\"\\s+\"([^\"]+)\""))
                {
                    string lib = m.Groups[1].Value.Replace(@"\\", @"\");
                    string steamapps = Path.Combine(lib, "steamapps");
                    if (Directory.Exists(steamapps))
                        libraryPaths.Add(steamapps);
                }
            }

            foreach (var steamappsDir in libraryPaths)
            {
                if (!Directory.Exists(steamappsDir)) continue;
                foreach (var acfFile in Directory.EnumerateFiles(steamappsDir, "appmanifest_*.acf"))
                {
                    try
                    {
                        string content = File.ReadAllText(acfFile);
                        string appId = ExtractVdfValue(content, "appid");
                        string name = ExtractVdfValue(content, "name");
                        string installDir = ExtractVdfValue(content, "installdir");
                        string lastPlayedStr = ExtractVdfValue(content, "LastPlayed");

                        if (string.IsNullOrWhiteSpace(name)) continue;
                        if (name.Contains("Steamworks Common Redistributables", StringComparison.OrdinalIgnoreCase) ||
                            name.Contains("Proton", StringComparison.OrdinalIgnoreCase) ||
                            name.Contains("Steam Linux Runtime", StringComparison.OrdinalIgnoreCase))
                            continue;

                        // Register any top-level game executables for live process tracking
                        string fullGameDir = Path.Combine(steamappsDir, "common", installDir);
                        if (!string.IsNullOrWhiteSpace(installDir) && Directory.Exists(fullGameDir))
                        {
                            RegisterFolderExecutables(fullGameDir, name, "Steam");
                        }

                        if (long.TryParse(lastPlayedStr, out long unixTs) && unixTs > 1_000_000_000)
                        {
                            DateTime lastPlayedUtc = DateTimeOffset.FromUnixTimeSeconds(unixTs).UtcDateTime;
                            string gameId = $"game_{name.ToLowerInvariant()}";

                            var existing = state.Games.FirstOrDefault(g =>
                                g.Id.Equals(gameId, StringComparison.OrdinalIgnoreCase) ||
                                g.Title.Equals(name, StringComparison.OrdinalIgnoreCase));

                            if (existing == null)
                            {
                                var colors = PickPalette(name);
                                state.Games.Add(new GameRecord
                                {
                                    Id = gameId,
                                    Title = name,
                                    ProcessName = appId,
                                    Platform = "Steam",
                                    LastPlayedUtc = lastPlayedUtc,
                                    TotalSecondsPlayed = 0,
                                    LastSessionSeconds = 0,
                                    WeeklySecondsPlayed = 0,
                                    WeekKey = GetCurrentWeekKey(),
                                    AccentStart = colors.Start,
                                    AccentEnd = colors.End,
                                    IconKind = colors.Icon
                                });
                            }
                            else if (lastPlayedUtc > existing.LastPlayedUtc)
                            {
                                existing.LastPlayedUtc = lastPlayedUtc;
                            }
                        }
                    }
                    catch { }
                }
            }
        }
        catch { }
    }

    private void DiscoverEpicGames(PersistedState state)
    {
        try
        {
            string manifestsDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Epic", "EpicGamesLauncher", "Data", "Manifests");

            if (!Directory.Exists(manifestsDir)) return;

            foreach (var itemFile in Directory.EnumerateFiles(manifestsDir, "*.item"))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(itemFile));
                    var root = doc.RootElement;
                    string name = root.TryGetProperty("DisplayName", out var dn) ? dn.GetString() ?? "" : "";
                    string launchExe = root.TryGetProperty("LaunchExecutable", out var le) ? le.GetString() ?? "" : "";
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(launchExe)) continue;

                    string procName = Path.GetFileNameWithoutExtension(launchExe);
                    if (!string.IsNullOrWhiteSpace(procName) && !_processToGame.ContainsKey(procName))
                    {
                        var colors = PickPalette(name);
                        _processToGame[procName] = new KnownGameDef(procName, name, "Epic Games", colors.Start, colors.End, colors.Icon);
                    }
                }
                catch { }
            }
        }
        catch { }
    }

    private void RegisterFolderExecutables(string dir, string gameTitle, string platform)
    {
        try
        {
            string[] ignored = { "unins", "crash", "setup", "redist", "dxsetup", "vcredist", "vc_redist", "launcher", "unitycrashhandler", "easyanticheat" };
            var exes = Directory.EnumerateFiles(dir, "*.exe", SearchOption.TopDirectoryOnly).Take(6);
            var colors = PickPalette(gameTitle);

            foreach (var exe in exes)
            {
                string procName = Path.GetFileNameWithoutExtension(exe);
                if (string.IsNullOrWhiteSpace(procName)) continue;
                if (ignored.Any(ig => procName.Contains(ig, StringComparison.OrdinalIgnoreCase))) continue;

                if (!_processToGame.ContainsKey(procName))
                {
                    _processToGame[procName] = new KnownGameDef(procName, gameTitle, platform, colors.Start, colors.End, colors.Icon);
                }
            }
        }
        catch { }
    }

    private static string ExtractVdfValue(string vdf, string key)
    {
        var m = Regex.Match(vdf, $"\"{Regex.Escape(key)}\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : string.Empty;
    }

    private static (string Start, string End, string Icon) PickPalette(string seed)
    {
        int hash = Math.Abs(seed.GetHashCode());
        return Palette[hash % Palette.Length];
    }

    public static string GetCurrentWeekKey()
    {
        var cal = CultureInfo.InvariantCulture.Calendar;
        int week = cal.GetWeekOfYear(DateTime.Now, CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Monday);
        return $"{DateTime.Now.Year}-W{week:D2}";
    }

    public static string FormatDurationShort(long totalSeconds)
    {
        if (totalSeconds <= 0) return "Tracked";
        var ts = TimeSpan.FromSeconds(totalSeconds);
        if (ts.TotalMinutes < 1) return $"{ts.Seconds}s";
        if (ts.TotalHours < 1) return $"{ts.Minutes}m";
        return $"{(int)ts.TotalHours}h {ts.Minutes:D2}m";
    }
}
