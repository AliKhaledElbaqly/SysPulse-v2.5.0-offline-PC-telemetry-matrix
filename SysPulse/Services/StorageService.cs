// Copyright (c) 2026 @AliElbakly (alialbaqly@gmail.com). All rights reserved.
// SysPulse // PC Telemetry Matrix — Local Atomic JSON Persistence with Backup Recovery

using System;
using System.IO;
using System.Text.Json;
using SysPulse.Models;

namespace SysPulse.Services;

public sealed class StorageService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public string DataDirectory { get; }
    public string StateFilePath { get; }
    public string BackupFilePath { get; }

    public StorageService()
    {
        string preferred = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SysPulse");
        DataDirectory = ResolveWritableDirectory(preferred);
        StateFilePath = Path.Combine(DataDirectory, "telemetry.json");
        BackupFilePath = Path.Combine(DataDirectory, "telemetry.json.bak");
    }

    private static string ResolveWritableDirectory(string preferred)
    {
        try
        {
            Directory.CreateDirectory(preferred);
            string probe = Path.Combine(preferred, ".write_test");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return preferred;
        }
        catch
        {
            string fallback = Path.Combine(AppContext.BaseDirectory, "Data");
            try { Directory.CreateDirectory(fallback); } catch { }
            return fallback;
        }
    }

    public PersistedState Load()
    {
        Directory.CreateDirectory(DataDirectory);
        var state = TryDeserializeFile(StateFilePath) ?? TryDeserializeFile(BackupFilePath);
        if (state != null)
        {
            state.Settings ??= new AppSettings();
            state.Games ??= new();
            state.CustomGames ??= new();
            state.NetworkSessions ??= new();
            state.NetworkHourlyBuckets ??= new();
            state.NetworkDailyBuckets ??= new();
            state.Activities ??= new();
            if (state.Settings.MaxActivityHistory < 500)
                state.Settings.MaxActivityHistory = 500;
            return state;
        }

        return new PersistedState();
    }

    private static PersistedState? TryDeserializeFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<PersistedState>(json, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public void Save(PersistedState state)
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            string tempPath = StateFilePath + ".tmp";
            string json = JsonSerializer.Serialize(state, JsonOptions);
            File.WriteAllText(tempPath, json);

            if (File.Exists(StateFilePath))
            {
                try { File.Copy(StateFilePath, BackupFilePath, overwrite: true); } catch { }
            }

            try
            {
                File.Move(tempPath, StateFilePath, overwrite: true);
            }
            catch
            {
                File.Copy(tempPath, StateFilePath, overwrite: true);
                try { File.Delete(tempPath); } catch { }
            }
        }
        catch
        {
            // Ignore transient IO locks
        }
    }

    public string ExportSnapshotJson(TelemetrySnapshot snapshot)
    {
        Directory.CreateDirectory(DataDirectory);
        string exportPath = Path.Combine(DataDirectory, $"syspulse_export_{DateTime.Now:yyyyMMdd_HHmmss}.json");
        string json = JsonSerializer.Serialize(snapshot, JsonOptions);
        File.WriteAllText(exportPath, json);
        return exportPath;
    }
}
