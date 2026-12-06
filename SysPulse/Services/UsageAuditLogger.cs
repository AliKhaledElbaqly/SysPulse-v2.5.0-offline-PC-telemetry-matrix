// Copyright (c) 2026 @AliElbakly (alialbaqly@gmail.com). All rights reserved.
// SysPulse // PC Telemetry Matrix — Dedicated Permanent Internet Usage Audit Logs (CSV / Excel Ready)

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SysPulse.Models;

namespace SysPulse.Services;

public sealed class UsageAuditLogger
{
    private const long SurgeLogThresholdBytes = 100L * 1024 * 1024;       // 100 MB -> immediate CSV audit entry
    private const long TimelineAlertThresholdBytes = 250L * 1024 * 1024;  // 250 MB -> activity timeline watchdog alert
    private const long PeriodicMinBytes = 5L * 1024 * 1024;               // 5 MB -> 30-min periodic checkpoint
    private const long FlushMinBytes = 1L * 1024 * 1024;                  // 1 MB -> clean exit flush

    private const string AppsAuditHeader =
        "Date,Time,App_Name,Category,Download_MB,Upload_MB,Total_MB,Total_Readable,Peak_Mbps,Event_Type,Accuracy_Mode";

    private const string DailyReportHeader =
        "Date,Total_Download_GB,Total_Upload_GB,Total_GB,Peak_Mbps,Top_App_1,Top_App_2,Top_App_3,Accuracy_Mode";

    private static readonly Encoding Utf8Bom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

    private sealed class PendingAppCounter
    {
        public string AppKey = "";
        public string DisplayName = "";
        public string Category = "APP";
        public long PendingDownloadBytes;
        public long PendingUploadBytes;
        public long AlertAccumulatedBytes;
        public double PeakMbps;
    }

    private readonly Dictionary<string, PendingAppCounter> _pendingByApp = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _lastPeriodicFlushUtc = DateTime.UtcNow;
    private DateTime _lastDailySyncUtc = DateTime.MinValue;

    public string LogsDirectory { get; }
    public string AppsAuditFilePath { get; }
    public string DailyReportFilePath { get; }

    public UsageAuditLogger(string dataDirectory)
    {
        LogsDirectory = Path.Combine(dataDirectory, "UsageLogs");
        AppsAuditFilePath = Path.Combine(LogsDirectory, "internet_apps_audit.csv");
        DailyReportFilePath = Path.Combine(LogsDirectory, "internet_daily_report.csv");
        EnsureLogFilesInitialized();
    }

    public void EnsureLogFilesInitialized()
    {
        try
        {
            Directory.CreateDirectory(LogsDirectory);

            if (!File.Exists(AppsAuditFilePath))
            {
                File.WriteAllText(AppsAuditFilePath, AppsAuditHeader + Environment.NewLine, Utf8Bom);
            }

            if (!File.Exists(DailyReportFilePath))
            {
                File.WriteAllText(DailyReportFilePath, DailyReportHeader + Environment.NewLine, Utf8Bom);
            }

            string readmePath = Path.Combine(LogsDirectory, "README_LOGS.txt");
            if (!File.Exists(readmePath))
            {
                File.WriteAllText(
                    readmePath,
                    "SysPulse — سجل رقابة استهلاك الإنترنت / Internet Usage Audit Logs\r\n" +
                    "=================================================================\r\n\r\n" +
                    "1) internet_apps_audit.csv\r\n" +
                    "   • سجل تفصيلي دائم لكل برنامج أو لعبة أو بث يستهلك الإنترنت.\r\n" +
                    "   • يسجّل تلقائياً كل 30 دقيقة، وفوراً عند سحب 100 ميجابايت أو أكثر من أي تطبيق أو لعبة، وعند إغلاق الجهاز.\r\n" +
                    "   • Detailed permanent log of per-app, game, and streaming internet usage (opens directly in Excel).\r\n\r\n" +
                    "2) internet_daily_report.csv\r\n" +
                    "   • تقرير يومي دائم لا يُحذف — صف واحد لكل يوم يوضح إجمالي استهلاك اليوم وأكثر 3 تطبيقات استهلاكاً.\r\n" +
                    "   • Permanent daily summary ledger (one row per day + Top 3 apps) for long-term monthly/yearly oversight.\r\n",
                    Utf8Bom);
            }
        }
        catch
        {
            // Ignore transient IO locks
        }
    }

