// Copyright (c) 2026 @AliElbakly (alialbaqly@gmail.com). All rights reserved.
// SysPulse // PC Telemetry Matrix — Bilingual Localization Service (Clean Modern Standard Arabic & English)

using System;
using System.Collections.Generic;
using System.Globalization;
using SysPulse.Models;

namespace SysPulse.Services;

public static class LocalizationService
{
    private static string _currentLanguage = "ar";

    public static string CurrentLanguage
    {
        get => _currentLanguage;
        set => _currentLanguage = NormalizeLanguage(value);
    }

    public static bool IsArabic => _currentLanguage == "ar";

    public static string NormalizeLanguage(string? lang)
    {
        if (string.IsNullOrWhiteSpace(lang)) return "ar";
        return lang.Trim().StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en" : "ar";
    }

    public static string Get(string key)
    {
        var dict = IsArabic ? Ar : En;
        if (dict.TryGetValue(key, out var val))
            return val;
        if (En.TryGetValue(key, out var fallback))
            return fallback;
        return key;
    }

    public static string Format(string key, params object[] args)
    {
        string template = Get(key);
        try
        {
            return string.Format(CultureInfo.InvariantCulture, template, args);
        }
        catch
        {
            return template;
        }
    }

    public static string FormatFriendlyDayTime(DateTime localTime)
    {
        DateTime today = DateTime.Today;
        if (!IsArabic)
        {
            string timePart = localTime.ToString("hh:mm tt", CultureInfo.InvariantCulture);
            if (localTime.Date == today) return $"Today, {timePart}";
            if (localTime.Date == today.AddDays(-1)) return $"Yesterday, {timePart}";
            return $"{localTime.ToString("MMM dd", CultureInfo.InvariantCulture)}, {timePart}";
        }

        string arTime = FormatArabicClock(localTime);
        if (localTime.Date == today) return $"اليوم، {arTime}";
        if (localTime.Date == today.AddDays(-1)) return $"أمس، {arTime}";
        return $"{localTime.Day} {ArabicMonth(localTime.Month)}، {arTime}";
    }

    public static string FormatArabicClock(DateTime localTime)
    {
        int hour12 = localTime.Hour % 12;
        if (hour12 == 0) hour12 = 12;
        string period = localTime.Hour >= 12 ? "م" : "ص";
        return $"{hour12:D2}:{localTime.Minute:D2} {period}";
    }

    private static string ArabicMonth(int month) => month switch
    {
        1 => "يناير",
        2 => "فبراير",
        3 => "مارس",
        4 => "أبريل",
        5 => "مايو",
        6 => "يونيو",
        7 => "يوليو",
        8 => "أغسطس",
        9 => "سبتمبر",
        10 => "أكتوبر",
        11 => "نوفمبر",
        12 => "ديسمبر",
        _ => month.ToString(CultureInfo.InvariantCulture)
    };

    public static string FormatRelativeAgo(TimeSpan span)
    {
        if (span.TotalSeconds < 0) span = TimeSpan.Zero;
        if (!IsArabic)
        {
            if (span.TotalSeconds < 60) return "Just now";
            if (span.TotalHours < 1) return $"{(int)span.TotalMinutes} mins ago";
            if (span.TotalDays < 1) return $"{(int)span.TotalHours} hrs {span.Minutes:D2} mins ago";
            return $"{(int)span.TotalDays}d {span.Hours}h {span.Minutes}m ago";
        }

        if (span.TotalSeconds < 60) return "الآن";
        if (span.TotalHours < 1)
        {
            int mins = (int)span.TotalMinutes;
            return mins == 1 ? "منذ دقيقة" : mins == 2 ? "منذ دقيقتين" : $"منذ {mins} دقيقة";
        }
        if (span.TotalDays < 1)
        {
            int hrs = (int)span.TotalHours;
            int mins = span.Minutes;
            return mins > 0
                ? $"منذ {hrs} س و {mins} د"
                : $"منذ {hrs} ساعة";
        }
        return $"منذ {(int)span.TotalDays} يوم و {span.Hours} س";
    }

    public static string FormatCompactSpan(TimeSpan span)
    {
        if (span.TotalSeconds < 0) span = TimeSpan.Zero;
        if (!IsArabic)
        {
            if (span.TotalSeconds < 60) return $"{(int)span.TotalSeconds}s";
            if (span.TotalHours < 1) return $"{(int)span.TotalMinutes}m {span.Seconds}s";
            if (span.TotalDays < 1) return $"{(int)span.TotalHours}h {span.Minutes}m";
            return $"{(int)span.TotalDays}d {span.Hours}h {span.Minutes}m";
        }

        if (span.TotalSeconds < 60) return $"{(int)span.TotalSeconds} ث";
        if (span.TotalHours < 1) return $"{(int)span.TotalMinutes} د {span.Seconds} ث";
        if (span.TotalDays < 1) return $"{(int)span.TotalHours} س {span.Minutes} د";
        return $"{(int)span.TotalDays} ي {span.Hours} س {span.Minutes} د";
    }

    public static string FormatIdleDuration(TimeSpan idle)
    {
        if (idle.TotalSeconds < 0) idle = TimeSpan.Zero;
        if (!IsArabic)
        {
            if (idle.TotalSeconds < 60) return $"{(int)idle.TotalSeconds}s";
            if (idle.TotalHours < 1) return $"{(int)idle.TotalMinutes}m";
            return $"{(int)idle.TotalHours}h {idle.Minutes:D2}m";
        }

        if (idle.TotalSeconds < 60) return $"{(int)idle.TotalSeconds} ث";
        if (idle.TotalHours < 1) return $"{(int)idle.TotalMinutes} د";
        return $"{(int)idle.TotalHours} س {idle.Minutes:D2} د";
    }

    public static string FormatDurationShort(long totalSeconds)
    {
        if (totalSeconds <= 0) return IsArabic ? "مُسجَّلة" : "Tracked";
        var ts = TimeSpan.FromSeconds(totalSeconds);
        if (!IsArabic)
        {
            if (ts.TotalMinutes < 1) return $"{ts.Seconds}s";
            if (ts.TotalHours < 1) return $"{ts.Minutes}m";
            return $"{(int)ts.TotalHours}h {ts.Minutes:D2}m";
        }

        if (ts.TotalMinutes < 1) return $"{ts.Seconds} ث";
        if (ts.TotalHours < 1) return $"{ts.Minutes} د";
        return $"{(int)ts.TotalHours} س {ts.Minutes:D2} د";
    }

