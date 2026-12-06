// Copyright (c) 2026 @AliElbakly (alialbaqly@gmail.com). All rights reserved.
// SysPulse // PC Telemetry Matrix — Obsidian Bento WPF Dashboard (Arabic & English)

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using SysPulse.Models;
using SysPulse.Services;

namespace SysPulse;

public partial class MainWindow : Window
{
    private readonly TelemetryOrchestrator _orchestrator;
    private readonly DispatcherTimer _clockTimer;
    private readonly DispatcherTimer _toastTimer;

    private TelemetrySnapshot? _latestSnapshot;
    private string _activeCategoryFilter = "ALL";
    private string _activeNetRange = "24H";
    private string _searchQuery = "";
    private string _lastActivityRenderKey = "";
    private bool _suppressSettingsChange;
    private bool _shownTrayHintOnce;
    private static readonly Dictionary<string, SolidColorBrush> BrushCache = new(StringComparer.OrdinalIgnoreCase);

    public bool AllowClose { get; set; }

    public MainWindow(TelemetryOrchestrator orchestrator)
    {
        InitializeComponent();
        _orchestrator = orchestrator;

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.EnableDarkTitleBar(hwnd);
        };

        // Start subtle online dot pulse animation
        StartOnlinePingAnimation();

        // Live 1-second session uptime & idle clock
        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) => UpdateLiveClocks();
        _clockTimer.Start();

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.2) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            FadeToast(false);
        };

        _orchestrator.SnapshotUpdated += OnSnapshotUpdated;

        var settings = _orchestrator.GetSettings();
        ApplyLanguage(settings.Language, save: false, showToast: false);
        SyncSettingsUi();

        // Initial sync
        var initial = _orchestrator.ForceRefresh(rescanEventLog: false);
        RenderSnapshot(initial);
    }

    public void ApplyLanguage(string language, bool save, bool showToast)
    {
        string normalized = LocalizationService.NormalizeLanguage(language);
        LocalizationService.CurrentLanguage = normalized;

        if (save)
        {
            _orchestrator.UpdateLanguage(normalized);
        }

        bool isAr = LocalizationService.IsArabic;
        var fontSans = (System.Windows.Media.FontFamily)FindResource("FontSans");
        var fontMono = (System.Windows.Media.FontFamily)FindResource("FontMono");
        var labelFont = isAr ? fontSans : fontMono;

        Title = LocalizationService.Get("WindowTitle");
        MainRootGrid.FlowDirection = isAr ? System.Windows.FlowDirection.RightToLeft : System.Windows.FlowDirection.LeftToRight;

        // Header
        TxtBrandSubtitle.Text = LocalizationService.Get("BrandSubtitle");
        TxtBrandSubtitle.FontFamily = labelFont;
        TxtOfflineBadge.Text = LocalizationService.Get("OfflineBadge");
        TxtOfflineBadge.FontFamily = labelFont;
        BorderOfflineBadge.ToolTip = LocalizationService.Get("OfflineBadgeTip");

        TxtHostLabel.Text = LocalizationService.Get("HostLabel");
        TxtSystemOnline.Text = LocalizationService.Get("SystemOnline");
        TxtUptimePrefix.Text = LocalizationService.Get("UptimePrefix") + " ";
        TxtUptimePrefix.FontFamily = labelFont;

        TxtBtnGuide.Text = LocalizationService.Get("BtnGuide");
        BtnGuide.ToolTip = LocalizationService.Get("BtnGuideTip");

        TxtBtnLangToggle.Text = LocalizationService.Get("BtnLangToggle");
        BtnLangToggle.ToolTip = LocalizationService.Get("BtnLangToggleTip");

        TxtBtnSettings.Text = LocalizationService.Get("BtnSettings");
        BtnSettings.ToolTip = LocalizationService.Get("BtnSettingsTip");

        TxtBtnRefresh.Text = LocalizationService.Get("BtnRefresh");
        BtnRefresh.ToolTip = LocalizationService.Get("BtnRefreshTip");

        // Row 1: Power & Session Cards + Tooltips
        TxtCardBootTitle.Text = LocalizationService.Get("CardBootTitle");
        CardBoot.ToolTip = LocalizationService.Get("CardBootTip");
        TxtBootBadge.FontFamily = labelFont;
        TxtLastBootTime.FontFamily = labelFont;

        TxtCardShutdownTitle.Text = LocalizationService.Get("CardShutdownTitle");
        CardShutdown.ToolTip = LocalizationService.Get("CardShutdownTip");
        TxtShutdownBadge.FontFamily = labelFont;
        TxtLastShutdownTime.FontFamily = labelFont;

        TxtCardSessionTitle.Text = LocalizationService.Get("CardSessionTitle");
        CardSession.ToolTip = LocalizationService.Get("CardSessionTip");
        TxtLiveBadge.Text = LocalizationService.Get("LiveBadge");
        TxtLiveBadge.FontFamily = labelFont;
        TxtIdleLabel.Text = LocalizationService.Get("IdleLabel");
        TxtIdleTime.FontFamily = labelFont;
        TxtUserLabel.Text = LocalizationService.Get("UserLabel");

        // Games Widget
        TxtGamesTitle.Text = LocalizationService.Get("GamesTitle");
        TxtGamesSubtitle.Text = LocalizationService.Get("GamesSubtitle");
        CardGames.ToolTip = LocalizationService.Get("GamesTip");
        TxtBtnTrackGame.Text = LocalizationService.Get("BtnTrackGame");
        TxtBtnTrackGame.FontFamily = labelFont;
        BtnQuickAddGame.ToolTip = LocalizationService.Get("BtnTrackGameTip");
        TxtTotalGamingWeek.FontFamily = labelFont;

        // Network Widget
        TxtNetworkTitle.Text = LocalizationService.Get("NetworkTitle");
        CardNetwork.ToolTip = LocalizationService.Get("NetworkTip");
        TxtDownloadLegend.Text = LocalizationService.Get("DownloadLabel");
        TxtDownloadLegend.FontFamily = labelFont;
        TxtUploadLegend.Text = LocalizationService.Get("UploadLabel");
        TxtUploadLegend.FontFamily = labelFont;

        // Network Usage Analytics & Top Apps Widget (24h / 7d / Month)
        TxtNetAnalyticsTitle.Text = LocalizationService.Get("NetAnalyticsTitle");
        TxtNetAnalyticsSubtitle.Text = LocalizationService.Get("NetAnalyticsSubtitle");
        CardNetworkAnalytics.ToolTip = LocalizationService.Get("NetAnalyticsTip");
        RbRange24h.Content = LocalizationService.Get("Range24h");
        RbRange7d.Content = LocalizationService.Get("Range7d");
        RbRange30d.Content = LocalizationService.Get("Range30d");
        foreach (var rb in new[] { RbRange24h, RbRange7d, RbRange30d })
        {
            rb.FontFamily = labelFont;
            rb.FontSize = isAr ? 11.5 : 10.5;
        }
        TxtKpiTotalLabel.Text = LocalizationService.Get("KpiTotalLabel");
        TxtKpiDownloadLabel.Text = LocalizationService.Get("KpiDownloadLabel");
        TxtKpiUploadLabel.Text = LocalizationService.Get("KpiUploadLabel");
        TxtKpiPeakLabel.Text = LocalizationService.Get("KpiPeakLabel");
        TxtKpiTotalVal.FontFamily = labelFont;
        TxtKpiDownloadVal.FontFamily = labelFont;
        TxtKpiUploadVal.FontFamily = labelFont;
        TxtKpiPeakVal.FontFamily = labelFont;
        TxtChartDlLegend.Text = LocalizationService.Get("DownloadLabel");
        TxtChartDlLegend.FontFamily = labelFont;
        TxtChartUlLegend.Text = LocalizationService.Get("UploadLabel");
        TxtChartUlLegend.FontFamily = labelFont;
        TxtChartScaleMax.FontFamily = labelFont;
        TxtChartNoData.Text = LocalizationService.Get("ChartNoData");
        TxtTopAppsTitle.Text = LocalizationService.Get("TopAppsTitle");
        TxtTopAppsSubtitle.Text = LocalizationService.Get("TopAppsSubtitle");
        TxtBtnOpenUsageLog.Text = LocalizationService.Get("BtnOpenUsageLog");
        BtnOpenUsageLog.ToolTip = LocalizationService.Get("BtnOpenUsageLogTip");
        UpdateAccuracyBadge(_latestSnapshot?.IsKernelNetworkExact ?? _orchestrator.IsKernelNetworkExact);

        // Browser Widget
        TxtBrowserCardTitle.Text = LocalizationService.Get("BrowserTitle");
        CardBrowser.ToolTip = LocalizationService.Get("BrowserTip");
        TxtBrowserStatus.FontFamily = labelFont;
        TxtBrowserLastActive.FontFamily = labelFont;
        TxtBrowserVersion.FontFamily = labelFont;
        TxtBrowserProcsLabel.Text = LocalizationService.Get("BrowserProcsLabel");
        TxtBrowserRamLabel.Text = LocalizationService.Get("BrowserRamLabel");
        TxtBrowserPidLabel.Text = LocalizationService.Get("BrowserPidLabel");
        TxtBrowserProcs.FontFamily = labelFont;
        TxtBrowserRam.FontFamily = labelFont;
        TxtBrowserPid.HorizontalAlignment = isAr ? System.Windows.HorizontalAlignment.Right : System.Windows.HorizontalAlignment.Left;

        // Activity Timeline Widget
        TxtActivityTitle.Text = LocalizationService.Get("ActivityTitle");
        TxtActivitySubtitle.Text = LocalizationService.Get("ActivitySubtitle");
        CardActivity.ToolTip = LocalizationService.Get("ActivityTip");
        TxtLiveStream.Text = LocalizationService.Get("LiveStream");
        TxtLiveStream.FontFamily = labelFont;
        TxtActivityCount.FontFamily = labelFont;

        FilterAll.Content = LocalizationService.Get("FilterAll");
        FilterWindow.Content = LocalizationService.Get("FilterWindow");
        FilterProc.Content = LocalizationService.Get("FilterProc");
        FilterPower.Content = LocalizationService.Get("FilterPower");
        FilterSystem.Content = LocalizationService.Get("FilterSystem");
        foreach (var rb in new[] { FilterAll, FilterWindow, FilterProc, FilterPower, FilterSystem })
        {
            rb.FontFamily = labelFont;
            rb.FontSize = isAr ? 11.5 : 10;
        }

        TxtLogSearchPlaceholder.Text = LocalizationService.Get("SearchPlaceholder");
        TxtLogSearch.FontFamily = isAr ? fontSans : fontMono;
        TxtLogSearchPlaceholder.FontFamily = isAr ? fontSans : fontMono;

        // Footer
        TxtFooterLeft.Text = LocalizationService.Get("FooterLeft");
        TxtFooterLeft.FontFamily = labelFont;

        // Settings Modal
        TxtSettingsTitle.Text = LocalizationService.Get("SettingsTitle");
        TxtSettingsSubtitle.Text = LocalizationService.Get("SettingsSubtitle");
        TxtSettingsLangLabel.Text = LocalizationService.Get("SettingsLangLabel");
        RbLangAr.Content = LocalizationService.Get("SettingsLangAr");
        RbLangEn.Content = LocalizationService.Get("SettingsLangEn");
        ChkStartWithWindows.Content = LocalizationService.Get("SettingsStartWin");
        ChkMinimizeToTray.Content = LocalizationService.Get("SettingsMinTray");
        TxtCustomGameHeader.Text = LocalizationService.Get("SettingsCustomGameHeader");
        TxtCustomGameExe.ToolTip = LocalizationService.Get("SettingsExeHint");
        TxtCustomGameTitle.ToolTip = LocalizationService.Get("SettingsTitleHint");
        BtnBrowseGameExe.Content = LocalizationService.Get("SettingsBrowse");
        BtnAddCustomGame.Content = LocalizationService.Get("SettingsAddGame");
        BtnExportJson.Content = LocalizationService.Get("SettingsExport");
        BtnOpenDataFolder.Content = LocalizationService.Get("SettingsDataFolder");
        BtnClearLog.Content = LocalizationService.Get("SettingsClearLog");
        TxtSettingsSecurityNote.Text = LocalizationService.Get("SettingsSecurityNote");

        // Quick Guide Modal
        TxtGuideTitle.Text = LocalizationService.Get("GuideTitle");
        TxtGuideSubtitle.Text = LocalizationService.Get("GuideSubtitle");
        TxtGuideIntro.Text = LocalizationService.Get("GuideIntro");
        TxtGuideSec1Title.Text = LocalizationService.Get("GuideSec1Title");
        TxtGuideSec1Body.Text = LocalizationService.Get("GuideSec1Body");
        TxtGuideSec2Title.Text = LocalizationService.Get("GuideSec2Title");
        TxtGuideSec2Body.Text = LocalizationService.Get("GuideSec2Body");
        TxtGuideSec3Title.Text = LocalizationService.Get("GuideSec3Title");
        TxtGuideSec3Body.Text = LocalizationService.Get("GuideSec3Body");
        TxtGuideSec4Title.Text = LocalizationService.Get("GuideSec4Title");
        TxtGuideSec4Body.Text = LocalizationService.Get("GuideSec4Body");
        TxtGuideSec5Title.Text = LocalizationService.Get("GuideSec5Title");
        TxtGuideSec5Body.Text = LocalizationService.Get("GuideSec5Body");
        BtnGuideClose.Content = LocalizationService.Get("GuideClose");

        // Sync Language Radios cleanly
        _suppressSettingsChange = true;
        RbLangAr.IsChecked = isAr;
        RbLangEn.IsChecked = !isAr;
        _suppressSettingsChange = false;

        // Update System Tray menu
        (System.Windows.Application.Current as App)?.UpdateTrayLanguage();

        // Re-render live data immediately in the new language
        _lastActivityRenderKey = "";
        if (_latestSnapshot != null)
        {
            RenderSnapshot(_latestSnapshot);
        }

        if (showToast)
        {
            ShowToast(LocalizationService.Get("ToastLangSwitched"));
        }
    }

    private void StartOnlinePingAnimation()
    {
        var scaleAnim = new DoubleAnimation(1.0, 2.1, TimeSpan.FromSeconds(1.6))
        {
            RepeatBehavior = RepeatBehavior.Forever
        };
        var opacityAnim = new DoubleAnimation(0.7, 0.0, TimeSpan.FromSeconds(1.6))
        {
            RepeatBehavior = RepeatBehavior.Forever
        };
        OnlinePingScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
        OnlinePingScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        OnlinePingDot.BeginAnimation(OpacityProperty, opacityAnim);
    }

    private void OnSnapshotUpdated(TelemetrySnapshot snapshot)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (IsVisible)
            {
                RenderSnapshot(snapshot);
            }
            else
            {
                _latestSnapshot = snapshot;
            }
        });
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (_latestSnapshot != null)
            RenderSnapshot(_latestSnapshot);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!AllowClose)
        {
            var settings = _orchestrator.GetSettings();
            if (settings.MinimizeToTrayOnClose)
            {
                e.Cancel = true;
                Hide();
                if (!_shownTrayHintOnce)
                {
                    _shownTrayHintOnce = true;
                    (System.Windows.Application.Current as App)?.ShowTrayNotification(
                        LocalizationService.Get("TrayMinimizedTitle"),
                        LocalizationService.Get("TrayMinimizedBody"));
                }
                return;
            }
            else
            {
                AllowClose = true;
                (System.Windows.Application.Current as App)?.ExitApplication();
                return;
            }
        }

        _orchestrator.SnapshotUpdated -= OnSnapshotUpdated;
        _clockTimer.Stop();
        base.OnClosing(e);
    }

    private void UpdateLiveClocks()
    {
        TimeSpan up = TimeSpan.FromMilliseconds(Environment.TickCount64);
        int totalHours = (int)up.TotalHours;
        TxtLiveSessionClock.Text = $"{totalHours:D2}h {up.Minutes:D2}m {up.Seconds:D2}s";
        TxtHeaderUptime.Text = $"{totalHours:D2}:{up.Minutes:D2}:{up.Seconds:D2}";

        TimeSpan idle = NativeMethods.GetIdleTime();
        TxtIdleTime.Text = LocalizationService.FormatIdleDuration(idle);
    }

    private void RenderSnapshot(TelemetrySnapshot snap)
    {
        _latestSnapshot = snap;

        // Header
        TxtHostName.Text = snap.HostName;
        TxtOsBadge.Text = snap.OsBadge;
        TxtCurrentUser.Text = snap.CurrentUser;
        TxtLastSync.Text = LocalizationService.Format("SyncedAt", snap.SyncedAt.ToString("HH:mm:ss", CultureInfo.InvariantCulture));

        // Boot & Shutdown (dynamically formatted from raw timestamps for instant language switching)
        TxtLastBootTime.Text = LocalizationService.FormatFriendlyDayTime(snap.Boot.BootTime);
        TxtLastBootRelative.Text = LocalizationService.FormatRelativeAgo(DateTime.Now - snap.Boot.BootTime);
        TxtLastBootDate.Text = snap.Boot.DateText;
        TxtBootBadge.Text = LocalizationService.TranslateBootBadge(snap.Boot.Badge);

        if (snap.Shutdown.ShutdownTime.HasValue)
        {
            DateTime sdLocal = snap.Shutdown.ShutdownTime.Value;
            TimeSpan offDur = snap.Boot.BootTime > sdLocal ? snap.Boot.BootTime - sdLocal : TimeSpan.Zero;
            TxtLastShutdownTime.Text = LocalizationService.FormatFriendlyDayTime(sdLocal);
            TxtLastShutdownDuration.Text = LocalizationService.Format("OffDurationPrefix", LocalizationService.FormatCompactSpan(offDur));
            TxtLastShutdownDate.Text = snap.Shutdown.DateText;
        }
        else
        {
            TxtLastShutdownTime.Text = LocalizationService.Get("NoPriorShutdown");
            TxtLastShutdownDuration.Text = LocalizationService.Get("OffDurationNA");
            TxtLastShutdownDate.Text = "--";
        }
        TxtShutdownBadge.Text = LocalizationService.TranslateShutdownBadge(snap.Shutdown.Badge);

        if (!snap.Shutdown.IsClean)
        {
            BorderShutdownBadge.Background = BrushFromHex("#24F43F5E");
            BorderShutdownBadge.BorderBrush = BrushFromHex("#55F43F5E");
            TxtShutdownBadge.Foreground = BrushFromHex("#FDA4AF");
        }
        else
        {
            BorderShutdownBadge.Background = BrushFromHex("#FF27272A");
            BorderShutdownBadge.BorderBrush = BrushFromHex("#FF3F3F46");
            TxtShutdownBadge.Foreground = BrushFromHex("#D4D4D8");
        }

        UpdateLiveClocks();

        // Games
        TxtTotalGamingWeek.Text = LocalizationService.FormatWeeklyGaming(snap.TotalGamingWeekLabel, snap.LastGames);
        RenderGames(snap.LastGames);

        // Network Sessions + 24h / 7d / Month Analytics & Top Apps
        TxtAdapterName.Text = LocalizationService.Format("AdapterPrefix", LocalizationService.TranslateAdapterName(snap.ActiveAdapterName));
        RenderNetworkSessions(snap.NetworkSessions);
        RenderNetworkAnalytics(snap);

        // Browser
        RenderBrowser(snap.LastBrowser);

        // Extended Activity Log
        RenderActivities(snap.Activities, snap.TotalStoredActivities);
    }

    private void RenderGames(List<GameRecord> games)
    {
        GamesListPanel.Children.Clear();
        bool isAr = LocalizationService.IsArabic;
        var fontSans = (System.Windows.Media.FontFamily)FindResource("FontSans");
        var fontMono = (System.Windows.Media.FontFamily)FindResource("FontMono");
        var badgeFont = isAr ? fontSans : fontMono;

        if (games.Count == 0)
        {
            var empty = new Border
            {
                Background = BrushFromHex("#9918181B"),
                BorderBrush = BrushFromHex("#CC27272A"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(16, 18, 16, 18),
                Child = new StackPanel
                {
                    Children =
                    {
                        new TextBlock
                        {
                            Text = LocalizationService.Get("GamesEmptyTitle"),
                            FontSize = 13.5,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = BrushFromHex("#E4E4E7")
                        },
                        new TextBlock
                        {
                            Text = LocalizationService.Get("GamesEmptyBody"),
                            FontSize = 12,
                            Foreground = BrushFromHex("#A1A1AA"),
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 4, 0, 0)
                        }
                    }
                }
            };
            GamesListPanel.Children.Add(empty);
            return;
        }

        for (int i = 0; i < games.Count; i++)
        {
            var g = games[i];
            var card = new Border
            {
                Background = BrushFromHex("#9918181B"),
                BorderBrush = g.IsCurrentlyRunning ? BrushFromHex("#6610B981") : BrushFromHex("#CC27272A"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, i < games.Count - 1 ? 8 : 0)
            };

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Ranked Gradient Badge
            var badgeGrid = new Grid { Width = 42, Height = 42, Margin = new Thickness(0, 0, 12, 0) };
            var iconBorder = new Border
            {
                Width = 38,
                Height = 38,
                CornerRadius = new CornerRadius(10),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = new LinearGradientBrush(
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(g.AccentStart),
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(g.AccentEnd),
                    45),
                Child = new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(g.Title) ? "G" : g.Title[..1].ToUpperInvariant(),
                    FlowDirection = System.Windows.FlowDirection.LeftToRight,
                    FontSize = 15,
                    FontWeight = FontWeights.Bold,
                    Foreground = System.Windows.Media.Brushes.White,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            var rankPill = new Border
            {
                Width = 17,
                Height = 17,
                CornerRadius = new CornerRadius(9),
                Background = BrushFromHex("#FF09090B"),
                BorderBrush = BrushFromHex("#FF3F3F46"),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock
                {
                    Text = (i + 1).ToString(CultureInfo.InvariantCulture),
                    FontFamily = fontMono,
                    FontSize = 9.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = BrushFromHex("#D4D4D8"),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            badgeGrid.Children.Add(iconBorder);
            badgeGrid.Children.Add(rankPill);
            Grid.SetColumn(badgeGrid, 0);

            // Title + Platform Tag + Last Played
            var centerStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var titleRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            titleRow.Children.Add(new TextBlock
            {
                Text = g.Title,
                FlowDirection = System.Windows.FlowDirection.LeftToRight,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#F4F4F5"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 240
            });

            var (tagBg, tagBorder, tagFg) = GetPlatformColors(g.Platform);
            titleRow.Children.Add(new Border
            {
                Background = BrushFromHex(tagBg),
                BorderBrush = BrushFromHex(tagBorder),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = LocalizationService.TranslatePlatform(g.Platform),
                    FontFamily = badgeFont,
                    FontSize = 10,
                    Foreground = BrushFromHex(tagFg)
                }
            });

            if (g.IsCurrentlyRunning)
            {
                titleRow.Children.Add(new Border
                {
                    Background = BrushFromHex("#2010B981"),
                    BorderBrush = BrushFromHex("#5510B981"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(6, 1, 6, 1),
                    Margin = new Thickness(6, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = LocalizationService.Get("GameRunning"),
                        FontFamily = badgeFont,
                        FontSize = 9.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = BrushFromHex("#34D399")
                    }
                });
            }

            centerStack.Children.Add(titleRow);
            centerStack.Children.Add(new TextBlock
            {
                Text = g.IsCurrentlyRunning
                    ? LocalizationService.Get("GamePlayingNow")
                    : LocalizationService.FormatFriendlyDayTime(g.LastPlayedUtc.ToLocalTime()),
                FontSize = 11.5,
                Foreground = BrushFromHex("#A1A1AA"),
                Margin = new Thickness(0, 3, 0, 0)
            });
            Grid.SetColumn(centerStack, 1);

            // Duration Badge
            long displaySecs = g.LastSessionSeconds > 0 ? g.LastSessionSeconds : g.TotalSecondsPlayed;
            var durBadge = new Border
            {
                Background = BrushFromHex("#CC09090B"),
                BorderBrush = BrushFromHex("#FF27272A"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 4, 10, 4),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0),
                Child = new TextBlock
                {
                    Text = LocalizationService.FormatDurationShort(displaySecs),
                    FontFamily = badgeFont,
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = BrushFromHex("#E4E4E7")
                }
            };
            Grid.SetColumn(durBadge, 2);

            row.Children.Add(badgeGrid);
            row.Children.Add(centerStack);
            row.Children.Add(durBadge);
            card.Child = row;

            GamesListPanel.Children.Add(card);
        }
    }

    private void RenderNetworkSessions(List<NetworkSessionRecord> sessions)
    {
        NetworkSessionsPanel.Children.Clear();
        bool isAr = LocalizationService.IsArabic;
        var fontSans = (System.Windows.Media.FontFamily)FindResource("FontSans");
        var fontMono = (System.Windows.Media.FontFamily)FindResource("FontMono");
        var labelFont = isAr ? fontSans : fontMono;

        double maxTotalGB = Math.Max(
            sessions.Select(s => (s.DownloadBytes + s.UploadBytes) / (1024.0 * 1024.0 * 1024.0)).DefaultIfEmpty(0).Max(),
            1.0);

        for (int i = 0; i < 3; i++)
        {
            if (i < sessions.Count)
            {
                var s = sessions[i];
                double dlGB = s.DownloadBytes / (1024.0 * 1024.0 * 1024.0);
                double ulGB = s.UploadBytes / (1024.0 * 1024.0 * 1024.0);

                double dlRatio = Math.Clamp(dlGB / maxTotalGB, 0, 1);
                double ulRatio = Math.Clamp(ulGB / maxTotalGB, 0, 1 - dlRatio);
                double remRatio = Math.Max(0.0001, 1.0 - dlRatio - ulRatio);

                string label = i switch
                {
                    0 => LocalizationService.Get("Session1"),
                    1 => LocalizationService.Get("Session2"),
                    _ => LocalizationService.Get("Session3")
                };

                DateTime startLocal = s.StartedUtc.ToLocalTime();
                DateTime endLocal = s.LastUpdatedUtc.ToLocalTime();
                string timeframe;
                if (s.IsCurrent)
                {
                    timeframe = $"{LocalizationService.FormatFriendlyDayTime(startLocal)} – {LocalizationService.Get("SessionNow")}";
                }
                else if (isAr)
                {
                    timeframe = $"{LocalizationService.FormatFriendlyDayTime(startLocal)} – {LocalizationService.FormatArabicClock(endLocal)}";
                }
                else
                {
                    timeframe = $"{startLocal.ToString("MMM dd, hh:mm tt", CultureInfo.InvariantCulture)} – {endLocal.ToString("hh:mm tt", CultureInfo.InvariantCulture)}";
                }

                var box = new Border
                {
                    Background = BrushFromHex("#9918181B"),
                    BorderBrush = s.IsCurrent ? BrushFromHex("#4D06B6D4") : BrushFromHex("#CC27272A"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(14, 12, 14, 12),
                    Margin = new Thickness(0, 0, 0, i < 2 ? 10 : 0)
                };

                var stack = new StackPanel();

                // Top Row
                var topGrid = new Grid();
                var leftInfo = new StackPanel();
                var labelRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
                labelRow.Children.Add(new TextBlock
                {
                    Text = label,
                    FontSize = 13.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = BrushFromHex("#F4F4F5")
                });
                if (s.IsCurrent)
                {
                    labelRow.Children.Add(new Border
                    {
                        Background = BrushFromHex("#1A06B6D4"),
                        BorderBrush = BrushFromHex("#3306B6D4"),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(6, 1, 6, 1),
                        Margin = new Thickness(8, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock
                        {
                            Text = LocalizationService.Get("SessionActive"),
                            FontFamily = labelFont,
                            FontSize = 10,
                            Foreground = BrushFromHex("#22D3EE")
                        }
                    });
                }
                leftInfo.Children.Add(labelRow);
                leftInfo.Children.Add(new TextBlock
                {
                    Text = timeframe,
                    FontFamily = labelFont,
                    FontSize = 11.5,
                    Foreground = BrushFromHex("#A1A1AA"),
                    Margin = new Thickness(0, 2, 0, 0)
                });
                topGrid.Children.Add(leftInfo);

                var rightStats = new StackPanel { HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
                rightStats.Children.Add(new TextBlock
                {
                    Text = LocalizationService.FormatBytesFriendly(s.DownloadBytes + s.UploadBytes),
                    FontFamily = labelFont,
                    FontSize = 13.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = System.Windows.Media.Brushes.White,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Right
                });
                rightStats.Children.Add(new TextBlock
                {
                    Text = LocalizationService.Format("PeakPrefix", s.PeakMbps.ToString("0.0", CultureInfo.InvariantCulture)),
                    FontFamily = labelFont,
                    FontSize = 11,
                    Foreground = BrushFromHex("#A1A1AA"),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Right
                });
                topGrid.Children.Add(rightStats);
                stack.Children.Add(topGrid);

                // Stacked Proportional Progress Bar
                var barTrack = new Border
                {
                    Height = 10,
                    Background = BrushFromHex("#FF09090B"),
                    BorderBrush = BrushFromHex("#E627272A"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(1.5),
                    Margin = new Thickness(0, 10, 0, 8)
                };

                var barGrid = new Grid();
                barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.005, dlRatio), GridUnitType.Star) });
                barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.005, ulRatio), GridUnitType.Star) });
                barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(remRatio, GridUnitType.Star) });

                var dlBar = new Border
                {
                    CornerRadius = new CornerRadius(3.5, 0, 0, 3.5),
                    Background = new LinearGradientBrush(
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#06B6D4"),
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#22D3EE"),
                        0)
                };
                var ulBar = new Border
                {
                    CornerRadius = new CornerRadius(0, 3.5, 3.5, 0),
                    Margin = new Thickness(1.5, 0, 0, 0),
                    Background = new LinearGradientBrush(
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#8B5CF6"),
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#C084FC"),
                        0)
                };
                Grid.SetColumn(dlBar, 0);
                Grid.SetColumn(ulBar, 1);
                barGrid.Children.Add(dlBar);
                barGrid.Children.Add(ulBar);
                barTrack.Child = barGrid;
                stack.Children.Add(barTrack);

                // Breakdown Row
                var breakdown = new Grid();
                breakdown.Children.Add(new TextBlock
                {
                    Text = $"↓ {LocalizationService.FormatBytesFriendly(s.DownloadBytes)}",
                    FontFamily = labelFont,
                    FontSize = 11.5,
                    Foreground = BrushFromHex("#67E8F9")
                });
                breakdown.Children.Add(new TextBlock
                {
                    Text = $"↑ {LocalizationService.FormatBytesFriendly(s.UploadBytes)}",
                    FontFamily = labelFont,
                    FontSize = 11.5,
                    Foreground = BrushFromHex("#C4B5FD"),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Right
                });
                stack.Children.Add(breakdown);

                box.Child = stack;
                NetworkSessionsPanel.Children.Add(box);
            }
            else
            {
                // Clean placeholder for future login sessions
                var placeholder = new Border
                {
                    Background = BrushFromHex("#5518181B"),
                    BorderBrush = BrushFromHex("#8027272A"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(14, 11, 14, 11),
                    Margin = new Thickness(0, 0, 0, i < 2 ? 10 : 0),
                    Child = new Grid
                    {
                        Children =
                        {
                            new TextBlock
                            {
                                Text = LocalizationService.Format("SessionPending", i + 1),
                                FontSize = 12.5,
                                Foreground = BrushFromHex("#71717A")
                            },
                            new TextBlock
                            {
                                Text = LocalizationService.Get("RecordedLocally"),
                                FontFamily = labelFont,
                                FontSize = 11,
                                Foreground = BrushFromHex("#52525B"),
                                HorizontalAlignment = System.Windows.HorizontalAlignment.Right
                            }
                        }
                    }
                };
                NetworkSessionsPanel.Children.Add(placeholder);
            }
        }
    }

    private void RenderNetworkAnalytics(TelemetrySnapshot snap)
    {
        var summary = _activeNetRange switch
        {
            "7D" => snap.Network7d,
            "30D" => snap.Network30d,
            _ => snap.Network24h
        };
        summary ??= new NetworkRangeSummary { RangeKey = _activeNetRange };

        bool isAr = LocalizationService.IsArabic;
        var fontSans = (System.Windows.Media.FontFamily)FindResource("FontSans");
        var fontMono = (System.Windows.Media.FontFamily)FindResource("FontMono");
        var labelFont = isAr ? fontSans : fontMono;

        long totalBytes = summary.TotalDownloadBytes + summary.TotalUploadBytes;
        TxtKpiTotalVal.Text = LocalizationService.FormatBytesFriendly(totalBytes);
        TxtKpiDownloadVal.Text = LocalizationService.FormatBytesFriendly(summary.TotalDownloadBytes);
        TxtKpiUploadVal.Text = LocalizationService.FormatBytesFriendly(summary.TotalUploadBytes);
        TxtKpiPeakVal.Text = LocalizationService.Format("MbpsUnit", summary.PeakMbps.ToString("0.0", CultureInfo.InvariantCulture));

        TxtChartHeading.Text = _activeNetRange switch
        {
            "7D" => LocalizationService.Get("ChartHeading7d"),
            "30D" => LocalizationService.Get("ChartHeading30d"),
            _ => LocalizationService.Get("ChartHeading24h")
        };

        UpdateAccuracyBadge(snap.IsKernelNetworkExact);
        RenderNetworkUsageChart(summary, labelFont, isAr);
        RenderTopInternetApps(summary, totalBytes, labelFont, isAr);
    }

    private void UpdateAccuracyBadge(bool isKernelExact)
    {
        if (isKernelExact)
        {
            TxtAccuracyMode.Text = LocalizationService.Get("AccuracyKernelBadge");
            TxtAccuracyMode.Foreground = BrushFromHex("#34D399");
            DotAccuracyMode.Fill = BrushFromHex("#10B981");
            BtnAccuracyMode.BorderBrush = BrushFromHex("#4010B981");
            BtnAccuracyMode.Background = BrushFromHex("#1810B981");
            BtnAccuracyMode.ToolTip = LocalizationService.Get("AccuracyKernelTip");
            BtnAccuracyMode.Cursor = System.Windows.Input.Cursors.Arrow;
        }
        else
        {
            TxtAccuracyMode.Text = LocalizationService.Get("AccuracyEstimateBadge");
            TxtAccuracyMode.Foreground = BrushFromHex("#FCD34D");
            DotAccuracyMode.Fill = BrushFromHex("#F59E0B");
            BtnAccuracyMode.BorderBrush = BrushFromHex("#44F59E0B");
            BtnAccuracyMode.Background = BrushFromHex("#1AF59E0B");
            BtnAccuracyMode.ToolTip = LocalizationService.Get("AccuracyEstimateTip");
            BtnAccuracyMode.Cursor = System.Windows.Input.Cursors.Hand;
        }
    }

    private void RenderNetworkUsageChart(NetworkRangeSummary summary, System.Windows.Media.FontFamily labelFont, bool isAr)
    {
        NetworkChartBarsGrid.Children.Clear();
        var points = summary.Points ?? new List<NetworkChartPoint>();
        if (points.Count == 0)
        {
            TxtChartScaleMax.Text = LocalizationService.FormatBytesFriendly(0);
            TxtChartNoData.Visibility = Visibility.Visible;
            return;
        }

        long maxPointBytes = points.Max(p => p.DownloadBytes + p.UploadBytes);
        bool hasAnyTraffic = maxPointBytes > 0;
        TxtChartNoData.Visibility = hasAnyTraffic ? Visibility.Collapsed : Visibility.Visible;

        long scaleMax = Math.Max(maxPointBytes, 1024L * 1024L); // minimum 1 MB scale when idle
        TxtChartScaleMax.Text = isAr
            ? $"الحد الأعلى: {LocalizationService.FormatBytesFriendly(maxPointBytes)}"
            : $"Max: {LocalizationService.FormatBytesFriendly(maxPointBytes)}";

        double barMaxHeight = 200.0;
        int count = points.Count;
        double barCorner = count <= 7 ? 5.0 : (count <= 24 ? 3.5 : 2.5);
        Thickness slotMargin = count <= 7
            ? new Thickness(8, 0, 8, 0)
            : (count <= 24 ? new Thickness(2.5, 0, 2.5, 0) : new Thickness(1.5, 0, 1.5, 0));

        var dlBrush = new LinearGradientBrush(
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#06B6D4"),
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#22D3EE"),
            90);
        dlBrush.Freeze();

        var ulBrush = new LinearGradientBrush(
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#8B5CF6"),
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#C084FC"),
            90);
        ulBrush.Freeze();

        for (int i = 0; i < count; i++)
        {
            var pt = points[i];
            long ptTotal = pt.DownloadBytes + pt.UploadBytes;

            double totalRatio = ptTotal > 0 ? Math.Clamp((double)ptTotal / scaleMax, 0.0, 1.0) : 0.0;
            double totalHeight = ptTotal > 0 ? Math.Max(4.0, totalRatio * barMaxHeight) : 2.0;

            double dlHeight = ptTotal > 0 ? totalHeight * ((double)pt.DownloadBytes / ptTotal) : 0;
            double ulHeight = ptTotal > 0 ? totalHeight - dlHeight : 0;

            if (pt.DownloadBytes > 0 && dlHeight < 2.0) dlHeight = 2.0;
            if (pt.UploadBytes > 0 && ulHeight < 2.0) ulHeight = 2.0;
            if (dlHeight + ulHeight > barMaxHeight)
            {
                double k = barMaxHeight / (dlHeight + ulHeight);
                dlHeight *= k;
                ulHeight *= k;
            }

            var colGrid = new Grid
            {
                Margin = slotMargin,
                Background = System.Windows.Media.Brushes.Transparent
            };
            colGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            colGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });

            // Rich bilingual tooltip on hover
            string tipTitle = LocalizationService.FormatChartTooltipTitle(pt.BucketStartLocal, pt.IsHourly);
            string tipBody = LocalizationService.Format(
                "ChartTooltipBody",
                LocalizationService.FormatBytesFriendly(ptTotal),
                LocalizationService.FormatBytesFriendly(pt.DownloadBytes),
                LocalizationService.FormatBytesFriendly(pt.UploadBytes));
            colGrid.ToolTip = new System.Windows.Controls.ToolTip
            {
                FlowDirection = isAr ? System.Windows.FlowDirection.RightToLeft : System.Windows.FlowDirection.LeftToRight,
                Background = BrushFromHex("#FF141418"),
                BorderBrush = BrushFromHex("#FF3F3F46"),
                Foreground = BrushFromHex("#F4F4F5"),
                Padding = new Thickness(10, 7, 10, 7),
                Content = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = tipTitle, FontWeight = FontWeights.SemiBold, FontSize = 11.5, Foreground = BrushFromHex("#67E8F9") },
                        new TextBlock { Text = tipBody, FontSize = 11.5, Foreground = BrushFromHex("#E4E4E7"), Margin = new Thickness(0, 3, 0, 0) }
                    }
                }
            };

            // Stacked Bar Stack (anchored to bottom of row 0)
            var barStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
                Margin = new Thickness(count <= 7 ? 10 : 1, 0, count <= 7 ? 10 : 1, 2)
            };

            if (ptTotal > 0)
            {
                if (ulHeight > 0.1)
                {
                    barStack.Children.Add(new Border
                    {
                        Height = ulHeight,
                        Background = ulBrush,
                        CornerRadius = dlHeight > 0.1
                            ? new CornerRadius(barCorner, barCorner, 0, 0)
                            : new CornerRadius(barCorner),
                        Margin = dlHeight > 0.1 ? new Thickness(0, 0, 0, 1) : new Thickness(0)
                    });
                }

                if (dlHeight > 0.1)
                {
                    barStack.Children.Add(new Border
                    {
                        Height = dlHeight,
                        Background = dlBrush,
                        CornerRadius = ulHeight > 0.1
                            ? new CornerRadius(0, 0, 2, 2)
                            : new CornerRadius(barCorner, barCorner, 2, 2)
                    });
                }
            }
            else
            {
                barStack.Children.Add(new Border
                {
                    Height = 2,
                    Background = BrushFromHex("#333F3F46"),
                    CornerRadius = new CornerRadius(1)
                });
            }

            Grid.SetRow(barStack, 0);
            colGrid.Children.Add(barStack);

            // Clean non-overlapping axis label
            bool showLabel = count <= 7
                || (count <= 24 && (i % 3 == 0 || i == count - 1))
                || (count > 24 && (i % 5 == 0 || i == count - 1));

            if (showLabel)
            {
                var axisText = new TextBlock
                {
                    Text = LocalizationService.FormatChartAxisLabel(pt.BucketStartLocal, summary.RangeKey),
                    FontFamily = labelFont,
                    FontSize = count <= 7 ? 10.5 : 9.5,
                    Foreground = (i == count - 1) ? BrushFromHex("#67E8F9") : BrushFromHex("#71717A"),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(-12, 0, -12, 0),
                    FlowDirection = isAr ? System.Windows.FlowDirection.RightToLeft : System.Windows.FlowDirection.LeftToRight
                };
                Grid.SetRow(axisText, 1);
                colGrid.Children.Add(axisText);
            }

            NetworkChartBarsGrid.Children.Add(colGrid);
        }
    }

    private void RenderTopInternetApps(
        NetworkRangeSummary summary,
        long rangeTotalBytes,
        System.Windows.Media.FontFamily labelFont,
        bool isAr)
    {
        TopAppsListPanel.Children.Clear();
        var apps = summary.TopApps ?? new List<NetworkAppUsageEntry>();

        if (apps.Count == 0)
        {
            TopAppsListPanel.Children.Add(new Border
            {
                Background = BrushFromHex("#8818181B"),
                BorderBrush = BrushFromHex("#CC27272A"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(14, 16, 14, 16),
                Child = new StackPanel
                {
                    Children =
                    {
                        new TextBlock
                        {
                            Text = LocalizationService.Get("TopAppsEmptyTitle"),
                            FontSize = 12.5,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = BrushFromHex("#E4E4E7")
                        },
                        new TextBlock
                        {
                            Text = LocalizationService.Get("TopAppsEmptyBody"),
                            FontSize = 11.5,
                            Foreground = BrushFromHex("#A1A1AA"),
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 4, 0, 0)
                        }
                    }
                }
            });
            return;
        }

        long maxAppBytes = Math.Max(apps.Max(a => a.DownloadBytes + a.UploadBytes), 1);
        long denomTotal = Math.Max(rangeTotalBytes, apps.Sum(a => a.DownloadBytes + a.UploadBytes));
        if (denomTotal <= 0) denomTotal = 1;

        for (int i = 0; i < apps.Count; i++)
        {
            var app = apps[i];
            long appTotal = app.DownloadBytes + app.UploadBytes;
            int sharePct = (int)Math.Round(Math.Clamp((double)appTotal / denomTotal * 100.0, 0, 100));

            double dlRatio = Math.Clamp((double)app.DownloadBytes / maxAppBytes, 0, 1);
            double ulRatio = Math.Clamp((double)app.UploadBytes / maxAppBytes, 0, 1 - dlRatio);
            double remRatio = Math.Max(0.0001, 1.0 - dlRatio - ulRatio);

            string displayName = LocalizationService.TranslateAppDisplayName(app.AppKey, app.DisplayName);
            string categoryLabel = LocalizationService.TranslateAppCategory(app.Category);
            var (catBg, catBorder, catFg) = GetAppCategoryColors(app.Category);

            var card = new Border
            {
                Background = BrushFromHex("#8818181B"),
                BorderBrush = BrushFromHex("#CC27272A"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(11, 9, 11, 9),
                Margin = new Thickness(0, 0, 0, i < apps.Count - 1 ? 7 : 0)
            };

            var rootStack = new StackPanel();
            var topRow = new Grid();
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            string monogram = app.Category.Equals("STREAMING", StringComparison.OrdinalIgnoreCase)
                ? "▶"
                : (string.IsNullOrWhiteSpace(app.DisplayName) ? "A" : app.DisplayName[..1].ToUpperInvariant());

            var iconBox = new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Background = new LinearGradientBrush(
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(app.AccentStart),
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(app.AccentEnd),
                    45),
                Child = new TextBlock
                {
                    Text = monogram,
                    FlowDirection = System.Windows.FlowDirection.LeftToRight,
                    FontSize = 13,
                    FontWeight = FontWeights.Bold,
                    Foreground = System.Windows.Media.Brushes.White,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetColumn(iconBox, 0);

            var midStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var nameLine = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            nameLine.Children.Add(new TextBlock
            {
                Text = displayName,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#F4F4F5"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 175
            });
            nameLine.Children.Add(new Border
            {
                Background = BrushFromHex(catBg),
                BorderBrush = BrushFromHex(catBorder),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 0.5, 5, 0.5),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = categoryLabel,
                    FontFamily = labelFont,
                    FontSize = 9.5,
                    Foreground = BrushFromHex(catFg)
                }
            });
            midStack.Children.Add(nameLine);

            midStack.Children.Add(new TextBlock
            {
                Text = $"↓ {LocalizationService.FormatBytesFriendly(app.DownloadBytes)}  •  ↑ {LocalizationService.FormatBytesFriendly(app.UploadBytes)}",
                FontFamily = labelFont,
                FontSize = 10.5,
                Foreground = BrushFromHex("#A1A1AA"),
                Margin = new Thickness(0, 2, 0, 0)
            });
            Grid.SetColumn(midStack, 1);

            var rightStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                Margin = new Thickness(8, 0, 0, 0)
            };
            rightStack.Children.Add(new TextBlock
            {
                Text = LocalizationService.FormatBytesFriendly(appTotal),
                FontFamily = labelFont,
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                Foreground = System.Windows.Media.Brushes.White,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right
            });
            rightStack.Children.Add(new TextBlock
            {
                Text = LocalizationService.Format("ShareOfTotal", sharePct),
                FontFamily = labelFont,
                FontSize = 10,
                Foreground = BrushFromHex("#71717A"),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right
            });
            Grid.SetColumn(rightStack, 2);

            topRow.Children.Add(iconBox);
            topRow.Children.Add(midStack);
            topRow.Children.Add(rightStack);
            rootStack.Children.Add(topRow);

            // Slim stacked usage bar
            var barTrack = new Border
            {
                Height = 5,
                Background = BrushFromHex("#FF09090B"),
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(0, 7, 0, 0)
            };
            var barGrid = new Grid();
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.005, dlRatio), GridUnitType.Star) });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.005, ulRatio), GridUnitType.Star) });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(remRatio, GridUnitType.Star) });

            var dlSeg = new Border { Background = BrushFromHex("#22D3EE"), CornerRadius = new CornerRadius(3, 0, 0, 3) };
            var ulSeg = new Border { Background = BrushFromHex("#A78BFA"), CornerRadius = new CornerRadius(0, 3, 3, 0), Margin = new Thickness(1, 0, 0, 0) };
            Grid.SetColumn(dlSeg, 0);
            Grid.SetColumn(ulSeg, 1);
            barGrid.Children.Add(dlSeg);
            barGrid.Children.Add(ulSeg);
            barTrack.Child = barGrid;
            rootStack.Children.Add(barTrack);

            card.Child = rootStack;
            TopAppsListPanel.Children.Add(card);
        }
    }

    private void RenderBrowser(BrowserInfo b)
    {
        TxtBrowserName.Text = LocalizationService.TranslateBrowserName(b.Name);
        TxtBrowserVersion.Text = LocalizationService.TranslateBrowserVersion(b.Version);
        TxtBrowserLastActive.Text = LocalizationService.TranslateBrowserLastActive(b);
        TxtBrowserTitle.Text = LocalizationService.TranslateBrowserWindowTitle(b.ActiveWindowTitle);
        TxtBrowserProcs.Text = LocalizationService.Format("BrowserProcsVal", b.ProcessCount);
        TxtBrowserRam.Text = LocalizationService.FormatBytesFriendly(b.WorkingSetBytes);
        TxtBrowserPid.Text = b.MainPid > 0 ? $"PID {b.MainPid}" : "PID --";

        TxtBrowserMonogram.Text = b.BrowserKey switch
        {
            "brave" => "B",
            "chrome" => "C",
            "edge" => "E",
            "firefox" => "F",
            "arc" => "A",
            "opera" => "O",
            "vivaldi" => "V",
            "zen" => "Z",
            _ => "W"
        };

        BrowserIconBox.Background = new LinearGradientBrush(
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(b.AccentStart),
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(b.AccentEnd),
            45);

        if (b.IsForeground)
        {
            TxtBrowserStatus.Text = LocalizationService.Get("BrowserStatusFg");
            TxtBrowserStatus.Foreground = BrushFromHex("#34D399");
            BorderBrowserStatus.Background = BrushFromHex("#1A10B981");
            BorderBrowserStatus.BorderBrush = BrushFromHex("#4010B981");
        }
        else if (b.IsRunning)
        {
            TxtBrowserStatus.Text = LocalizationService.Get("BrowserStatusBg");
            TxtBrowserStatus.Foreground = BrushFromHex("#FBBF24");
            BorderBrowserStatus.Background = BrushFromHex("#1AF59E0B");
            BorderBrowserStatus.BorderBrush = BrushFromHex("#33F59E0B");
        }
        else
        {
            TxtBrowserStatus.Text = LocalizationService.Get("BrowserStatusOff");
            TxtBrowserStatus.Foreground = BrushFromHex("#A1A1AA");
            BorderBrowserStatus.Background = BrushFromHex("#FF27272A");
            BorderBrowserStatus.BorderBrush = BrushFromHex("#FF3F3F46");
        }
    }

    private void RenderActivities(List<ActivityEventRecord> allActivities, int totalStored, bool force = false)
    {
        string headId = allActivities.Count > 0 ? allActivities[0].Id : "empty";
        string renderKey = $"{LocalizationService.CurrentLanguage}|{headId}|{totalStored}|{_activeCategoryFilter}|{_searchQuery}";
        if (!force && renderKey == _lastActivityRenderKey)
            return;
        _lastActivityRenderKey = renderKey;

        bool isAr = LocalizationService.IsArabic;
        var fontSans = (System.Windows.Media.FontFamily)FindResource("FontSans");
        var fontMono = (System.Windows.Media.FontFamily)FindResource("FontMono");
        var badgeFont = isAr ? fontSans : fontMono;

        IEnumerable<ActivityEventRecord> filtered = allActivities;

        if (_activeCategoryFilter != "ALL")
        {
            filtered = filtered.Where(a => a.Category.Equals(_activeCategoryFilter, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(_searchQuery))
        {
            string q = _searchQuery.Trim();
            filtered = filtered.Where(a =>
            {
                if (a.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    a.Detail.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    a.Badge.Contains(q, StringComparison.OrdinalIgnoreCase))
                    return true;

                if (isAr)
                {
                    var (trTitle, trDetail, trBadge) = LocalizationService.TranslateActivity(a);
                    return trTitle.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                           trDetail.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                           trBadge.Contains(q, StringComparison.OrdinalIgnoreCase);
                }
                return false;
            });
        }

        // Render up to 200 filtered items smoothly in UI (all 500 remain searchable & stored!)
        var visibleList = filtered.Take(200).ToList();
        TxtActivityCount.Text = visibleList.Count == totalStored
            ? LocalizationService.Format("LogsTotal", totalStored)
            : LocalizationService.Format("LogsFiltered", visibleList.Count, totalStored);

        ActivityTimelinePanel.Children.Clear();

        if (visibleList.Count == 0)
        {
            ActivityTimelinePanel.Children.Add(new TextBlock
            {
                Text = LocalizationService.Get("NoMatchingLogs"),
                FontSize = 12,
                Foreground = BrushFromHex("#71717A"),
                Margin = new Thickness(0, 8, 0, 8)
            });
            return;
        }

        DateTime today = DateTime.Today;

        for (int i = 0; i < visibleList.Count; i++)
        {
            var item = visibleList[i];
            var (displayTitle, displayDetail, displayBadge) = LocalizationService.TranslateActivity(item);
            DateTime localDt = item.TimestampUtc.ToLocalTime();
            string timeText = localDt.Date == today
                ? localDt.ToString("HH:mm:ss", CultureInfo.InvariantCulture)
                : localDt.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);

            var entryGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };

            // Timeline Dot positioned cleanly on the vertical rail
            var dot = new Ellipse
            {
                Width = i == 0 ? 10 : 8,
                Height = i == 0 ? 10 : 8,
                Fill = i == 0 ? BrushFromHex("#22D3EE") : BrushFromHex("#3F3F46"),
                Stroke = i == 0 ? BrushFromHex("#4D06B6D4") : BrushFromHex("#FF09090B"),
                StrokeThickness = i == 0 ? 3 : 1.5,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(i == 0 ? -19.5 : -18.5, 4, 0, 0)
            };
            entryGrid.Children.Add(dot);

            var contentGrid = new Grid();
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var leftCol = new StackPanel();
            var topLine = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            topLine.Children.Add(new TextBlock
            {
                Text = displayTitle,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#F4F4F5"),
                Margin = new Thickness(0, 0, 7, 0)
            });

            var (bBg, bBorder, bFg) = GetActivityBadgeColors(item.Badge, item.Category);
            topLine.Children.Add(new Border
            {
                Background = BrushFromHex(bBg),
                BorderBrush = BrushFromHex(bBorder),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 0.5, 5, 0.5),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = displayBadge,
                    FontFamily = badgeFont,
                    FontSize = isAr ? 9.5 : 9,
                    Foreground = BrushFromHex(bFg)
                }
            });

            leftCol.Children.Add(topLine);
            leftCol.Children.Add(new TextBlock
            {
                Text = displayDetail,
                FontSize = 11.5,
                Foreground = BrushFromHex("#A1A1AA"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 8, 0),
                ToolTip = displayDetail
            });
            Grid.SetColumn(leftCol, 0);

            var timeBlock = new TextBlock
            {
                Text = timeText,
                FlowDirection = System.Windows.FlowDirection.LeftToRight,
                FontFamily = fontMono,
                FontSize = 10.5,
                Foreground = BrushFromHex("#71717A"),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(4, 1, 0, 0)
            };
            Grid.SetColumn(timeBlock, 1);

            contentGrid.Children.Add(leftCol);
            contentGrid.Children.Add(timeBlock);
            entryGrid.Children.Add(contentGrid);

            ActivityTimelinePanel.Children.Add(entryGrid);
        }
    }

    // --- Interactive Controls ---

    public void TriggerRefreshFromExternal()
    {
        PerformRefresh();
    }

    private void BtnRefresh_Click(object sender, RoutedEventArgs e)
    {
        PerformRefresh();
    }

    private void BtnLangToggle_Click(object sender, RoutedEventArgs e)
    {
        string nextLang = LocalizationService.IsArabic ? "en" : "ar";
        ApplyLanguage(nextLang, save: true, showToast: true);
    }

    private void BtnGuide_Click(object sender, RoutedEventArgs e)
    {
        SettingsOverlay.Visibility = Visibility.Collapsed;
        GuideOverlay.Visibility = Visibility.Visible;
    }

    private void BtnCloseGuide_Click(object sender, RoutedEventArgs e)
    {
        GuideOverlay.Visibility = Visibility.Collapsed;
    }

    private void PerformRefresh()
    {
        // Spin refresh icon 360 deg
        var spin = new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(480))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        RefreshRotate.BeginAnimation(RotateTransform.AngleProperty, spin);

        // Flash cyan border across all bento cards
        FlashCard(CardHeader);
        FlashCard(CardBoot);
        FlashCard(CardShutdown);
        FlashCard(CardSession);
        FlashCard(CardGames);
        FlashCard(CardNetwork);
        FlashCard(CardNetworkAnalytics);
        FlashCard(CardBrowser);
        FlashCard(CardActivity);

        var snap = _orchestrator.ForceRefresh(rescanEventLog: true);
        RenderSnapshot(snap);
        ShowToast(LocalizationService.Format("ToastRefreshed", snap.TotalStoredActivities));
    }

    private static void FlashCard(Border card)
    {
        var brush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#E606B6D4"));
        card.BorderBrush = brush;
        var anim = new ColorAnimation(
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#E606B6D4"),
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#D927272A"),
            TimeSpan.FromMilliseconds(750));
        brush.BeginAnimation(SolidColorBrush.ColorProperty, anim);
    }

    private void LogFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.RadioButton rb && rb.Tag is string tag)
        {
            _activeCategoryFilter = tag;
            if (_latestSnapshot != null)
                RenderActivities(_latestSnapshot.Activities, _latestSnapshot.TotalStoredActivities);
        }
    }

    private void NetRangeFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.RadioButton rb && rb.Tag is string tag)
        {
            _activeNetRange = tag;
            if (_latestSnapshot != null)
                RenderNetworkAnalytics(_latestSnapshot);
        }
    }

    private void BtnOpenUsageLog_Click(object sender, RoutedEventArgs e)
    {
        _orchestrator.FlushAuditLogsNow();
        string logsDir = System.IO.Path.GetFullPath(_orchestrator.UsageLogsDirectory);
        Directory.CreateDirectory(logsDir);
        Process.Start(new ProcessStartInfo("explorer.exe")
        {
            Arguments = $"\"{logsDir}\"",
            UseShellExecute = false
        });
        ShowToast(LocalizationService.Get("ToastAuditLogOpened"));
    }

    private void BtnAccuracyMode_Click(object sender, RoutedEventArgs e)
    {
        if (_orchestrator.IsKernelNetworkExact)
            return;

        bool started = (System.Windows.Application.Current as App)?.TryRestartAsAdministrator() == true;
        if (!started)
        {
            ShowToast(LocalizationService.Get("ToastAdminCancelled"));
        }
    }

    private void TxtLogSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        _searchQuery = TxtLogSearch.Text ?? "";
        TxtLogSearchPlaceholder.Visibility = string.IsNullOrEmpty(_searchQuery) ? Visibility.Visible : Visibility.Collapsed;
        if (_latestSnapshot != null)
            RenderActivities(_latestSnapshot.Activities, _latestSnapshot.TotalStoredActivities);
    }

    public void SyncSettingsUi()
    {
        var s = _orchestrator.GetSettings();
        _suppressSettingsChange = true;
        ChkStartWithWindows.IsChecked = s.StartWithWindows;
        ChkMinimizeToTray.IsChecked = s.MinimizeToTrayOnClose;
        RbLangAr.IsChecked = LocalizationService.IsArabic;
        RbLangEn.IsChecked = !LocalizationService.IsArabic;
        _suppressSettingsChange = false;
        (System.Windows.Application.Current as App)?.SyncTrayStartupCheckbox(s.StartWithWindows);
    }

    private void BtnSettings_Click(object sender, RoutedEventArgs e)
    {
        GuideOverlay.Visibility = Visibility.Collapsed;
        SyncSettingsUi();
        SettingsOverlay.Visibility = Visibility.Visible;
    }

    private void BtnQuickAddGame_Click(object sender, RoutedEventArgs e)
    {
        GuideOverlay.Visibility = Visibility.Collapsed;
        SyncSettingsUi();
        SettingsOverlay.Visibility = Visibility.Visible;
        TxtCustomGameExe.Focus();
    }

    private void BtnCloseSettings_Click(object sender, RoutedEventArgs e)
    {
        SettingsOverlay.Visibility = Visibility.Collapsed;
    }

    private void SettingsLang_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressSettingsChange) return;
        string target = RbLangAr.IsChecked == true ? "ar" : "en";
        if (target != LocalizationService.CurrentLanguage)
        {
            ApplyLanguage(target, save: true, showToast: true);
        }
    }

    private void SettingsToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressSettingsChange) return;
        bool startWin = ChkStartWithWindows.IsChecked == true;
        bool minTray = ChkMinimizeToTray.IsChecked == true;
        _orchestrator.UpdateSettings(startWin, minTray);
        (System.Windows.Application.Current as App)?.SyncTrayStartupCheckbox(startWin);
        ShowToast(LocalizationService.Get("ToastSettingsSaved"));
    }

    private void BtnBrowseGameExe_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = LocalizationService.Get("BrowseGameTitle"),
            Filter = LocalizationService.Get("BrowseGameFilter")
        };
        if (dlg.ShowDialog(this) == true)
        {
            TxtCustomGameExe.Text = dlg.FileName;
            if (string.IsNullOrWhiteSpace(TxtCustomGameTitle.Text))
            {
                TxtCustomGameTitle.Text = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName);
            }
        }
    }

    private void BtnAddCustomGame_Click(object sender, RoutedEventArgs e)
    {
        string exe = TxtCustomGameExe.Text.Trim();
        string title = TxtCustomGameTitle.Text.Trim();
        string platform = string.IsNullOrWhiteSpace(TxtCustomGamePlatform.Text) ? "Local" : TxtCustomGamePlatform.Text.Trim();

        if (string.IsNullOrWhiteSpace(exe))
        {
            ShowToast(LocalizationService.Get("ToastSelectGameFirst"));
            return;
        }

        if (string.IsNullOrWhiteSpace(title))
            title = System.IO.Path.GetFileNameWithoutExtension(exe);

        _orchestrator.AddCustomGame(exe, title, platform);
        TxtCustomGameExe.Text = "";
        TxtCustomGameTitle.Text = "";
        SettingsOverlay.Visibility = Visibility.Collapsed;
        ShowToast(LocalizationService.Format("ToastGameAdded", title));
    }

    private void BtnExportJson_Click(object sender, RoutedEventArgs e)
    {
        string path = _orchestrator.ExportCurrentTelemetry();
        SettingsOverlay.Visibility = Visibility.Collapsed;
        ShowToast(LocalizationService.Format("ToastExported", System.IO.Path.GetFileName(path)));
    }

    private void BtnOpenDataFolder_Click(object sender, RoutedEventArgs e)
    {
        string fullDir = System.IO.Path.GetFullPath(_orchestrator.DataDirectory);
        Directory.CreateDirectory(fullDir);
        Process.Start(new ProcessStartInfo("explorer.exe")
        {
            Arguments = $"\"{fullDir}\"",
            UseShellExecute = false
        });
    }

    private void BtnClearLog_Click(object sender, RoutedEventArgs e)
    {
        _orchestrator.ClearActivityLog();
        SettingsOverlay.Visibility = Visibility.Collapsed;
        ShowToast(LocalizationService.Get("ToastLogCleared"));
    }

    private void ShowToast(string message)
    {
        TxtToastMessage.Text = message;
        FadeToast(true);
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void FadeToast(bool show)
    {
        var anim = new DoubleAnimation(show ? 1.0 : 0.0, TimeSpan.FromMilliseconds(220));
        ToastBanner.BeginAnimation(OpacityProperty, anim);
    }

    public void RenderShowcaseSnapshot(TelemetrySnapshot snap, bool showSettingsModal, bool showGuideModal = false, string? searchFilter = null)
    {
        _lastActivityRenderKey = "";
        _activeCategoryFilter = "ALL";
        _searchQuery = searchFilter ?? "";
        TxtLogSearch.Text = _searchQuery;
        TxtLogSearchPlaceholder.Visibility = string.IsNullOrEmpty(_searchQuery) ? Visibility.Visible : Visibility.Collapsed;
        SettingsOverlay.Visibility = showSettingsModal ? Visibility.Visible : Visibility.Collapsed;
        GuideOverlay.Visibility = showGuideModal ? Visibility.Visible : Visibility.Collapsed;

        RenderSnapshot(snap);
        TxtLiveSessionClock.Text = "08h 06m 14s";
        TxtHeaderUptime.Text = "08:06:14";
        TxtIdleTime.Text = LocalizationService.FormatIdleDuration(TimeSpan.FromMinutes(2));
        TxtLastSync.Text = LocalizationService.Get("SyncedJustNow");
    }

    // --- Color Helpers ---

    private static SolidColorBrush BrushFromHex(string hex)
    {
        if (BrushCache.TryGetValue(hex, out var cached))
            return cached;

        var brush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        BrushCache[hex] = brush;
        return brush;
    }

    private static (string Bg, string Border, string Fg) GetPlatformColors(string platform)
    {
        return platform.ToLowerInvariant() switch
        {
            "steam" => ("#1A38BDF8", "#3338BDF8", "#38BDF8"),
            "riot client" => ("#1AF43F5E", "#33F43F5E", "#FB7185"),
            "xbox app" => ("#1A10B981", "#3310B981", "#34D399"),
            "battle.net" => ("#1A3B82F6", "#333B82F6", "#60A5FA"),
            "epic games" => ("#403F3F46", "#6652525B", "#D4D4D8"),
            "ea app" => ("#1AF97316", "#33F97316", "#FB923C"),
            "gog galaxy" => ("#1AA855F7", "#33A855F7", "#C084FC"),
            _ => ("#1A8B5CF6", "#338B5CF6", "#A78BFA")
        };
    }

    private static (string Bg, string Border, string Fg) GetAppCategoryColors(string category)
    {
        return (category ?? "APP").ToUpperInvariant() switch
        {
            "BROWSER" => ("#1A38BDF8", "#3338BDF8", "#38BDF8"),
            "GAME" => ("#1A8B5CF6", "#338B5CF6", "#A78BFA"),
            "STREAMING" => ("#1AEC4899", "#33EC4899", "#F472B6"),
            "SYSTEM" => ("#2471717A", "#4471717A", "#A1A1AA"),
            _ => ("#1A10B981", "#3310B981", "#34D399")
        };
    }

    private static (string Bg, string Border, string Fg) GetActivityBadgeColors(string badge, string category)
    {
        return category.ToUpperInvariant() switch
        {
            "WINDOW" => ("#1A06B6D4", "#3306B6D4", "#22D3EE"),
            "PROC" => ("#1A8B5CF6", "#338B5CF6", "#A78BFA"),
            "POWER" => badge.Contains("WARN") || badge.Contains("CRIT")
                ? ("#24F43F5E", "#55F43F5E", "#FDA4AF")
                : ("#1AF59E0B", "#33F59E0B", "#FBBF24"),
            _ => ("#1A10B981", "#3310B981", "#34D399")
        };
    }
}