    public List<ActivityEventRecord> RecordTick(
        List<NetworkAppUsageEntry> appDeltas,
        NetworkBucketRecord? todayBucket,
        double currentMbps,
        bool isKernelExact)
    {
        var watchdogAlerts = new List<ActivityEventRecord>();
        DateTime nowUtc = DateTime.UtcNow;
        DateTime nowLocal = nowUtc.ToLocalTime();
        string accuracyTag = isKernelExact ? "Kernel-Exact (100%)" : "Local-Estimate";

        if (appDeltas.Count > 0)
        {
            foreach (var d in appDeltas)
            {
                if (d.DownloadBytes <= 0 && d.UploadBytes <= 0) continue;

                if (!_pendingByApp.TryGetValue(d.AppKey, out var acc))
                {
                    acc = new PendingAppCounter
                    {
                        AppKey = d.AppKey,
                        DisplayName = d.DisplayName,
                        Category = d.Category
                    };
                    _pendingByApp[d.AppKey] = acc;
                }

                acc.DisplayName = d.DisplayName;
                acc.Category = d.Category;
                acc.PendingDownloadBytes += d.DownloadBytes;
                acc.PendingUploadBytes += d.UploadBytes;
                acc.AlertAccumulatedBytes += d.DownloadBytes + d.UploadBytes;
                if (currentMbps > acc.PeakMbps) acc.PeakMbps = currentMbps;

                long pendingTotal = acc.PendingDownloadBytes + acc.PendingUploadBytes;
                if (pendingTotal >= SurgeLogThresholdBytes)
                {
                    AppendAppAuditRow(nowLocal, acc, "HIGH_USAGE_SURGE", accuracyTag);
                    acc.PendingDownloadBytes = 0;
                    acc.PendingUploadBytes = 0;
                    acc.PeakMbps = 0;
                }

                if (acc.AlertAccumulatedBytes >= TimelineAlertThresholdBytes)
                {
                    string readable = FormatReadableEnglish(acc.AlertAccumulatedBytes);
                    watchdogAlerts.Add(new ActivityEventRecord
                    {
                        TimestampUtc = nowUtc,
                        Title = $"High Internet Usage: {acc.DisplayName}",
                        Detail = $"Used {readable} ({acc.Category}) — logged to internet_apps_audit.csv",
                        Badge = "NET_SURGE",
                        Category = "SYSTEM"
                    });
                    acc.AlertAccumulatedBytes = 0;
                }
            }
        }

        // Periodic 30-minute audit checkpoint
        if ((nowUtc - _lastPeriodicFlushUtc).TotalMinutes >= 30)
        {
            _lastPeriodicFlushUtc = nowUtc;
            FlushPendingApps(nowLocal, PeriodicMinBytes, "PERIODIC_30M", accuracyTag);
        }

        // Update today's row in permanent daily summary CSV every 60 seconds
        if (todayBucket != null && (nowUtc - _lastDailySyncUtc).TotalSeconds >= 60)
        {
            _lastDailySyncUtc = nowUtc;
            UpsertDailyReportRow(todayBucket, accuracyTag);
        }

        return watchdogAlerts;
    }

    public void FlushAll(NetworkBucketRecord? todayBucket, bool isKernelExact, string reason = "SESSION_FLUSH")
    {
        string accuracyTag = isKernelExact ? "Kernel-Exact (100%)" : "Local-Estimate";
        FlushPendingApps(DateTime.Now, FlushMinBytes, reason, accuracyTag);
        if (todayBucket != null)
        {
            UpsertDailyReportRow(todayBucket, accuracyTag);
        }
    }

    private void FlushPendingApps(DateTime nowLocal, long minBytes, string eventType, string accuracyTag)
    {
        var lines = new List<string>();
        foreach (var acc in _pendingByApp.Values.OrderByDescending(a => a.PendingDownloadBytes + a.PendingUploadBytes))
        {
            long total = acc.PendingDownloadBytes + acc.PendingUploadBytes;
            if (total < minBytes) continue;

            lines.Add(BuildAppAuditCsvLine(nowLocal, acc, eventType, accuracyTag));
            acc.PendingDownloadBytes = 0;
            acc.PendingUploadBytes = 0;
            acc.PeakMbps = 0;
        }

        if (lines.Count > 0)
        {
            AppendLinesSafe(AppsAuditFilePath, AppsAuditHeader, lines);
        }
    }

    private void AppendAppAuditRow(DateTime nowLocal, PendingAppCounter acc, string eventType, string accuracyTag)
    {
        string line = BuildAppAuditCsvLine(nowLocal, acc, eventType, accuracyTag);
        AppendLinesSafe(AppsAuditFilePath, AppsAuditHeader, new[] { line });
    }