    public static string FormatBytesFriendly(long bytes)
    {
        if (bytes < 0) bytes = 0;
        if (!IsArabic)
        {
            if (bytes < 1024) return $"{bytes} B";
            double kb = bytes / 1024.0;
            if (kb < 1024) return $"{kb:0.0} KB";
            double mb = kb / 1024.0;
            if (mb < 1024) return $"{mb:0.0} MB";
            double gb = mb / 1024.0;
            return $"{gb:0.00} GB";
        }

        if (bytes < 1024) return $"{bytes} بايت";
        double kbAr = bytes / 1024.0;
        if (kbAr < 1024) return $"{kbAr:0.0} ك.ب";
        double mbAr = kbAr / 1024.0;
        if (mbAr < 1024) return $"{mbAr:0.0} م.ب";
        double gbAr = mbAr / 1024.0;
        return $"{gbAr:0.00} ج.ب";
    }

    public static string FormatWeeklyGaming(string rawWeeklyLabel, List<GameRecord> games)
    {
        if (!IsArabic) return rawWeeklyLabel;

        // Parse simple English label like "14.2h this week" or "25m this week"
        if (rawWeeklyLabel.EndsWith("h this week", StringComparison.OrdinalIgnoreCase))
        {
            string num = rawWeeklyLabel[..^"h this week".Length].Trim();
            return $"{num} ساعة هذا الأسبوع";
        }
        if (rawWeeklyLabel.EndsWith("m this week", StringComparison.OrdinalIgnoreCase))
        {
            string num = rawWeeklyLabel[..^"m this week".Length].Trim();
            return $"{num} دقيقة هذا الأسبوع";
        }
        return rawWeeklyLabel;
    }

    public static string TranslateBootBadge(string badge)
    {
        if (!IsArabic || string.IsNullOrWhiteSpace(badge)) return badge;

        string durationSuffix = "";
        string core = badge;
        int dotIdx = badge.IndexOf('•');
        if (dotIdx >= 0)
        {
            core = badge[..dotIdx].Trim();
            string rawDur = badge[(dotIdx + 1)..].Trim();
            if (rawDur.EndsWith("s", StringComparison.OrdinalIgnoreCase))
                rawDur = rawDur[..^1] + " ث";
            durationSuffix = $" • {rawDur}";
        }

        string arCore = core switch
        {
            "Cold Boot" => "تشغيل كامل",
            "Fast Startup" => "تشغيل سريع",
            "Hibernate Resume" => "استئناف من السبات",
            "Warm Reboot" => "إعادة تشغيل",
            "System Boot" => "تشغيل النظام",
            _ => core
        };

        return arCore + durationSuffix;
    }

    public static string TranslateShutdownBadge(string badge)
    {
        if (!IsArabic || string.IsNullOrWhiteSpace(badge)) return badge;

        return badge switch
        {
            "Clean ACPI S5" => "إيقاف سليم",
            "Clean Restart" => "إعادة تشغيل سليمة",
            "Windows Update" => "تحديث ويندوز",
            "Unexpected Power Loss" => "انقطاع مفاجئ للطاقة",
            "Clean Local Shutdown" => "إيقاف محلي سليم",
            "Windows Logoff" => "تسجيل خروج",
            _ => badge
        };
    }

    public static string TranslateAdapterName(string adapter)
    {
        if (!IsArabic) return adapter;
        return adapter switch
        {
            "Offline / No Active Adapter" => "لا يوجد اتصال نشط بالشبكة",
            "No Active Network Adapter" => "لا توجد بطاقة شبكة نشطة",
            "Detecting adapter..." => "جارٍ التعرّف على بطاقة الشبكة...",
            "Network Interface" => "واجهة الشبكة",
            _ => adapter
        };
    }

    public static string TranslateBrowserName(string name)
    {
        if (!IsArabic) return name;
        return name switch
        {
            "No Browser Detected" or "No Browser Running" => "لا يوجد متصفح نشط حالياً",
            _ => name
        };
    }

    public static string TranslateBrowserVersion(string version)
    {
        if (!IsArabic) return version;
        return version switch
        {
            "Waiting for browser activity" => "في انتظار فتح أي متصفح",
            "Launch Chrome, Edge, Brave, or Firefox" => "افتح Chrome أو Edge أو Brave أو Firefox لبدء المتابعة",
            "Desktop Browser (64-bit)" => "متصفح سطح مكتب (64 بت)",
            _ => version
        };
    }

    public static string TranslateBrowserWindowTitle(string title)
    {
        if (!IsArabic) return title;
        return title switch
        {
            "No active window" => "لا توجد نافذة مفتوحة",
            "No active browser session" => "لا توجد جلسة تصفح نشطة",
            "Running in background" => "يعمل في الخلفية",
            _ => title
        };
    }

    public static string TranslateBrowserLastActive(BrowserInfo b)
    {
        if (!IsArabic) return b.LastActiveText;
        if (b.IsForeground) return "الآن";
        if (b.LastActiveUtc.HasValue)
            return FormatRelativeAgo(DateTime.UtcNow - b.LastActiveUtc.Value);

        return b.LastActiveText switch
        {
            "Just now" => "الآن",
            "Idle" => "خامل",
            "Closed" => "مغلق",
            _ => b.LastActiveText
        };
    }

    public static string TranslatePlatform(string platform)
    {
        if (!IsArabic) return platform;
        return platform.Equals("Local", StringComparison.OrdinalIgnoreCase) ? "محلي" : platform;
    }

    public static string TranslateAppDisplayName(string appKey, string displayName)
    {
        if (!IsArabic) return displayName;
        if (appKey.Equals("streaming", StringComparison.OrdinalIgnoreCase) ||
            displayName.Equals("Streaming", StringComparison.OrdinalIgnoreCase))
            return "البث والمشاهدة (Streaming)";
        if (appKey.Equals("system:windows", StringComparison.OrdinalIgnoreCase) ||
            displayName.Equals("Windows System", StringComparison.OrdinalIgnoreCase))
            return "نظام ويندوز";
        return displayName;
    }

    public static string TranslateAppCategory(string category)
    {
        string cat = (category ?? "APP").ToUpperInvariant();
        if (!IsArabic)
        {
            return cat switch
            {
                "BROWSER" => "Browser",
                "GAME" => "Game",
                "STREAMING" => "Streaming",
                "SYSTEM" => "System",
                _ => "App"
            };
        }

        return cat switch
        {
            "BROWSER" => "متصفح",
            "GAME" => "لعبة",
            "STREAMING" => "بث ومشاهدة",
            "SYSTEM" => "النظام",
            _ => "تطبيق"
        };
    }

    public static string FormatChartAxisLabel(DateTime localTime, string rangeKey)
    {
        if (rangeKey == "24H")
        {
            int h12 = localTime.Hour % 12;
            if (h12 == 0) h12 = 12;
            if (!IsArabic) return $"{h12}{(localTime.Hour >= 12 ? "p" : "a")}";
            return $"{h12}{(localTime.Hour >= 12 ? "م" : "ص")}";
        }

        if (rangeKey == "7D")
        {
            if (!IsArabic) return localTime.ToString("ddd", CultureInfo.InvariantCulture);
            return localTime.DayOfWeek switch
            {
                DayOfWeek.Saturday => "السبت",
                DayOfWeek.Sunday => "الأحد",
                DayOfWeek.Monday => "الاثنين",
                DayOfWeek.Tuesday => "الثلاثاء",
                DayOfWeek.Wednesday => "الأربعاء",
                DayOfWeek.Thursday => "الخميس",
                DayOfWeek.Friday => "الجمعة",
                _ => localTime.Day.ToString(CultureInfo.InvariantCulture)
            };
        }

        // 30D compact date label
        return localTime.ToString("d/M", CultureInfo.InvariantCulture);
    }

