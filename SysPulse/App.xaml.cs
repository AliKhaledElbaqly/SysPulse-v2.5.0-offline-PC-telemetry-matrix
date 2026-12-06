// Copyright (c) 2026 @AliElbakly (alialbaqly@gmail.com). All rights reserved.
// SysPulse // PC Telemetry Matrix — Single-Instance Application & System Tray Shell

using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using SysPulse.Services;
using Forms = System.Windows.Forms;

namespace SysPulse;

public partial class App : System.Windows.Application
{
    private const string MutexName = @"Global\SysPulse_Desktop_Matrix_SingleInstance";
    private const string ActivateEventName = @"Global\SysPulse_Desktop_Matrix_Activate";

    private Mutex? _singleInstanceMutex;
    private EventWaitHandle? _activateEvent;
    private Thread? _activateListenerThread;
    private TelemetryOrchestrator? _orchestrator;
    private MainWindow? _mainWindow;
    private Forms.NotifyIcon? _trayIcon;
    private Forms.ToolStripMenuItem? _startupMenuItem;
    private bool _isExiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Any(a => a.Equals("--self-test", StringComparison.OrdinalIgnoreCase)))
        {
            RunSelfTest(e.Args);
            Shutdown();
            return;
        }

        if (e.Args.Any(a => a.Equals("--capture-screenshots", StringComparison.OrdinalIgnoreCase)))
        {
            CaptureShowcaseScreenshots(e.Args);
            Shutdown();
            return;
        }

        _singleInstanceMutex = new Mutex(true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            // Signal the running instance to bring its window to the front
            try
            {
                using var evt = EventWaitHandle.OpenExisting(ActivateEventName);
                evt.Set();
            }
            catch { }

            Shutdown();
            return;
        }

        _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        _activateListenerThread = new Thread(ListenForActivation) { IsBackground = true };
        _activateListenerThread.Start();

        _orchestrator = new TelemetryOrchestrator();
        _orchestrator.Initialize();

        _mainWindow = new MainWindow(_orchestrator);
        MainWindow = _mainWindow;

        InitializeTrayIcon();

        bool startMinimized = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
        if (!startMinimized)
        {
            _mainWindow.Show();
        }
        else
        {
            _trayIcon?.ShowBalloonTip(2500, "SysPulse // Matrix", "Running silently offline in system tray.", Forms.ToolTipIcon.Info);
        }
    }

    private void ListenForActivation()
    {
        while (!_isExiting && _activateEvent != null)
        {
            try
            {
                if (_activateEvent.WaitOne(500))
                {
                    if (_isExiting) break;
                    Dispatcher.BeginInvoke(ShowMainWindow);
                }
            }
            catch
            {
                break;
            }
        }
    }

    private void InitializeTrayIcon()
    {
        Icon? icon = null;
        try
        {
            string icoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "syspulse.ico");
            if (File.Exists(icoPath))
                icon = new Icon(icoPath);
        }
        catch { }

        icon ??= SystemIcons.Application;

        var menu = new Forms.ContextMenuStrip();
        menu.BackColor = Color.FromArgb(17, 17, 21);
        menu.ForeColor = Color.FromArgb(244, 244, 245);

        var openItem = new Forms.ToolStripMenuItem("Open SysPulse Matrix");
        openItem.Font = new Font(openItem.Font, System.Drawing.FontStyle.Bold);
        openItem.Click += (_, _) => Dispatcher.Invoke(ShowMainWindow);

        var refreshItem = new Forms.ToolStripMenuItem("Refresh Matrix Now");
        refreshItem.Click += (_, _) => Dispatcher.Invoke(() => _mainWindow?.TriggerRefreshFromExternal());

        _startupMenuItem = new Forms.ToolStripMenuItem("Start with Windows")
        {
            CheckOnClick = true,
            Checked = StartupManager.IsEnabled()
        };
        _startupMenuItem.Click += (_, _) =>
        {
            bool target = _startupMenuItem.Checked;
            var settings = _orchestrator?.GetSettings();
            _orchestrator?.UpdateSettings(target, settings?.MinimizeToTrayOnClose ?? true);
            Dispatcher.Invoke(() => _mainWindow?.SyncSettingsUi());
        };

        var exitItem = new Forms.ToolStripMenuItem("Exit SysPulse");
        exitItem.Click += (_, _) => Dispatcher.Invoke(ExitApplication);

        menu.Items.Add(openItem);
        menu.Items.Add(refreshItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(_startupMenuItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(exitItem);

        _trayIcon = new Forms.NotifyIcon
        {
            Icon = icon,
            Text = "SysPulse // PC Telemetry Matrix — © @AliElbakly",
            ContextMenuStrip = menu,
            Visible = true
        };

        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(ShowMainWindow);
    }

    public void SyncTrayStartupCheckbox(bool enabled)
    {
        if (_startupMenuItem != null)
            _startupMenuItem.Checked = enabled;
    }

    public void ShowMainWindow()
    {
        if (_mainWindow == null) return;
        if (!_mainWindow.IsVisible)
            _mainWindow.Show();

        if (_mainWindow.WindowState == WindowState.Minimized)
            _mainWindow.WindowState = WindowState.Normal;

        _mainWindow.Activate();
        _mainWindow.Topmost = true;
        _mainWindow.Topmost = false;
        _mainWindow.Focus();
    }

    public void ShowTrayNotification(string title, string message)
    {
        _trayIcon?.ShowBalloonTip(2000, title, message, Forms.ToolTipIcon.None);
    }

    public void ExitApplication()
    {
        if (_isExiting) return;
        _isExiting = true;

        try
        {
            _activateEvent?.Set();
            _activateEvent?.Dispose();
        }
        catch { }

        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }

        _orchestrator?.Dispose();

        if (_mainWindow != null)
        {
            _mainWindow.AllowClose = true;
            _mainWindow.Close();
        }

        try { _singleInstanceMutex?.ReleaseMutex(); } catch { }
        _singleInstanceMutex?.Dispose();

        Shutdown();
    }

    private static void RunSelfTest(string[] args)
    {
        string outPath = Path.Combine(AppContext.BaseDirectory, "selftest_report.txt");
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--out", StringComparison.OrdinalIgnoreCase))
                outPath = args[i + 1];
        }

        using var orch = new TelemetryOrchestrator();
        orch.Initialize();
        var snap = orch.ForceRefresh(rescanEventLog: true);

        var lines = new System.Collections.Generic.List<string>
        {
            $"HOST: {snap.HostName}",
            $"OS: {snap.OsBadge}",
            $"USER: {snap.CurrentUser}",
            $"BOOT: {snap.Boot.DisplayTime} | {snap.Boot.RelativeTime} | {snap.Boot.DateText} | {snap.Boot.Badge}",
            $"SHUTDOWN: {snap.Shutdown.DisplayTime} | {snap.Shutdown.OffDurationText} | {snap.Shutdown.DateText} | {snap.Shutdown.Badge} | Clean={snap.Shutdown.IsClean}",
            $"UPTIME: {snap.SessionUptime} | IDLE: {snap.IdleDuration}",
            $"ADAPTER: {snap.ActiveAdapterName} | SESSIONS: {snap.NetworkSessions.Count}",
            $"BROWSER: {snap.LastBrowser.Name} | {snap.LastBrowser.Version} | Procs={snap.LastBrowser.ProcessCount} | RAM={snap.LastBrowser.WorkingSetBytes / 1048576.0:0.0} MB | PID={snap.LastBrowser.MainPid} | Running={snap.LastBrowser.IsRunning}",
            $"GAMES: {snap.LastGames.Count} ({snap.TotalGamingWeekLabel})",
            $"ACTIVITIES_STORED: {snap.TotalStoredActivities}"
        };

        foreach (var g in snap.LastGames)
            lines.Add($"  GAME: {g.Title} [{g.Platform}] Last={g.LastPlayedUtc.ToLocalTime():yyyy-MM-dd HH:mm}");

        foreach (var a in snap.Activities.Take(10))
            lines.Add($"  LOG: [{a.Category}/{a.Badge}] {a.TimestampUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss} | {a.Title} :: {a.Detail}");

        File.WriteAllLines(outPath, lines);
    }

    private static void CaptureShowcaseScreenshots(string[] args)
    {
        string outDir = Path.Combine(AppContext.BaseDirectory, "screenshots");
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--out-dir", StringComparison.OrdinalIgnoreCase))
                outDir = args[i + 1];
        }
        Directory.CreateDirectory(outDir);

        using var orch = new TelemetryOrchestrator();
        var win = new MainWindow(orch);
        var demo = BuildShowcaseSnapshot();

        // 1. Full Dashboard Overview (complete Bento Grid + all 3 Network Sessions + Copyright Footer)
        win.RenderShowcaseSnapshot(demo, showSettingsModal: false);
        RenderElementToPng(win, 1340, 1220, Path.Combine(outDir, "dashboard-overview.png"));

        // 2. Cropped Left Column (Full Last 5 Games + Full Last 3 Network Sessions)
        CropPng(Path.Combine(outDir, "dashboard-overview.png"), Path.Combine(outDir, "games-network-focus.png"), 12, 245, 768, 925);

        // 3. Cropped Right Column (Active Browser + Extended 500-Log Timeline)
        CropPng(Path.Combine(outDir, "dashboard-overview.png"), Path.Combine(outDir, "browser-activity-focus.png"), 774, 245, 554, 925);

        // 4. Settings & Offline Tools Modal (clean 16:10 framing)
        win.RenderShowcaseSnapshot(demo, showSettingsModal: true);
        RenderElementToPng(win, 1340, 900, Path.Combine(outDir, "settings-modal.png"));

        win.AllowClose = true;
    }

    private static void RenderElementToPng(Window win, int width, int height, string filePath)
    {
        if (win.Content is not FrameworkElement root) return;
        root.Width = width;
        root.Height = height;
        root.Measure(new System.Windows.Size(width, height));
        root.Arrange(new System.Windows.Rect(0, 0, width, height));
        root.UpdateLayout();

        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(
            width, height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        rtb.Render(root);

        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
        using var fs = File.Create(filePath);
        encoder.Save(fs);
    }

    private static void CropPng(string srcPath, string dstPath, int x, int y, int w, int h)
    {
        using var srcBmp = new Bitmap(srcPath);
        int cw = Math.Min(w, srcBmp.Width - x);
        int ch = Math.Min(h, srcBmp.Height - y);
        using var cropped = srcBmp.Clone(new Rectangle(x, y, cw, ch), srcBmp.PixelFormat);
        cropped.Save(dstPath, System.Drawing.Imaging.ImageFormat.Png);
    }

    private static Models.TelemetrySnapshot BuildShowcaseSnapshot()
    {
        DateTime nowUtc = DateTime.UtcNow;
        return new Models.TelemetrySnapshot
        {
            HostName = "DESKTOP-R9X7950",
            OsBadge = "WIN11-PRO • 26H2",
            CurrentUser = "AliElbakly",
            SyncedAt = DateTime.Now,
            Boot = new Models.BootInfo
            {
                BootTime = DateTime.Today.AddHours(9).AddMinutes(14),
                DisplayTime = "Today, 09:14 AM",
                RelativeTime = "8 hrs 06 mins ago",
                DateText = "2026-12-06",
                Badge = "Cold Boot • 11.4s"
            },
            Shutdown = new Models.ShutdownInfo
            {
                ShutdownTime = DateTime.Today.AddDays(-1).AddHours(23).AddMinutes(48),
                DisplayTime = "Yesterday, 11:48 PM",
                OffDurationText = "Off duration: 9h 26m",
                DateText = "2026-12-05",
                Badge = "Clean ACPI S5",
                IsClean = true
            },
            SessionUptime = new TimeSpan(8, 6, 14),
            IdleDuration = TimeSpan.FromMinutes(2),
            TotalGamingWeekLabel = "14.2h this week",
            ActiveAdapterName = "Realtek Gaming 2.5GbE Family Controller",
            LastGames = new System.Collections.Generic.List<Models.GameRecord>
            {
                new() { Id = "g1", Title = "Cyberpunk 2077", Platform = "Steam", LastPlayedUtc = nowUtc, LastSessionSeconds = 8100, IsCurrentlyRunning = true, AccentStart = "#FACC15", AccentEnd = "#D97706" },
                new() { Id = "g2", Title = "Counter-Strike 2", Platform = "Steam", LastPlayedUtc = nowUtc.AddHours(-14), LastSessionSeconds = 6480, AccentStart = "#F97316", AccentEnd = "#DC2626" },
                new() { Id = "g3", Title = "Elden Ring", Platform = "Steam", LastPlayedUtc = nowUtc.AddDays(-2), LastSessionSeconds = 11400, AccentStart = "#FCD34D", AccentEnd = "#A16207" },
                new() { Id = "g4", Title = "Valorant", Platform = "Riot Client", LastPlayedUtc = nowUtc.AddDays(-3), LastSessionSeconds = 4920, AccentStart = "#F43F5E", AccentEnd = "#B91C1C" },
                new() { Id = "g5", Title = "Forza Horizon 5", Platform = "Xbox App", LastPlayedUtc = nowUtc.AddDays(-5), LastSessionSeconds = 3240, AccentStart = "#EC4899", AccentEnd = "#9333EA" }
            },
            NetworkSessions = new System.Collections.Generic.List<Models.NetworkSessionRecord>
            {
                new() { SessionId = "s1", StartedUtc = nowUtc.AddHours(-8), LastUpdatedUtc = nowUtc, DownloadBytes = (long)(18.42 * 1024 * 1024 * 1024), UploadBytes = (long)(2.15 * 1024 * 1024 * 1024), PeakMbps = 642.4, IsCurrent = true },
                new() { SessionId = "s2", StartedUtc = nowUtc.AddDays(-1).AddHours(-7), LastUpdatedUtc = nowUtc.AddDays(-1), DownloadBytes = (long)(42.71 * 1024 * 1024 * 1024), UploadBytes = (long)(5.84 * 1024 * 1024 * 1024), PeakMbps = 810.2, IsCurrent = false },
                new() { SessionId = "s3", StartedUtc = nowUtc.AddDays(-2).AddHours(-5), LastUpdatedUtc = nowUtc.AddDays(-2), DownloadBytes = (long)(11.24 * 1024 * 1024 * 1024), UploadBytes = (long)(1.43 * 1024 * 1024 * 1024), PeakMbps = 495.8, IsCurrent = false }
            },
            LastBrowser = new Models.BrowserInfo
            {
                Name = "Brave Browser",
                ProcessName = "brave",
                Version = "v1.73.91",
                LastActiveUtc = nowUtc,
                LastActiveText = "Just now",
                ActiveWindowTitle = "AliElbakly/SysPulse — GitHub Repository",
                ProcessCount = 14,
                WorkingSetBytes = (long)(1.42 * 1024 * 1024 * 1024),
                MainPid = 8412,
                IsForeground = true,
                IsRunning = true,
                AccentStart = "#F97316",
                AccentEnd = "#F59E0B",
                BrowserKey = "brave"
            },
            TotalStoredActivities = 148,
            Activities = new System.Collections.Generic.List<Models.ActivityEventRecord>
            {
                new() { Id = "a1", TimestampUtc = nowUtc.AddSeconds(-12), Title = "Brave Browser focused", Detail = "AliElbakly/SysPulse — GitHub Repository", Badge = "WINDOW", Category = "WINDOW" },
                new() { Id = "a2", TimestampUtc = nowUtc.AddMinutes(-4), Title = "Game Launched: Cyberpunk 2077", Detail = "Cyberpunk2077.exe started (Steam)", Badge = "GAME_RUN", Category = "PROC" },
                new() { Id = "a3", TimestampUtc = nowUtc.AddMinutes(-19), Title = "VS Code focused", Detail = "TelemetryOrchestrator.cs — SysPulse", Badge = "WINDOW", Category = "WINDOW" },
                new() { Id = "a4", TimestampUtc = nowUtc.AddMinutes(-34), Title = "PnP Device Driver Event", Detail = "Logitech G Pro X Superlight HID configured", Badge = "USB_PNP", Category = "SYSTEM" },
                new() { Id = "a5", TimestampUtc = nowUtc.AddHours(-1), Title = "Process Terminated", Detail = "cs2.exe exited (1h 48m played)", Badge = "PROC_EXIT", Category = "PROC" },
                new() { Id = "a6", TimestampUtc = nowUtc.AddHours(-2), Title = "Workstation Unlocked", Detail = "User AliElbakly authenticated session", Badge = "AUTH_OK", Category = "POWER" },
                new() { Id = "a7", TimestampUtc = nowUtc.AddHours(-4), Title = "Power Status Changed", Detail = "AC adapter / High Performance plan active", Badge = "PWR_PLAN", Category = "POWER" },
                new() { Id = "a8", TimestampUtc = nowUtc.AddHours(-8), Title = "Windows Kernel Booted", Detail = "OS startup initialized (Microsoft-Windows-Kernel-General)", Badge = "SYS_BOOT", Category = "POWER" }
            }
        };
    }
}