    private static string BuildAppAuditCsvLine(DateTime localTime, PendingAppCounter acc, string eventType, string accuracyTag)
    {
        double dlMb = acc.PendingDownloadBytes / (1024.0 * 1024.0);
        double ulMb = acc.PendingUploadBytes / (1024.0 * 1024.0);
        long totalBytes = acc.PendingDownloadBytes + acc.PendingUploadBytes;
        double totalMb = totalBytes / (1024.0 * 1024.0);

        return string.Join(",",
            localTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            localTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
            CsvEscape(acc.DisplayName),
            CsvEscape(acc.Category),
            dlMb.ToString("0.00", CultureInfo.InvariantCulture),
            ulMb.ToString("0.00", CultureInfo.InvariantCulture),
            totalMb.ToString("0.00", CultureInfo.InvariantCulture),
            CsvEscape(FormatReadableEnglish(totalBytes)),
            acc.PeakMbps.ToString("0.0", CultureInfo.InvariantCulture),
            CsvEscape(eventType),
            CsvEscape(accuracyTag));
    }

    private void UpsertDailyReportRow(NetworkBucketRecord dayBucket, string accuracyTag)
    {
        try
        {
            EnsureLogFilesInitialized();

            string dateKey = dayBucket.BucketKey;
            double dlGb = dayBucket.DownloadBytes / (1024.0 * 1024.0 * 1024.0);
            double ulGb = dayBucket.UploadBytes / (1024.0 * 1024.0 * 1024.0);
            double totalGb = dlGb + ulGb;

            var top3 = (dayBucket.Apps ?? new List<NetworkAppUsageEntry>())
                .Where(a => a.DownloadBytes + a.UploadBytes > 0)
                .OrderByDescending(a => a.DownloadBytes + a.UploadBytes)
                .Take(3)
                .Select(a => $"{a.DisplayName} ({FormatReadableEnglish(a.DownloadBytes + a.UploadBytes)})")
                .ToList();

            while (top3.Count < 3) top3.Add("-");

            string newRow = string.Join(",",
                dateKey,
                dlGb.ToString("0.000", CultureInfo.InvariantCulture),
                ulGb.ToString("0.000", CultureInfo.InvariantCulture),
                totalGb.ToString("0.000", CultureInfo.InvariantCulture),
                dayBucket.PeakMbps.ToString("0.0", CultureInfo.InvariantCulture),
                CsvEscape(top3[0]),
                CsvEscape(top3[1]),
                CsvEscape(top3[2]),
                CsvEscape(accuracyTag));

            var allLines = File.Exists(DailyReportFilePath)
                ? File.ReadAllLines(DailyReportFilePath, Utf8Bom).ToList()
                : new List<string> { DailyReportHeader };

            if (allLines.Count == 0 || !allLines[0].StartsWith("Date,", StringComparison.OrdinalIgnoreCase))
            {
                allLines.Insert(0, DailyReportHeader);
            }

            int existingIdx = allLines.FindIndex(1, l => l.StartsWith(dateKey + ",", StringComparison.Ordinal));
            if (existingIdx >= 0)
                allLines[existingIdx] = newRow;
            else
                allLines.Add(newRow);

            string tempPath = DailyReportFilePath + ".tmp";
            File.WriteAllLines(tempPath, allLines, Utf8Bom);
            try
            {
                File.Move(tempPath, DailyReportFilePath, overwrite: true);
            }
            catch
            {
                File.Copy(tempPath, DailyReportFilePath, overwrite: true);
                try { File.Delete(tempPath); } catch { }
            }
        }
        catch
        {
            // Ignore transient locks (e.g. if user currently has the CSV open in Excel)
        }
    }

    private void AppendLinesSafe(string filePath, string header, IEnumerable<string> lines)
    {
        try
        {
            EnsureLogFilesInitialized();
            if (!File.Exists(filePath))
            {
                File.WriteAllText(filePath, header + Environment.NewLine, Utf8Bom);
            }
            File.AppendAllLines(filePath, lines, Utf8Bom);
        }
        catch
        {
            // Ignore transient locks if user currently has CSV open in Excel
        }
    }

    private static string CsvEscape(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        return value;
    }

    private static string FormatReadableEnglish(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        double kb = bytes / 1024.0;
        if (kb < 1024) return $"{kb:0.0} KB";
        double mb = kb / 1024.0;
        if (mb < 1024) return $"{mb:0.0} MB";
        return $"{mb / 1024.0:0.00} GB";
    }
}