    public static string FormatChartTooltipTitle(DateTime localTime, bool isHourly)
    {
        if (isHourly)
        {
            DateTime end = localTime.AddHours(1);
            if (!IsArabic)
            {
                return $"{localTime.ToString("MMM dd", CultureInfo.InvariantCulture)} • {localTime:HH:00} – {end:HH:00}";
            }
            return $"{localTime.Day} {ArabicMonth(localTime.Month)} • {FormatArabicClock(localTime)} – {FormatArabicClock(end)}";
        }

        if (!IsArabic)
            return localTime.ToString("ddd, MMM dd, yyyy", CultureInfo.InvariantCulture);

        return $"{localTime.Day} {ArabicMonth(localTime.Month)} {localTime.Year}";
    }

    public static string TranslateBadge(string badge)
    {
        if (!IsArabic) return badge;
        return badge.ToUpperInvariant() switch
        {
            "WINDOW" => "نافذة",
            "PROC_RUN" => "تشغيل",
            "PROC_EXIT" => "إغلاق",
            "GAME_RUN" => "لعبة",
            "GAME_ADD" => "إضافة لعبة",
            "SYS_BOOT" => "تشغيل",
            "SYS_OFF" => "إيقاف",
            "PWR_WARN" => "تنبيه طاقة",
            "PWR_CRIT" => "انقطاع طاقة",
            "PWR_SLEEP" => "سكون",
            "PWR_WAKE" => "استيقاظ",
            "PWR_PLAN" => "طاقة",
            "AUTH_LOCK" => "قفل",
            "AUTH_OK" => "دخول",
            "AUTH_OFF" => "خروج",
            "REMOTE" => "اتصال بعيد",
            "SESSION" => "جلسة",
            "USB_PNP" => "جهاز متصل",
            "SERVICE" => "خدمة",
            "MATRIX" => "النظام",
            "CONFIG" => "إعدادات",
            "GPU_IO" => "رسوميات",
            "NET_FLOW" => "شبكة",
            "NET_SURGE" => "سحب عالٍ للإنترنت",
            _ => badge
        };
    }

    public static (string Title, string Detail, string Badge) TranslateActivity(ActivityEventRecord item)
    {
        if (!IsArabic)
            return (item.Title, item.Detail, item.Badge);

        string title = item.Title;
        string detail = item.Detail;
        string badge = TranslateBadge(item.Badge);

        // Dynamic prefixes / suffixes
        if (title.EndsWith(" focused", StringComparison.OrdinalIgnoreCase))
        {
            string app = title[..^" focused".Length];
            title = $"الانتقال إلى نافذة {app}";
        }
        else if (title.StartsWith("Game Launched: ", StringComparison.OrdinalIgnoreCase))
        {
            string game = title["Game Launched: ".Length..];
            title = $"بدء تشغيل لعبة: {game}";
            detail = detail.Replace(" started ", " قيد التشغيل ");
        }
        else if (title.StartsWith("Custom Game Registered: ", StringComparison.OrdinalIgnoreCase))
        {
            string game = title["Custom Game Registered: ".Length..];
            title = $"إضافة لعبة جديدة: {game}";
            if (detail.StartsWith("Tracking process ", StringComparison.OrdinalIgnoreCase))
                detail = "تتم متابعة العملية " + detail["Tracking process ".Length..];
        }
        else if (title.StartsWith("High Internet Usage: ", StringComparison.OrdinalIgnoreCase))
        {
            string appName = title["High Internet Usage: ".Length..];
            title = $"سحب إنترنت مرتفع: {TranslateAppDisplayName("", appName)}";
            detail = detail
                .Replace("Used ", "تم استهلاك ")
                .Replace(" — logged to internet_apps_audit.csv", " — تم التسجيل في ملف سجل الرقابة");
        }
        else
        {
            title = title switch
            {
                "SysPulse Telemetry Online" => "بدء عمل برنامج SysPulse",
                "Settings Updated" => "تحديث الإعدادات",
                "Activity Log Cleared" => "تم مسح سجل النشاط",
                "Application Launched" => "فتح برنامج",
                "Application Closed" => "إغلاق برنامج",
                "Process Terminated" => "إغلاق لعبة أو برنامج",
                "Workstation Locked" => "قفل شاشة الجهاز",
                "Workstation Unlocked" => "فتح قفل الجهاز",
                "Windows Session Logon" => "تسجيل الدخول إلى ويندوز",
                "Windows Session Logoff" => "تسجيل الخروج من ويندوز",
                "Remote Session Connected" => "بدء اتصال سطح مكتب بعيد",
                "Remote Session Disconnected" => "انتهاء اتصال سطح مكتب بعيد",
                "Session State Changed" => "تغيّر حالة الجلسة",
                "System Suspending" or "System Entered Sleep" => "دخول الجهاز في وضع السكون",
                "System Resumed" or "System Resumed from Sleep" => "عودة الجهاز من وضع السكون",
                "Power Status Changed" => "تغيّر حالة الطاقة أو البطارية",
                "Power Event" => "حدث طاقة",
                "Windows Kernel Booted" => "تشغيل نظام ويندوز",
                "System Shutdown Recorded" => "إيقاف تشغيل النظام بشكل سليم",
                "Unexpected Shutdown Detected" => "رصد إيقاف تشغيل مفاجئ",
                "Kernel Power Recovery" => "إعادة تشغيل بعد انقطاع غير متوقع",
                "Power Transition Requested" => "طلب إيقاف أو إعادة تشغيل",
                "PnP Device Driver Event" => "توصيل أو تعريف جهاز جديد",
                "Windows Service State" => "تغيّر حالة إحدى خدمات ويندوز",
                "System Session Ending" => "إنهاء جلسة النظام",
                _ => title
            };
        }

        // Clean simple Arabic detail translations for common built-in phrases
        if (detail.StartsWith("100% offline monitoring active", StringComparison.OrdinalIgnoreCase))
        {
            detail = "المراقبة المحلية نشطة الآن بدون إنترنت";
        }
        else if (detail.StartsWith("Local telemetry timeline reset by user", StringComparison.OrdinalIgnoreCase))
        {
            detail = "تم مسح السجل المحلي بناءً على طلبك";
        }
        else if (detail.EndsWith(" opened", StringComparison.OrdinalIgnoreCase))
        {
            detail = "تم فتح " + detail[..^" opened".Length];
        }
        else if (detail.EndsWith(" exited", StringComparison.OrdinalIgnoreCase))
        {
            detail = "تم إغلاق " + detail[..^" exited".Length];
        }
        else if (detail.Contains(" exited (", StringComparison.OrdinalIgnoreCase) && detail.EndsWith(" played)", StringComparison.OrdinalIgnoreCase))
        {
            int idx = detail.IndexOf(" exited (", StringComparison.OrdinalIgnoreCase);
            string exeName = detail[..idx];
            string dur = detail[(idx + " exited (".Length)..^" played)".Length];
            detail = $"تم إغلاق {exeName} — مدة اللعب: {dur}";
        }
        else if (detail.StartsWith("AC adapter / High Performance", StringComparison.OrdinalIgnoreCase))
        {
            detail = "الشاحن متصل / وضع الأداء العالي نشط";
        }
        else if (detail.StartsWith("OS startup initialized", StringComparison.OrdinalIgnoreCase))
        {
            detail = "بدأ تشغيل نظام التشغيل بنجاح";
        }
        else if (detail.StartsWith("Clean ACPI shutdown", StringComparison.OrdinalIgnoreCase))
        {
            detail = "تم إيقاف تشغيل الجهاز بشكل طبيعي وآمن";
        }
        else if (detail.Equals("Previous session ended unexpectedly", StringComparison.OrdinalIgnoreCase))
        {
            detail = "انتهت الجلسة السابقة بشكل مفاجئ (انقطاع كهرباء أو تعليق)";
        }
        else if (detail.Equals("System rebooted without clean shutdown", StringComparison.OrdinalIgnoreCase))
        {
            detail = "أُعيد تشغيل الجهاز دون إيقاف تشغيل سليم";
        }
        else if (detail.Equals("Low-power standby mode initiated", StringComparison.OrdinalIgnoreCase) ||
                 detail.Equals("Entering sleep / standby state", StringComparison.OrdinalIgnoreCase))
        {
            detail = "دخل الجهاز في وضع السكون لتوفير الطاقة";
        }
        else if (detail.Equals("Workstation woke from standby state", StringComparison.OrdinalIgnoreCase) ||
                 detail.Equals("Returned from sleep / standby", StringComparison.OrdinalIgnoreCase))
        {
            detail = "عاد الجهاز للعمل من وضع السكون";
        }
        else if (detail.Equals("AC adapter / battery / power plan updated", StringComparison.OrdinalIgnoreCase))
        {
            detail = "تغيّر مصدر الطاقة (الشاحن أو البطارية أو خطة الطاقة)";
        }
        else if (detail.StartsWith("Auto-start:", StringComparison.OrdinalIgnoreCase))
        {
            detail = detail
                .Replace("Auto-start:", "التشغيل التلقائي:")
                .Replace("Tray mode:", "وضع شريط المهام:")
                .Replace("ON", "مُفعَّل")
                .Replace("OFF", "مُعطَّل");
        }
        else if (detail.StartsWith("User ", StringComparison.OrdinalIgnoreCase) && detail.EndsWith(" locked desktop", StringComparison.OrdinalIgnoreCase))
        {
            detail = "تم قفل سطح المكتب من قِبل المستخدم";
        }
        else if (detail.StartsWith("User ", StringComparison.OrdinalIgnoreCase) && detail.EndsWith(" authenticated session", StringComparison.OrdinalIgnoreCase))
        {
            detail = "تم فتح قفل سطح المكتب بنجاح";
        }
        else if (detail.StartsWith("Recorded clean ", StringComparison.OrdinalIgnoreCase))
        {
            detail = "تم حفظ وقت إيقاف التشغيل محلياً";
        }

        return (title, detail, badge);
    }

