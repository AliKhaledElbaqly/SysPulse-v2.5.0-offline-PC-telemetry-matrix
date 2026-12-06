// Copyright (c) 2026 @AliElbakly (alialbaqly@gmail.com). All rights reserved.
// SysPulse // PC Telemetry Matrix — Obsidian Bento WPF Dashboard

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
using Microsoft.Win32;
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

        SyncSettingsUi();

        // Initial sync
        var initial = _orchestrator.ForceRefresh(rescanEventLog: false);
        RenderSnapshot(initial);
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
                        "SysPulse running in tray",
                        "Still tracking games, network sessions, and PC activity offline.");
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
        TxtHeaderUptime.Text = $"UP {totalHours:D2}:{up.Minutes:D2}:{up.Seconds:D2}";

        TimeSpan idle = NativeMethods.GetIdleTime();
        TxtIdleTime.Text = FormatIdleDuration(idle);
    }

    private void RenderSnapshot(TelemetrySnapshot snap)
    {
        _latestSnapshot = snap;

        // Header
        TxtHostName.Text = snap.HostName;
        TxtOsBadge.Text = snap.OsBadge;
        TxtCurrentUser.Text = snap.CurrentUser;
        TxtLastSync.Text = $"Synced at {snap.SyncedAt:HH:mm:ss}";

        // Boot & Shutdown
        TxtLastBootTime.Text = snap.Boot.DisplayTime;
        TxtLastBootRelative.Text = snap.Boot.RelativeTime;
        TxtLastBootDate.Text = snap.Boot.DateText;
        TxtBootBadge.Text = snap.Boot.Badge;

        TxtLastShutdownTime.Text = snap.Shutdown.DisplayTime;
        TxtLastShutdownDuration.Text = snap.Shutdown.OffDurationText;
        TxtLastShutdownDate.Text = snap.Shutdown.DateText;
        TxtShutdownBadge.Text = snap.Shutdown.Badge;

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
        TxtTotalGamingWeek.Text = snap.TotalGamingWeekLabel;
        RenderGames(snap.LastGames);

        // Network Sessions
        TxtAdapterName.Text = $"Adapter: {snap.ActiveAdapterName}";
        RenderNetworkSessions(snap.NetworkSessions);

        // Browser
        RenderBrowser(snap.LastBrowser);

        // Extended Activity Log
        RenderActivities(snap.Activities, snap.TotalStoredActivities);
    }

    private void RenderGames(List<GameRecord> games)
    {
        GamesListPanel.Children.Clear();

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
                            Text = "No games detected yet",
                            FontSize = 13.5,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = BrushFromHex("#E4E4E7")
                        },
                        new TextBlock
                        {
                            Text = "Launch any PC game (Steam, Epic, Riot, Battle.net, Xbox) or click '+ Track Game' above to register a custom .exe.",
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
                    Text = (i + 1).ToString(),
                    FontFamily = (System.Windows.Media.FontFamily)FindResource("FontMono"),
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
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#F4F4F5"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 260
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
                    Text = g.Platform,
                    FontFamily = (System.Windows.Media.FontFamily)FindResource("FontMono"),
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
                        Text = "RUNNING",
                        FontFamily = (System.Windows.Media.FontFamily)FindResource("FontMono"),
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
                    ? "Playing now"
                    : PowerEventService.FormatFriendlyDayTime(g.LastPlayedUtc.ToLocalTime()),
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
                    Text = GameTrackerService.FormatDurationShort(displaySecs),
                    FontFamily = (System.Windows.Media.FontFamily)FindResource("FontMono"),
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
                double totalGB = dlGB + ulGB;

                double dlRatio = Math.Clamp(dlGB / maxTotalGB, 0, 1);
                double ulRatio = Math.Clamp(ulGB / maxTotalGB, 0, 1 - dlRatio);
                double remRatio = Math.Max(0.0001, 1.0 - dlRatio - ulRatio);

                string label = i switch
                {
                    0 => "Session #1 (Current)",
                    1 => "Session #2 (Previous)",
                    _ => "Session #3"
                };

                DateTime startLocal = s.StartedUtc.ToLocalTime();
                DateTime endLocal = s.LastUpdatedUtc.ToLocalTime();
                string timeframe = s.IsCurrent
                    ? $"{PowerEventService.FormatFriendlyDayTime(startLocal)} – Now"
                    : $"{startLocal.ToString("MMM dd, hh:mm tt", CultureInfo.InvariantCulture)} – {endLocal.ToString("hh:mm tt", CultureInfo.InvariantCulture)}";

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
                            Text = "ACTIVE",
                            FontFamily = (System.Windows.Media.FontFamily)FindResource("FontMono"),
                            FontSize = 9.5,
                            Foreground = BrushFromHex("#22D3EE")
                        }
                    });
                }
                leftInfo.Children.Add(labelRow);
                leftInfo.Children.Add(new TextBlock
                {
                    Text = timeframe,
                    FontFamily = (System.Windows.Media.FontFamily)FindResource("FontMono"),
                    FontSize = 11.5,
                    Foreground = BrushFromHex("#A1A1AA"),
                    Margin = new Thickness(0, 2, 0, 0)
                });
                topGrid.Children.Add(leftInfo);

                var rightStats = new StackPanel { HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
                rightStats.Children.Add(new TextBlock
                {
                    Text = FormatBytesFriendly(s.DownloadBytes + s.UploadBytes),
                    FontFamily = (System.Windows.Media.FontFamily)FindResource("FontMono"),
                    FontSize = 13.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = System.Windows.Media.Brushes.White,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Right
                });
                rightStats.Children.Add(new TextBlock
                {
                    Text = $"Peak: {s.PeakMbps:0.0} Mbps",
                    FontFamily = (System.Windows.Media.FontFamily)FindResource("FontMono"),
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
                    Text = $"↓ {FormatBytesFriendly(s.DownloadBytes)}",
                    FontFamily = (System.Windows.Media.FontFamily)FindResource("FontMono"),
                    FontSize = 11.5,
                    Foreground = BrushFromHex("#67E8F9")
                });
                breakdown.Children.Add(new TextBlock
                {
                    Text = $"↑ {FormatBytesFriendly(s.UploadBytes)}",
                    FontFamily = (System.Windows.Media.FontFamily)FindResource("FontMono"),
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
                                Text = $"Session #{i + 1} — Pending next Windows login",
                                FontSize = 12.5,
                                Foreground = BrushFromHex("#71717A")
                            },
                            new TextBlock
                            {
                                Text = "Recorded locally",
                                FontFamily = (System.Windows.Media.FontFamily)FindResource("FontMono"),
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

    private void RenderBrowser(BrowserInfo b)
    {
        TxtBrowserName.Text = b.Name;
        TxtBrowserVersion.Text = b.Version;
        TxtBrowserLastActive.Text = b.LastActiveText;
        TxtBrowserTitle.Text = b.ActiveWindowTitle;
        TxtBrowserProcs.Text = $"{b.ProcessCount} Procs";
        TxtBrowserRam.Text = FormatBytesFriendly(b.WorkingSetBytes);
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
            TxtBrowserStatus.Text = "Foreground • Active";
            TxtBrowserStatus.Foreground = BrushFromHex("#34D399");
            BorderBrowserStatus.Background = BrushFromHex("#1A10B981");
            BorderBrowserStatus.BorderBrush = BrushFromHex("#4010B981");
        }
        else if (b.IsRunning)
        {
            TxtBrowserStatus.Text = "Background • Running";
            TxtBrowserStatus.Foreground = BrushFromHex("#FBBF24");
            BorderBrowserStatus.Background = BrushFromHex("#1AF59E0B");
            BorderBrowserStatus.BorderBrush = BrushFromHex("#33F59E0B");
        }
        else
        {
            TxtBrowserStatus.Text = "Inactive • Closed";
            TxtBrowserStatus.Foreground = BrushFromHex("#A1A1AA");
            BorderBrowserStatus.Background = BrushFromHex("#FF27272A");
            BorderBrowserStatus.BorderBrush = BrushFromHex("#FF3F3F46");
        }
    }

    private void RenderActivities(List<ActivityEventRecord> allActivities, int totalStored, bool force = false)
    {
        string headId = allActivities.Count > 0 ? allActivities[0].Id : "empty";
        string renderKey = $"{headId}|{totalStored}|{_activeCategoryFilter}|{_searchQuery}";
        if (!force && renderKey == _lastActivityRenderKey)
            return;
        _lastActivityRenderKey = renderKey;

        IEnumerable<ActivityEventRecord> filtered = allActivities;

        if (_activeCategoryFilter != "ALL")
        {
            filtered = filtered.Where(a => a.Category.Equals(_activeCategoryFilter, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(_searchQuery))
        {
            string q = _searchQuery.Trim();
            filtered = filtered.Where(a =>
                a.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                a.Detail.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                a.Badge.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        // Render up to 200 filtered items smoothly in UI (all 500 remain searchable & stored!)
        var visibleList = filtered.Take(200).ToList();
        TxtActivityCount.Text = visibleList.Count == totalStored
            ? $"{totalStored} / 500 LOGS"
            : $"{visibleList.Count} SHOWN • {totalStored} STORED";

        ActivityTimelinePanel.Children.Clear();

        if (visibleList.Count == 0)
        {
            ActivityTimelinePanel.Children.Add(new TextBlock
            {
                Text = "No matching activity logs.",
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
            DateTime localDt = item.TimestampUtc.ToLocalTime();
            string timeText = localDt.Date == today
                ? localDt.ToString("HH:mm:ss", CultureInfo.InvariantCulture)
                : localDt.ToString("MMM dd HH:mm", CultureInfo.InvariantCulture);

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
                Text = item.Title,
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
                    Text = item.Badge,
                    FontFamily = (System.Windows.Media.FontFamily)FindResource("FontMono"),
                    FontSize = 9,
                    Foreground = BrushFromHex(bFg)
                }
            });

            leftCol.Children.Add(topLine);
            leftCol.Children.Add(new TextBlock
            {
                Text = item.Detail,
                FontSize = 11.5,
                Foreground = BrushFromHex("#A1A1AA"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 8, 0),
                ToolTip = item.Detail
            });
            Grid.SetColumn(leftCol, 0);

            var timeBlock = new TextBlock
            {
                Text = timeText,
                FontFamily = (System.Windows.Media.FontFamily)FindResource("FontMono"),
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
        FlashCard(CardBrowser);
        FlashCard(CardActivity);

        var snap = _orchestrator.ForceRefresh(rescanEventLog: true);
        RenderSnapshot(snap);
        ShowToast($"Telemetry matrix synchronized ({snap.TotalStoredActivities} offline logs)");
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
        _suppressSettingsChange = false;
        (System.Windows.Application.Current as App)?.SyncTrayStartupCheckbox(s.StartWithWindows);
    }

    private void BtnSettings_Click(object sender, RoutedEventArgs e)
    {
        SyncSettingsUi();
        SettingsOverlay.Visibility = Visibility.Visible;
    }

    private void BtnQuickAddGame_Click(object sender, RoutedEventArgs e)
    {
        SyncSettingsUi();
        SettingsOverlay.Visibility = Visibility.Visible;
        TxtCustomGameExe.Focus();
    }

    private void BtnCloseSettings_Click(object sender, RoutedEventArgs e)
    {
        SettingsOverlay.Visibility = Visibility.Collapsed;
    }

    private void SettingsToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressSettingsChange) return;
        bool startWin = ChkStartWithWindows.IsChecked == true;
        bool minTray = ChkMinimizeToTray.IsChecked == true;
        _orchestrator.UpdateSettings(startWin, minTray);
        (System.Windows.Application.Current as App)?.SyncTrayStartupCheckbox(startWin);
        ShowToast("Preferences saved locally");
    }

    private void BtnBrowseGameExe_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select Game Executable (.exe)",
            Filter = "Executables (*.exe)|*.exe|All files (*.*)|*.*"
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
            ShowToast("Select or enter a game .exe name first");
            return;
        }

        if (string.IsNullOrWhiteSpace(title))
            title = System.IO.Path.GetFileNameWithoutExtension(exe);

        _orchestrator.AddCustomGame(exe, title, platform);
        TxtCustomGameExe.Text = "";
        TxtCustomGameTitle.Text = "";
        SettingsOverlay.Visibility = Visibility.Collapsed;
        ShowToast($"Now tracking game: {title}");
    }

    private void BtnExportJson_Click(object sender, RoutedEventArgs e)
    {
        string path = _orchestrator.ExportCurrentTelemetry();
        SettingsOverlay.Visibility = Visibility.Collapsed;
        ShowToast($"Exported offline JSON: {System.IO.Path.GetFileName(path)}");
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
        ShowToast("Local activity history cleared");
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

    public void RenderShowcaseSnapshot(TelemetrySnapshot snap, bool showSettingsModal, string? searchFilter = null)
    {
        _lastActivityRenderKey = "";
        _activeCategoryFilter = "ALL";
        _searchQuery = searchFilter ?? "";
        TxtLogSearch.Text = _searchQuery;
        TxtLogSearchPlaceholder.Visibility = string.IsNullOrEmpty(_searchQuery) ? Visibility.Visible : Visibility.Collapsed;
        SettingsOverlay.Visibility = showSettingsModal ? Visibility.Visible : Visibility.Collapsed;

        RenderSnapshot(snap);
        TxtLiveSessionClock.Text = "08h 06m 14s";
        TxtHeaderUptime.Text = "UP 08:06:14";
        TxtIdleTime.Text = "2m";
        TxtLastSync.Text = "Synced just now";
    }

    // --- Formatting & Color Helpers ---

    private static SolidColorBrush BrushFromHex(string hex)
    {
        if (BrushCache.TryGetValue(hex, out var cached))
            return cached;

        var brush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        BrushCache[hex] = brush;
        return brush;
    }

    private static string FormatIdleDuration(TimeSpan idle)
    {
        if (idle.TotalSeconds < 60) return $"{(int)idle.TotalSeconds}s";
        if (idle.TotalHours < 1) return $"{(int)idle.TotalMinutes}m";
        return $"{(int)idle.TotalHours}h {idle.Minutes:D2}m";
    }

    private static string FormatBytesFriendly(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        double kb = bytes / 1024.0;
        if (kb < 1024) return $"{kb:0.0} KB";
        double mb = kb / 1024.0;
        if (mb < 1024) return $"{mb:0.0} MB";
        double gb = mb / 1024.0;
        return $"{gb:0.00} GB";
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