    private static readonly Dictionary<string, string> Ar = new(StringComparer.Ordinal)
    {
        // Window & Header
        ["WindowTitle"] = "SysPulse — لوحة مراقبة الجهاز",
        ["BrandSubtitle"] = "مراقبة الجهاز",
        ["OfflineBadge"] = "محلي بدون إنترنت",
        ["OfflineBadgeTip"] = "يعمل البرنامج على جهازك فقط ولا يتصل بالإنترنت أبداً، وجميع بياناتك محفوظة محلياً.",
        ["HostLabel"] = "الجهاز: ",
        ["SyncedJustNow"] = "تم التحديث الآن",
        ["SyncedAt"] = "آخر تحديث: {0}",
        ["SystemOnline"] = "الجهاز يعمل",
        ["UptimePrefix"] = "تشغيل",
        ["BtnGuide"] = "شرح بسيط",
        ["BtnGuideTip"] = "شرح مبسّط وواضح لكل قسم في البرنامج بالعربية",
        ["BtnSettings"] = "الإعدادات",
        ["BtnSettingsTip"] = "الإعدادات، اختيار اللغة، إضافة لعبة مخصّصة، وتصدير البيانات",
        ["BtnRefresh"] = "تحديث البيانات",
        ["BtnRefreshTip"] = "إعادة فحص الجهاز وتحديث جميع الأرقام والسجلات الآن",
        ["BtnLangToggle"] = "EN",
        ["BtnLangToggleTip"] = "Switch interface to English",

        // Row 1: Power & Session
        ["CardBootTitle"] = "آخر تشغيل للجهاز",
        ["CardBootTip"] = "يُظهر وقت آخر مرة تم فيها تشغيل الحاسوب، ونوع التشغيل (كامل أو سريع أو إعادة تشغيل).",
        ["CardShutdownTitle"] = "آخر إيقاف للجهاز",
        ["CardShutdownTip"] = "يُظهر وقت آخر إيقاف تشغيل للجهاز، وكم ساعة ظل الجهاز مغلقاً، وهل كان الإيقاف سليماً أم مفاجئاً.",
        ["OffDurationPrefix"] = "مدة الإيقاف: {0}",
        ["OffDurationNA"] = "مدة الإيقاف: غير متوفرة",
        ["NoPriorShutdown"] = "لا يوجد سجل سابق",
        ["CardSessionTitle"] = "مدة التشغيل الحالية",
        ["CardSessionTip"] = "يعرض الوقت المستمر منذ تشغيل الجهاز حتى الآن، بالإضافة إلى وقت الخمول (عدم استخدام الفأرة أو لوحة المفاتيح).",
        ["LiveBadge"] = "مباشر",
        ["IdleLabel"] = "وقت الخمول: ",
        ["UserLabel"] = "المستخدم: ",

        // Games Widget
        ["GamesTitle"] = "آخر 5 ألعاب تم تشغيلها",
        ["GamesSubtitle"] = "رصد تلقائي لألعاب Steam و Epic والألعاب النشطة على الجهاز",
        ["GamesTip"] = "يتابع البرنامج ألعابك تلقائياً ويحسب مدة اللعب، كما يمكنك إضافة أي ملف لعبة (.exe) يدوياً.",
        ["BtnTrackGame"] = "+ إضافة لعبة",
        ["BtnTrackGameTip"] = "أضف ملف أي لعبة (.exe) يدوياً لمتابعة وقت لعبها",
        ["GamesEmptyTitle"] = "لم يتم رصد أي ألعاب بعد",
        ["GamesEmptyBody"] = "شغّل أي لعبة على جهازك (Steam أو Epic أو Riot أو Xbox)، أو اضغط «+ إضافة لعبة» بالأعلى لإضافة ملف لعبة يدوياً.",
        ["GameRunning"] = "قيد التشغيل",
        ["GamePlayingNow"] = "تلعب الآن",

        // Network Widget
        ["NetworkTitle"] = "استهلاك الإنترنت (آخر 3 جلسات)",
        ["NetworkTip"] = "يحسب حجم البيانات المُنزَّلة والمرفوعة وأعلى سرعة للشبكة خلال آخر 3 مرات شغّلت فيها الجهاز (قراءة محلية من بطاقة الشبكة فقط).",
        ["AdapterPrefix"] = "بطاقة الشبكة: {0}",
        ["DownloadLabel"] = "تنزيل",
        ["UploadLabel"] = "رفع",
        ["Session1"] = "الجلسة الأولى (الحالية)",
        ["Session2"] = "الجلسة الثانية (السابقة)",
        ["Session3"] = "الجلسة الثالثة",
        ["SessionActive"] = "نشطة",
        ["SessionNow"] = "الآن",
        ["PeakPrefix"] = "أعلى سرعة: {0} ميجابت/ث",
        ["SessionPending"] = "الجلسة رقم {0} — ستُسجَّل عند التشغيل القادم",
        ["RecordedLocally"] = "يُحفظ محلياً",

        // Network Usage Analytics & Top Apps (24h / 7d / Month)
        ["NetAnalyticsTitle"] = "تحليل استهلاك الإنترنت والتطبيقات",
        ["NetAnalyticsSubtitle"] = "عرض مرئي لحجم الاستخدام خلال آخر 24 ساعة أو 7 أيام أو شهر مع أكثر البرامج والألعاب استهلاكاً",
        ["NetAnalyticsTip"] = "يعرض رسماً بيانياً لاستهلاك الإنترنت (التنزيل والرفع) خلال 24 ساعة أو أسبوع أو شهر، مع قائمة أكثر البرامج والألعاب والبث استهلاكاً للبيانات محلياً.",
        ["Range24h"] = "آخر 24 ساعة",
        ["Range7d"] = "آخر 7 أيام",
        ["Range30d"] = "آخر شهر (30 يوماً)",
        ["KpiTotalLabel"] = "إجمالي الاستهلاك",
        ["KpiDownloadLabel"] = "إجمالي التنزيل",
        ["KpiUploadLabel"] = "إجمالي الرفع",
        ["KpiPeakLabel"] = "أعلى سرعة",
        ["MbpsUnit"] = "{0} ميجابت/ث",
        ["ChartHeading24h"] = "النشاط بالساعة — آخر 24 ساعة",
        ["ChartHeading7d"] = "النشاط اليومي — آخر 7 أيام",
        ["ChartHeading30d"] = "النشاط اليومي — آخر 30 يوماً",
        ["ChartNoData"] = "جارٍ تسجيل حركة الشبكة محلياً — سيظهر الرسم البياني تلقائياً مع استخدام الإنترنت.",
        ["TopAppsTitle"] = "أكثر البرامج والألعاب استهلاكاً للإنترنت",
        ["TopAppsSubtitle"] = "البرامج والمتصفحات والألعاب والبث الأكثر سحباً للبيانات في الفترة المختارة",
        ["TopAppsEmptyTitle"] = "لا توجد بيانات تطبيقات بعد في هذه الفترة",
        ["TopAppsEmptyBody"] = "بمجرد تصفح الإنترنت أو تشغيل لعبة أو مشاهدة فيديو، ستظهر هنا قائمة البرامج والألعاب الأكثر استهلاكاً تلقائياً.",
        ["ShareOfTotal"] = "{0}% من الإجمالي",
        ["ChartTooltipBody"] = "الإجمالي: {0}\nتنزيل: {1}  |  رفع: {2}",
        ["BtnOpenUsageLog"] = "سجل الرقابة (CSV)",
        ["BtnOpenUsageLogTip"] = "فتح مجلد ملفات سجل استهلاك الإنترنت الدائم (internet_apps_audit.csv و internet_daily_report.csv) بصيغة Excel",
        ["AccuracyKernelBadge"] = "دقة نواة 100%",
        ["AccuracyKernelTip"] = "وضع القياس الدقيق 100% من نواة ويندوز (ETW TCP/UDP) نشط حالياً لكل تطبيق ولعبة.",
        ["AccuracyEstimateBadge"] = "تقدير محلي • تفعيل دقة 100%",
        ["AccuracyEstimateTip"] = "إجمالي بطاقة الشبكة دقيق 100%، وتوزيع التطبيقات تقديري بدون صلاحية مسؤول. اضغط هنا لإعادة التشغيل كمسؤول وتفعيل قياس النواة الدقيق 100% لكل لعبة وبرنامج.",
        ["ToastAuditLogOpened"] = "تم حفظ أحدث السجلات وفتح مجلد سجل استهلاك الإنترنت (CSV)",
        ["ToastAdminCancelled"] = "تم إلغاء التشغيل كمسؤول — يستمر البرنامج بالعمل بشكل طبيعي",

        // Browser Widget
        ["BrowserTitle"] = "آخر متصفح نشط",
        ["BrowserTip"] = "يعرض المتصفح الذي تستخدمه حالياً أو آخر متصفح فُتح، مع عدد عملياته وحجم الذاكرة العشوائية (RAM) التي يستهلكها.",
        ["BrowserStatusFg"] = "نشط في الواجهة",
        ["BrowserStatusBg"] = "يعمل في الخلفية",
        ["BrowserStatusOff"] = "مغلق حالياً",
        ["BrowserProcsLabel"] = "العمليات",
        ["BrowserRamLabel"] = "الذاكرة (RAM)",
        ["BrowserPidLabel"] = "رقم العملية (PID)",
        ["BrowserProcsVal"] = "{0} عملية",

        // Activity Timeline Widget
        ["ActivityTitle"] = "سجل نشاط الجهاز",
        ["ActivitySubtitle"] = "سجل مرتّب لفتح النوافذ والبرامج وأحداث الطاقة والنظام",
        ["ActivityTip"] = "يسجّل تلقائياً أهم الأحداث على جهازك مثل فتح البرامج وقفل الشاشة وأحداث الطاقة (يحفظ حتى 500 حدث محلياً).",
        ["LiveStream"] = "بث مباشر",
        ["LogsTotal"] = "{0} / 500 حدث",
        ["LogsFiltered"] = "عرض {0} من أصل {1}",
        ["FilterAll"] = "الكل",
        ["FilterWindow"] = "النوافذ",
        ["FilterProc"] = "البرامج",
        ["FilterPower"] = "الطاقة",
        ["FilterSystem"] = "النظام",
        ["SearchPlaceholder"] = "ابحث في السجل (اسم برنامج أو حدث)...",
        ["NoMatchingLogs"] = "لا توجد أحداث مطابقة للبحث.",

        // Footer
        ["FooterLeft"] = "SysPulse — لوحة مراقبة الجهاز • يعمل محلياً 100% بدون إنترنت",

        // Settings Modal
        ["SettingsTitle"] = "الإعدادات والأدوات",
        ["SettingsSubtitle"] = "يعمل محلياً بدون إنترنت • يحفظ حتى 500 حدث على جهازك",
        ["SettingsLangLabel"] = "لغة الواجهة (Language)",
        ["SettingsLangAr"] = "العربية (الفصحى المبسّطة)",
        ["SettingsLangEn"] = "English",
        ["SettingsStartWin"] = "تشغيل البرنامج تلقائياً مع ويندوز في الخلفية",
        ["SettingsMinTray"] = "تصغير البرنامج إلى شريط المهام عند الإغلاق (مُفضَّل)",
        ["SettingsCustomGameHeader"] = "إضافة لعبة مخصّصة للمتابعة (.exe)",
        ["SettingsExeHint"] = "اختر ملف اللعبة (.exe) أو اكتب اسمه",
        ["SettingsTitleHint"] = "اسم اللعبة كما تريد عرضه",
        ["SettingsBrowse"] = "استعراض...",
        ["SettingsAddGame"] = "إضافة اللعبة للمتابعة",
        ["SettingsExport"] = "تصدير البيانات",
        ["SettingsDataFolder"] = "مجلد البيانات",
        ["SettingsClearLog"] = "مسح السجل",
        ["SettingsSecurityNote"] = "الخصوصية والأمان: هذا البرنامج لا يتصل بالإنترنت نهائياً، ولا يرسل أي معلومات خارج جهازك. جميع البيانات تُحفظ على جهازك فقط.",

        // Quick Guide Modal (Simple Arabic Explanation)
        ["GuideTitle"] = "شرح بسيط لبرنامج SysPulse",
        ["GuideSubtitle"] = "دليل سريع وواضح لفهم كل قسم في الشاشة بسهولة",
        ["GuideIntro"] = "برنامج SysPulse هو لوحة متابعة بسيطة وسريعة تعرض لك حالة حاسوبك ونشاطك اليومي في مكان واحد، وبخصوصية كاملة (بدون اتصال بالإنترنت نهائياً).",
        ["GuideSec1Title"] = "1. التشغيل والإيقاف ومدة العمل (الصف العلوي)",
        ["GuideSec1Body"] = "• آخر تشغيل للجهاز: يخبرك متى شغّلت الحاسوب آخر مرة وهل كان تشغيلاً كاملاً أم سريعاً.\n• آخر إيقاف للجهاز: يخبرك متى أغلقت الحاسوب آخر مرة وكم ساعة بقي مغلقاً، وهل أُغلق بشكل سليم أم انقطعت عنه الكهرباء.\n• مدة التشغيل الحالية: عدّاد مباشر للوقت منذ تشغيل الجهاز، مع عرض «وقت الخمول» (المدة التي لم تلمس فيها الفأرة أو لوحة المفاتيح).",
        ["GuideSec2Title"] = "2. آخر 5 ألعاب تم تشغيلها",
        ["GuideSec2Body"] = "يكتشف البرنامج ألعابك تلقائياً (من Steam و Epic و Riot وغيرها) ويعرض آخر 5 ألعاب لعبتها مع مدة اللعب. إذا لم تظهر لعبة معيّنة، اضغط «+ إضافة لعبة» واختر ملفها (.exe) ليتابعها فوراً.",
        ["GuideSec3Title"] = "3. استهلاك الإنترنت (الجلسات + 24 ساعة / 7 أيام / شهر + أكثر التطبيقات)",
        ["GuideSec3Body"] = "• آخر 3 جلسات: يعرض التنزيل (الأزرق) والرفع (البنفسجي) وأعلى سرعة في آخر 3 مرات شغّلت فيها الجهاز.\n• تحليل الاستهلاك الزمني: رسم بياني واضح يتيح التبديل بين آخر 24 ساعة أو آخر 7 أيام أو آخر شهر (30 يوماً).\n• أكثر البرامج والألعاب استهلاكاً: يعرض تلقائياً استهلاك كل متصفح أو لعبة (مثل Google Chrome و Fortnite) أو البث (Streaming)، مع دعم وضع «دقة نواة 100%» عند التشغيل كمسؤول.\n• سجل الرقابة الدائم (CSV): يحفظ تلقائياً ملفَي internet_apps_audit.csv و internet_daily_report.csv لمتابعة التحميلات والألعاب في Excel في أي وقت.",
        ["GuideSec4Title"] = "4. آخر متصفح نشط وسجل النشاط",
        ["GuideSec4Body"] = "• آخر متصفح نشط: يعرض المتصفح المفتوح حالياً (مثل Chrome أو Edge أو Brave) وحجم الذاكرة (RAM) التي يستهلكها.\n• سجل نشاط الجهاز: قائمة مرتّبة زمنياً بآخر 500 حدث (فتح نافذة، تشغيل برنامج، قفل الشاشة، سكون الجهاز) مع أزرار تصفية ومربع بحث سريع.",
        ["GuideSec5Title"] = "5. نصائح مفيدة",
        ["GuideSec5Body"] = "• عند إغلاق النافذة، يستمر البرنامج بهدوء بجوار الساعة في شريط المهام ليتابع الإحصاءات بدقة.\n• يمكنك التبديل بين العربية والإنجليزية في أي لحظة من الزر العلوي بدون فقدان أي بيانات.",
        ["GuideClose"] = "فهمت، إغلاق الشرح",

        // Toasts & Dialogs
        ["ToastRefreshed"] = "تم تحديث البيانات بنجاح ({0} حدث محفوظ محلياً)",
        ["ToastSettingsSaved"] = "تم حفظ الإعدادات محلياً",
        ["ToastLangSwitched"] = "تم التبديل إلى اللغة العربية الفصحى المبسّطة",
        ["ToastSelectGameFirst"] = "يرجى اختيار ملف اللعبة (.exe) أو كتابة اسمه أولاً",
        ["ToastGameAdded"] = "تمت إضافة اللعبة للمتابعة: {0}",
        ["ToastExported"] = "تم تصدير البيانات محلياً: {0}",
        ["ToastLogCleared"] = "تم مسح سجل النشاط المحلي",
        ["BrowseGameTitle"] = "اختر ملف تشغيل اللعبة (.exe)",
        ["BrowseGameFilter"] = "ملفات التشغيل (*.exe)|*.exe|كل الملفات (*.*)|*.*",

        // System Tray
        ["TrayOpen"] = "فتح لوحة SysPulse",
        ["TrayRefresh"] = "تحديث البيانات الآن",
        ["TrayStartWin"] = "التشغيل تلقائياً مع ويندوز",
        ["TrayExit"] = "إغلاق البرنامج نهائياً",
        ["TrayMinimizedTitle"] = "برنامج SysPulse يعمل في الخلفية",
        ["TrayMinimizedBody"] = "يستمر البرنامج في متابعة الألعاب والشبكة ونشاط الجهاز محلياً بدون إنترنت.",
        ["TraySilentStart"] = "يعمل البرنامج بهدوء في شريط المهام بدون إنترنت."
    };

    private static readonly Dictionary<string, string> En = new(StringComparer.Ordinal)
    {
        // Window & Header
        ["WindowTitle"] = "SysPulse // PC Telemetry Matrix",
        ["BrandSubtitle"] = "MATRIX",
        ["OfflineBadge"] = "OFFLINE LOCAL",
        ["OfflineBadgeTip"] = "Zero outbound network access — strictly local PC telemetry.",
        ["HostLabel"] = "HOST: ",
        ["SyncedJustNow"] = "Synced just now",
        ["SyncedAt"] = "Synced at {0}",
        ["SystemOnline"] = "System Online",
        ["UptimePrefix"] = "UP",
        ["BtnGuide"] = "Quick Guide",
        ["BtnGuideTip"] = "Simple explanation of every section in SysPulse",
        ["BtnSettings"] = "Settings",
        ["BtnSettingsTip"] = "Settings, language, custom games & offline export",
        ["BtnRefresh"] = "Refresh Matrix",
        ["BtnRefreshTip"] = "Rescan system telemetry and update all widgets immediately",
        ["BtnLangToggle"] = "العربية",
        ["BtnLangToggleTip"] = "التبديل إلى اللغة العربية الفصحى المبسّطة",

        // Row 1: Power & Session
        ["CardBootTitle"] = "LAST PC OPEN (BOOT)",
        ["CardBootTip"] = "Shows when your PC last started and the boot mode (Cold Boot, Fast Startup, or Restart).",
        ["CardShutdownTitle"] = "LAST PC CLOSE (SHUTDOWN)",
        ["CardShutdownTip"] = "Shows when your PC was last turned off, how long it stayed off, and whether the shutdown was clean.",
        ["OffDurationPrefix"] = "Off duration: {0}",
        ["OffDurationNA"] = "Off duration: N/A",
        ["NoPriorShutdown"] = "No prior record",
        ["CardSessionTitle"] = "ACTIVE SESSION UPTIME",
        ["CardSessionTip"] = "Live timer since Windows booted, plus keyboard/mouse idle duration.",
        ["LiveBadge"] = "LIVE",
        ["IdleLabel"] = "Idle time: ",
        ["UserLabel"] = "User: ",

        // Games Widget
        ["GamesTitle"] = "Last 5 Games Executed",
        ["GamesSubtitle"] = "Auto-detected from Steam, Epic & live process monitor",
        ["GamesTip"] = "Automatically tracks popular PC games and playtime, or register any custom .exe.",
        ["BtnTrackGame"] = "+ Track Game",
        ["BtnTrackGameTip"] = "Register a custom game .exe to track",
        ["GamesEmptyTitle"] = "No games detected yet",
        ["GamesEmptyBody"] = "Launch any PC game (Steam, Epic, Riot, Battle.net, Xbox) or click '+ Track Game' above to register a custom .exe.",
        ["GameRunning"] = "RUNNING",
        ["GamePlayingNow"] = "Playing now",

        // Network Widget
        ["NetworkTitle"] = "Network Telemetry (Last 3 Login Sessions)",
        ["NetworkTip"] = "Reads local NIC Download/Upload totals and peak Mbps across your last 3 Windows sessions.",
        ["AdapterPrefix"] = "Adapter: {0}",
        ["DownloadLabel"] = "Download",
        ["UploadLabel"] = "Upload",
        ["Session1"] = "Session #1 (Current)",
        ["Session2"] = "Session #2 (Previous)",
        ["Session3"] = "Session #3",
        ["SessionActive"] = "ACTIVE",
        ["SessionNow"] = "Now",
        ["PeakPrefix"] = "Peak: {0} Mbps",
        ["SessionPending"] = "Session #{0} — Pending next Windows login",
        ["RecordedLocally"] = "Recorded locally",

        // Network Usage Analytics & Top Apps (24h / 7d / Month)
        ["NetAnalyticsTitle"] = "Network Usage Analytics & Top Apps",
        ["NetAnalyticsSubtitle"] = "Visual breakdown for the last 24 hours, 7 days, and month plus top apps, games & streaming",
        ["NetAnalyticsTip"] = "Visualizes your Download & Upload history over 24 hours, 7 days, or 30 days alongside the top applications, browsers, games, and streaming activity.",
        ["Range24h"] = "Last 24 Hours",
        ["Range7d"] = "Last 7 Days",
        ["Range30d"] = "Month (30d)",
        ["KpiTotalLabel"] = "TOTAL USAGE",
        ["KpiDownloadLabel"] = "DOWNLOAD",
        ["KpiUploadLabel"] = "UPLOAD",
        ["KpiPeakLabel"] = "PEAK SPEED",
        ["MbpsUnit"] = "{0} Mbps",
        ["ChartHeading24h"] = "Hourly Traffic — Last 24 Hours",
        ["ChartHeading7d"] = "Daily Traffic — Last 7 Days",
        ["ChartHeading30d"] = "Daily Traffic — Last 30 Days",
        ["ChartNoData"] = "Recording local NIC activity — bars will populate automatically as traffic flows.",
        ["TopAppsTitle"] = "Top Internet Apps, Games & Streaming",
        ["TopAppsSubtitle"] = "Highest data consumers for the selected time window",
        ["TopAppsEmptyTitle"] = "No app traffic recorded for this window yet",
        ["TopAppsEmptyBody"] = "Browse the web, launch a game, or stream video — top data-consuming apps will appear here automatically.",
        ["ShareOfTotal"] = "{0}% of total",
        ["ChartTooltipBody"] = "Total: {0}\nDownload: {1}  |  Upload: {2}",
        ["BtnOpenUsageLog"] = "Audit Log (CSV)",
        ["BtnOpenUsageLogTip"] = "Open permanent Excel-ready internet usage logs (internet_apps_audit.csv & internet_daily_report.csv)",
        ["AccuracyKernelBadge"] = "100% Kernel Exact",
        ["AccuracyKernelTip"] = "Built-in Windows Kernel-Network ETW (TCP + UDP, IPv4 + IPv6) is active for exact per-process byte measurement.",
        ["AccuracyEstimateBadge"] = "Local Estimate • Enable 100%",
        ["AccuracyEstimateTip"] = "Total NIC usage is 100% exact; per-app split is estimated without Admin. Click to relaunch as Administrator for 100% Kernel-Exact per-app tracking.",
        ["ToastAuditLogOpened"] = "Flushed latest records & opened UsageLogs folder (CSV)",
        ["ToastAdminCancelled"] = "Admin elevation cancelled — continuing in standard mode",

        // Browser Widget
        ["BrowserTitle"] = "LAST ACTIVE BROWSER",
        ["BrowserTip"] = "Shows your active or most recently used web browser, process count, RAM usage, and Main PID.",
        ["BrowserStatusFg"] = "Foreground • Active",
        ["BrowserStatusBg"] = "Background • Running",
        ["BrowserStatusOff"] = "Inactive • Closed",
        ["BrowserProcsLabel"] = "PROCESSES",
        ["BrowserRamLabel"] = "MEMORY",
        ["BrowserPidLabel"] = "MAIN PID",
        ["BrowserProcsVal"] = "{0} Procs",

        // Activity Timeline Widget
        ["ActivityTitle"] = "Last Activity on PC",
        ["ActivitySubtitle"] = "Extended real-time kernel & user event log",
        ["ActivityTip"] = "Chronological history of window switches, app launches, and power/system events (up to 500 stored locally).",
        ["LiveStream"] = "LIVE STREAM",
        ["LogsTotal"] = "{0} / 500 LOGS",
        ["LogsFiltered"] = "{0} SHOWN • {1} STORED",
        ["FilterAll"] = "ALL",
        ["FilterWindow"] = "WINDOW",
        ["FilterProc"] = "PROC",
        ["FilterPower"] = "POWER",
        ["FilterSystem"] = "SYSTEM",
        ["SearchPlaceholder"] = "Filter log history (app, event, badge)...",
        ["NoMatchingLogs"] = "No matching activity logs.",

        // Footer
        ["FooterLeft"] = "SysPulse // PC Telemetry Matrix • 100% Offline Local Engine",

        // Settings Modal
        ["SettingsTitle"] = "SysPulse Settings & Tools",
        ["SettingsSubtitle"] = "100% offline local engine • up to 500 stored activity logs",
        ["SettingsLangLabel"] = "Interface Language",
        ["SettingsLangAr"] = "العربية (Arabic)",
        ["SettingsLangEn"] = "English",
        ["SettingsStartWin"] = "Start SysPulse silently with Windows (tray mode)",
        ["SettingsMinTray"] = "Minimize to System Tray when closing window (recommended)",
        ["SettingsCustomGameHeader"] = "TRACK CUSTOM GAME (.EXE)",
        ["SettingsExeHint"] = "Process name or path to .exe",
        ["SettingsTitleHint"] = "Display title (e.g. Cyberpunk 2077)",
        ["SettingsBrowse"] = "Browse...",
        ["SettingsAddGame"] = "Add Game to Tracker",
        ["SettingsExport"] = "Export JSON",
        ["SettingsDataFolder"] = "Data Folder",
        ["SettingsClearLog"] = "Clear Log",
        ["SettingsSecurityNote"] = "SECURITY: SysPulse has zero internet permissions, zero telemetry endpoints, and zero external dependencies. All history stays strictly on your PC.",

        // Quick Guide Modal
        ["GuideTitle"] = "SysPulse Quick Guide",
        ["GuideSubtitle"] = "A simple overview of every panel on your dashboard",
        ["GuideIntro"] = "SysPulse is a fast, 100% offline desktop dashboard that monitors your Windows PC activity locally with zero internet access.",
        ["GuideSec1Title"] = "1. Power & Active Session (Top Row)",
        ["GuideSec1Body"] = "• Last PC Open: Shows when Windows last started and the boot mode.\n• Last PC Close: Shows your previous shutdown time, off-duration, and whether it was clean.\n• Active Session Uptime: Live timer since boot plus keyboard/mouse idle time.",
        ["GuideSec2Title"] = "2. Last 5 Games Executed",
        ["GuideSec2Body"] = "Auto-detects installed Steam & Epic games and 55+ popular PC games live. Click '+ Track Game' to monitor any custom .exe.",
        ["GuideSec3Title"] = "3. Network Telemetry (Sessions + 24h / 7d / Month + Top Apps)",
        ["GuideSec3Body"] = "• Last 3 Sessions: Download (cyan), Upload (violet), and peak Mbps per Windows session.\n• Usage Timeline: Interactive stacked bar chart across Last 24 Hours, 7 Days, and Month (30d).\n• Top Internet Apps & Games: Tracks Google Chrome, Fortnite, Streaming, Steam, and more — supports 100% Kernel-Exact ETW mode when run as Administrator.\n• Permanent CSV Audit Logs: Automatically saves internet_apps_audit.csv & internet_daily_report.csv for Excel review and download monitoring.",
        ["GuideSec4Title"] = "4. Active Browser & Activity Timeline",
        ["GuideSec4Body"] = "• Last Active Browser: Tracks running browsers, memory (RAM), process count, and Main PID.\n• Last Activity on PC: Searchable timeline of up to 500 local events with category filter pills.",
        ["GuideSec5Title"] = "5. Helpful Tips",
        ["GuideSec5Body"] = "• Closing the window minimizes SysPulse quietly to the System Tray so tracking never stops.\n• Switch anytime between Arabic and English using the top bar button with zero data loss.",
        ["GuideClose"] = "Got it, Close Guide",

        // Toasts & Dialogs
        ["ToastRefreshed"] = "Telemetry matrix synchronized ({0} offline logs)",
        ["ToastSettingsSaved"] = "Preferences saved locally",
        ["ToastLangSwitched"] = "Switched interface to English",
        ["ToastSelectGameFirst"] = "Select or enter a game .exe name first",
        ["ToastGameAdded"] = "Now tracking game: {0}",
        ["ToastExported"] = "Exported offline JSON: {0}",
        ["ToastLogCleared"] = "Local activity history cleared",
        ["BrowseGameTitle"] = "Select Game Executable (.exe)",
        ["BrowseGameFilter"] = "Executables (*.exe)|*.exe|All files (*.*)|*.*",

        // System Tray
        ["TrayOpen"] = "Open SysPulse Matrix",
        ["TrayRefresh"] = "Refresh Matrix Now",
        ["TrayStartWin"] = "Start with Windows",
        ["TrayExit"] = "Exit SysPulse",
        ["TrayMinimizedTitle"] = "SysPulse running in tray",
        ["TrayMinimizedBody"] = "Still tracking games, network sessions, and PC activity offline.",
        ["TraySilentStart"] = "Running silently offline in system tray."
    };
}
