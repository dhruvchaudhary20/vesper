using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Vesper.Models;
using Vesper.Services;
using Vesper.Widgets;

namespace Vesper.Views
{
    public partial class MainWindow : Window
    {
        private AppSettings _settings;
        private ThemePalette _theme;
        private readonly bool _isScreensaver;
        private readonly AudioVisualizerService _audio = new AudioVisualizerService();
        private readonly MediaService _media = new MediaService();
        private readonly WeatherService _weather;
        private readonly SystemStatsService _stats = new SystemStatsService();
        private PetRoamOverlay _petRoam;
        private PetWidget _activePetWidget;

        private readonly DispatcherTimer _fastTimer;
        private readonly DispatcherTimer _secondTimer;
        private readonly DispatcherTimer _idleTimer;

        private readonly List<WidgetHost> _hosts = new List<WidgetHost>();
        private readonly List<Window> _dimWindows = new List<Window>();

        private bool _editMode;
        private bool _hudVisible;
        private DateTime _lastMouseMoveUtc = DateTime.UtcNow;
        private Point _initialMousePos;
        private bool _initialMouseCaptured;
        private int _shiftTick;
        private string _lastEffectiveThemeId = "";
        private int _lastRenderedPage = -1;
        private SettingsWindow _openSettings;

        // Drag / Resize state
        private WidgetHost _activeHost;
        private bool _isResizing;
        private Point _dragStartPoint;
        private double _origX, _origY, _origW, _origH;

        public MainWindow(AppSettings settings, bool isScreensaver)
        {
            InitializeComponent();
            _settings = settings ?? new AppSettings();
            _settings.EnsurePages();
            _isScreensaver = isScreensaver;
            _theme = _settings.GetEffectiveTheme();
            _lastEffectiveThemeId = _theme.Id;

            if (_isScreensaver)
                ShowInTaskbar = false;

            _weather = new WeatherService(_settings);
            _media.FetchLyricsEnabled = _settings.FetchSyncedLyrics;

            _petRoam = new PetRoamOverlay(_audio);
            _petRoam.ReturnedHome += delegate
            {
                if (_activePetWidget != null) _activePetWidget.TriggerReturnEnter();
            };
            _petRoam.ReturnedHomeAt += delegate(double normX)
            {
                if (_activePetWidget != null) _activePetWidget.TriggerReturnEnterAt(normX);
            };
            _petRoam.RealActionRequested += OnPetRealAction;
            _petRoam.TryNibbleCallback = OnPetTryNibble;
            _petRoam.PetStatsSaved += SaveSettingsSilently;
            PetRoamHost.Children.Add(_petRoam);

            WireHudButtons();

            Loaded += OnLoaded;
            Closed += OnWindowClosed;
            SizeChanged += delegate { LayoutAllHosts(); DrawBackgroundLayer(); DrawEditGrid(); };

            _media.SnapshotUpdated += delegate(MediaSnapshot snap)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    for (int i = 0; i < _hosts.Count; i++)
                        _hosts[i].Widget.OnMediaUpdated(snap);
                    if (_petRoam != null) _petRoam.UpdateMedia(snap);
                }));
            };
            _weather.WeatherUpdated += delegate(WeatherData data)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    for (int i = 0; i < _hosts.Count; i++)
                        _hosts[i].Widget.OnWeatherUpdated(data);
                    if (_petRoam != null) _petRoam.UpdateWeather(data);
                }));
            };
            _stats.StatsUpdated += delegate(SystemStatsSnapshot snap)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    for (int i = 0; i < _hosts.Count; i++)
                        _hosts[i].Widget.OnStatsUpdated(snap);
                    if (_petRoam != null) _petRoam.UpdateStats(snap);
                }));
            };

            _fastTimer = new DispatcherTimer(DispatcherPriority.Render);
            _fastTimer.Interval = TimeSpan.FromMilliseconds(33); // ~30 fps smooth, very low CPU
            _fastTimer.Tick += OnFastTick;

            _secondTimer = new DispatcherTimer();
            _secondTimer.Interval = TimeSpan.FromSeconds(1);
            _secondTimer.Tick += OnSecondTick;

            _idleTimer = new DispatcherTimer();
            _idleTimer.Interval = TimeSpan.FromMilliseconds(350);
            _idleTimer.Tick += OnIdleCheck;
        }

        private void WireHudButtons()
        {
            WirePill(BtnEdit, delegate { SetEditMode(!_editMode); });
            WirePill(BtnTheme, delegate { CycleTheme(); });
            WirePill(BtnSettings, delegate { OpenSettings(); });
            WirePill(BtnExit, delegate { Close(); });
            WirePill(BtnDoneEdit, delegate { SetEditMode(false); });
        }

        private static void WirePill(Border b, Action onClick)
        {
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; if (onClick != null) onClick(); };
            b.MouseEnter += delegate { b.Opacity = 0.85; };
            b.MouseLeave += delegate { b.Opacity = 1.0; };
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            PositionOnTargetMonitor();
            ApplyThemeVisuals();
            RebuildWidgets();
            BuildEditDock();
            SetupSecondaryMonitors();

            _audio.Start();
            _media.Start();
            _weather.Start();
            _stats.Start();

            _fastTimer.Start();
            _secondTimer.Start();
            _idleTimer.Start();

            Cursor = Cursors.None;
            ShowToast("Press Esc or double-click to exit  ·  Move mouse for Customize", 3200);
        }

        private void PositionOnTargetMonitor()
        {
            System.Windows.Forms.Screen target = System.Windows.Forms.Screen.PrimaryScreen;
            if (!string.IsNullOrEmpty(_settings.TargetMonitorDevice))
            {
                foreach (System.Windows.Forms.Screen sc in System.Windows.Forms.Screen.AllScreens)
                {
                    if (string.Equals(sc.DeviceName, _settings.TargetMonitorDevice, StringComparison.OrdinalIgnoreCase))
                    {
                        target = sc;
                        break;
                    }
                }
            }

            // Convert device pixels to WPF DIPs cleanly
            PresentationSource src = PresentationSource.FromVisual(this);
            double sx = 1.0, sy = 1.0;
            if (src != null && src.CompositionTarget != null)
            {
                sx = src.CompositionTarget.TransformToDevice.M11;
                sy = src.CompositionTarget.TransformToDevice.M22;
            }
            // Always cover taskbar completely like a native screensaver
            WindowState = WindowState.Normal;
            Left = target.Bounds.Left / sx;
            Top = target.Bounds.Top / sy;
            Width = target.Bounds.Width / sx;
            Height = target.Bounds.Height / sy;
            WindowState = WindowState.Maximized;
            Topmost = true;
            Activate();
            Focus();
        }

        private void SetupSecondaryMonitors()
        {
            CloseSecondaryMonitors();
            if (!_settings.MultiMonitorDimOthers) return;

            System.Windows.Forms.Screen[] screens = System.Windows.Forms.Screen.AllScreens;
            if (screens.Length <= 1) return;

            string primaryName = !string.IsNullOrEmpty(_settings.TargetMonitorDevice)
                ? _settings.TargetMonitorDevice
                : System.Windows.Forms.Screen.PrimaryScreen.DeviceName;

            PresentationSource src = PresentationSource.FromVisual(this);
            double sx = 1.0, sy = 1.0;
            if (src != null && src.CompositionTarget != null)
            {
                sx = src.CompositionTarget.TransformToDevice.M11;
                sy = src.CompositionTarget.TransformToDevice.M22;
            }

            for (int i = 0; i < screens.Length; i++)
            {
                if (string.Equals(screens[i].DeviceName, primaryName, StringComparison.OrdinalIgnoreCase))
                    continue;
                Window dim = new Window
                {
                    WindowStyle = WindowStyle.None,
                    ResizeMode = ResizeMode.NoResize,
                    Topmost = true,
                    ShowInTaskbar = false,
                    Background = _theme.BgBrush,
                    Left = screens[i].Bounds.Left / sx,
                    Top = screens[i].Bounds.Top / sy,
                    Width = screens[i].Bounds.Width / sx,
                    Height = screens[i].Bounds.Height / sy,
                    Cursor = Cursors.None
                };
                dim.KeyDown += Window_KeyDown;
                dim.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
                {
                    if (ev.ClickCount >= 2) Close();
                };
                dim.Show();
                _dimWindows.Add(dim);
            }
        }

        private void CloseSecondaryMonitors()
        {
            for (int i = 0; i < _dimWindows.Count; i++)
            {
                try { _dimWindows[i].Close(); } catch { }
            }
            _dimWindows.Clear();
        }

        private void ApplyThemeVisuals()
        {
            _theme = _settings.GetEffectiveTheme();
            _lastEffectiveThemeId = _theme.Id;
            Background = _theme.BgBrush;
            RootGrid.Background = _theme.BgBrush;
            DimScrim.Opacity = Math.Max(0.0, Math.Min(0.78, _settings.DimOpacity));

            try
            {
                if (!string.IsNullOrEmpty(_settings.FontFamilyName))
                    FontFamily = new FontFamily(_settings.FontFamilyName);
            }
            catch { }

            Color hudBg = Color.FromArgb(215, _theme.Surface.R, _theme.Surface.G, _theme.Surface.B);
            HudBar.Background = new SolidColorBrush(hudBg);
            HudBar.BorderBrush = _theme.BorderBrush;
            HudPagesSep.Background = _theme.BorderBrush;
            PageDotsBar.Background = new SolidColorBrush(Color.FromArgb(190, _theme.Surface.R, _theme.Surface.G, _theme.Surface.B));
            PageDotsBar.BorderBrush = _theme.BorderBrush;

            BtnEdit.Background = _editMode ? _theme.AccentDimBrush : Brushes.Transparent;
            BtnEditLabel.Foreground = _editMode ? _theme.AccentBrush : _theme.TextPrimaryBrush;
            BtnEditLabel.Text = _editMode ? "Done  E" : "Customize";

            BtnTheme.Background = Brushes.Transparent;
            BtnThemeLabel.Foreground = _theme.TextPrimaryBrush;
            BtnThemeLabel.Text = _theme.Name;

            BtnSettings.Background = Brushes.Transparent;
            BtnSettingsLabel.Foreground = _theme.TextPrimaryBrush;

            BtnExit.Background = Brushes.Transparent;
            BtnExitLabel.Foreground = _theme.TextMutedBrush;

            EditDock.Background = new SolidColorBrush(Color.FromArgb(232, _theme.Surface.R, _theme.Surface.G, _theme.Surface.B));
            EditDock.BorderBrush = _theme.BorderBrush;
            EditHintText.Foreground = _theme.TextMutedBrush;
            BtnDoneEdit.Background = _theme.AccentDimBrush;
            BtnDoneEdit.BorderBrush = _theme.AccentBrush;
            BtnDoneEdit.BorderThickness = new Thickness(1);
            BtnDoneEditLabel.Foreground = _theme.AccentBrush;

            ToastBadge.Background = new SolidColorBrush(Color.FromArgb(220, _theme.Surface.R, _theme.Surface.G, _theme.Surface.B));
            ToastBadge.BorderBrush = _theme.BorderBrush;
            ToastText.Foreground = _theme.TextPrimaryBrush;
            EmptyPageHint.Foreground = _theme.TextMutedBrush;

            for (int i = 0; i < _hosts.Count; i++)
                ApplyHostStyle(_hosts[i]);
            if (_petRoam != null) _petRoam.Configure(_theme, _settings);

            for (int i = 0; i < _dimWindows.Count; i++)
                _dimWindows[i].Background = _theme.BgBrush;

            DrawBackgroundLayer();
            DrawEditGrid();
            BuildPageIndicators();
            BuildEditDock();
        }

        private void BuildPageIndicators()
        {
            _settings.EnsurePages();
            HudPagesPanel.Children.Clear();
            PageDotsPanel.Children.Clear();

            for (int p = 0; p < _settings.PageCount; p++)
            {
                bool active = (p == _settings.ActivePage);
                int captured = p;

                // Top-right toolbar compact pill
                Border pill = new Border
                {
                    CornerRadius = new CornerRadius(11),
                    Padding = new Thickness(9, 4, 9, 4),
                    Margin = new Thickness(0, 0, p < _settings.PageCount - 1 ? 3 : 0, 0),
                    Cursor = Cursors.Hand,
                    Tag = "interactive",
                    Background = active ? _theme.AccentDimBrush : Brushes.Transparent,
                    BorderBrush = active ? new SolidColorBrush(Color.FromArgb(120, _theme.Accent.R, _theme.Accent.G, _theme.Accent.B)) : Brushes.Transparent,
                    BorderThickness = new Thickness(1)
                };
                pill.Child = new TextBlock
                {
                    Text = (p + 1).ToString(),
                    FontSize = 11,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontWeight = FontWeights.SemiBold,
                    Foreground = active ? _theme.AccentBrush : _theme.TextMutedBrush,
                    ToolTip = _settings.GetPageName(p)
                };
                WirePill(pill, delegate { SwitchToPage(captured); });
                HudPagesPanel.Children.Add(pill);

                // Bottom-center subtle pill dot
                Border dot = new Border
                {
                    Width = active ? 22 : 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Margin = new Thickness(3, 0, 3, 0),
                    Cursor = Cursors.Hand,
                    Tag = "interactive",
                    ToolTip = _settings.GetPageName(p),
                    Background = active ? _theme.AccentBrush : new SolidColorBrush(Color.FromArgb(80, _theme.TextMuted.R, _theme.TextMuted.G, _theme.TextMuted.B))
                };
                WirePill(dot, delegate { SwitchToPage(captured); });
                PageDotsPanel.Children.Add(dot);
            }

            // Tiny '+' button in HudPagesPanel for fast page creation
            Border addBtn = new Border
            {
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(7, 4, 7, 4),
                Margin = new Thickness(3, 0, 0, 0),
                Cursor = Cursors.Hand,
                Tag = "interactive",
                Background = Brushes.Transparent,
                ToolTip = "Add new page"
            };
            addBtn.Child = new TextBlock
            {
                Text = "+",
                FontSize = 12,
                FontFamily = new FontFamily("Segoe UI"),
                FontWeight = FontWeights.SemiBold,
                Foreground = _theme.TextMutedBrush
            };
            WirePill(addBtn, delegate
            {
                int np = _settings.AddPage();
                SettingsStore.Save(_settings);
                SwitchToPage(np);
                ShowToast("Added " + _settings.GetPageName(np) + " · Press E to add widgets", 2000);
            });
            HudPagesPanel.Children.Add(addBtn);
        }

        private void SwitchToPage(int targetPage)
        {
            _settings.EnsurePages();
            int clamped = Math.Max(0, Math.Min(_settings.PageCount - 1, targetPage));
            if (clamped == _settings.ActivePage && _lastRenderedPage == clamped) return;

            int dir = (clamped >= _settings.ActivePage) ? 1 : -1;
            _settings.ActivePage = clamped;
            SettingsStore.Save(_settings);

            RebuildWidgets();
            BuildPageIndicators();
            BuildEditDock();

            // Subtle smooth horizontal glide + fade transition
            PageSlideTransform.BeginAnimation(TranslateTransform.XProperty, null);
            PageSlideHost.BeginAnimation(OpacityProperty, null);
            PageSlideTransform.X = dir * 42;
            PageSlideHost.Opacity = 0.0;
            PageSlideTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            PageSlideHost.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(240)));

            if (_hosts.Count == 0)
                ShowToast(_settings.GetPageName(clamped) + " (empty)  ·  Toggle widgets or pick a preset", 2000);
            else
                ShowToast(_settings.GetPageName(clamped) + "  (" + (clamped + 1) + "/" + _settings.PageCount + ")  ·  ← → to switch", 1500);
        }

        private void DrawBackgroundLayer()
        {
            if (BgLayer == null) return;
            BgLayer.Children.Clear();
            double w = BgLayer.ActualWidth;
            double h = BgLayer.ActualHeight;
            if (w < 40 || h < 40) return;

            BackgroundStyle style = _settings.GetBackgroundStyle();
            if (style == BackgroundStyle.PureDark)
            {
                BgLayer.Background = _theme.BgBrush;
            }
            else if (style == BackgroundStyle.SoftVignette)
            {
                RadialGradientBrush rg = new RadialGradientBrush(
                    Color.FromArgb(120, _theme.Surface.R, _theme.Surface.G, _theme.Surface.B),
                    _theme.Background);
                rg.Center = new Point(0.5, 0.42);
                rg.GradientOrigin = new Point(0.5, 0.42);
                rg.RadiusX = 0.72;
                rg.RadiusY = 0.72;
                BgLayer.Background = rg;
            }
            else if (style == BackgroundStyle.AmbientWash)
            {
                BgLayer.Background = _theme.BgBrush;
                byte a1 = (byte)(_theme.Id == "night-red" ? 26 : 30);
                RadialGradientBrush g1 = new RadialGradientBrush(
                    Color.FromArgb(a1, _theme.Accent.R, _theme.Accent.G, _theme.Accent.B),
                    Color.FromArgb(0, _theme.Accent.R, _theme.Accent.G, _theme.Accent.B));
                g1.Center = new Point(0.20, 0.25);
                g1.GradientOrigin = new Point(0.20, 0.25);
                g1.RadiusX = 0.65;
                g1.RadiusY = 0.65;
                BgLayer.Children.Add(new Rectangle { Width = w, Height = h, Fill = g1 });

                RadialGradientBrush g2 = new RadialGradientBrush(
                    Color.FromArgb(20, _theme.TextMuted.R, _theme.TextMuted.G, _theme.TextMuted.B),
                    Color.FromArgb(0, _theme.TextMuted.R, _theme.TextMuted.G, _theme.TextMuted.B));
                g2.Center = new Point(0.84, 0.78);
                g2.GradientOrigin = new Point(0.84, 0.78);
                g2.RadiusX = 0.55;
                g2.RadiusY = 0.55;
                BgLayer.Children.Add(new Rectangle { Width = w, Height = h, Fill = g2 });
            }
            else // SubtleDots
            {
                BgLayer.Background = _theme.BgBrush;
                Brush db = new SolidColorBrush(Color.FromArgb(24, _theme.TextMuted.R, _theme.TextMuted.G, _theme.TextMuted.B));
                double step = 34;
                for (double x = 17; x < w; x += step)
                {
                    for (double y = 17; y < h; y += step)
                    {
                        Ellipse d = new Ellipse { Width = 1.8, Height = 1.8, Fill = db };
                        Canvas.SetLeft(d, x);
                        Canvas.SetTop(d, y);
                        BgLayer.Children.Add(d);
                    }
                }
            }
        }

        private void RebuildWidgets()
        {
            _settings.EnsurePages();
            if (_petRoam != null && _petRoam.IsActive) _petRoam.ForceReturnHome();
            _activePetWidget = null;
            WidgetStage.Children.Clear();
            _hosts.Clear();

            int curPage = _settings.ActivePage;
            _lastRenderedPage = curPage;
            for (int i = 0; i < _settings.Widgets.Count; i++)
            {
                WidgetLayoutItem item = _settings.Widgets[i];
                if (!item.Enabled || item.Page != curPage) continue;
                AddHostForItem(item);
            }
            EmptyPageHint.Visibility = (_hosts.Count == 0) ? Visibility.Visible : Visibility.Collapsed;
            LayoutAllHosts();

            // Seed current snapshots immediately
            MediaSnapshot ms = _media.Current;
            WeatherData wd = _weather.Current;
            SystemStatsSnapshot st = _stats.Current;
            for (int i = 0; i < _hosts.Count; i++)
            {
                _hosts[i].Widget.OnMediaUpdated(ms);
                _hosts[i].Widget.OnWeatherUpdated(wd);
                _hosts[i].Widget.OnStatsUpdated(st);
                _hosts[i].Widget.OnSecondTick();
            }
        }

        private void AddHostForItem(WidgetLayoutItem item)
        {
            VesperWidgetBase widget = CreateWidget(item.GetKind());
            WidgetHost host = new WidgetHost(item, widget);

            host.Container.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (!_editMode) return;
                if (VesperWidgetBase.IsInteractiveElement(e.OriginalSource as DependencyObject)) return;
                e.Handled = true;
                StartDrag(host, e.GetPosition(WidgetStage), false);
            };
            host.Container.MouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                if (!_editMode) return;
                e.Handled = true;
                double delta = e.Delta > 0 ? 0.08 : -0.08;
                host.Item.FontScale = Math.Max(0.55, Math.Min(1.8, host.Item.FontScale + delta));
                host.Widget.Configure(_theme, _settings, host.Item.FontScale);
                ShowToast(host.Widget.DisplayTitle + " text scale: " + Math.Round(host.Item.FontScale * 100) + "%", 1100);
            };
            host.ResizeHandle.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (!_editMode) return;
                e.Handled = true;
                StartDrag(host, e.GetPosition(WidgetStage), true);
            };
            host.RemoveBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                host.Item.Enabled = false;
                SaveAndRebuild();
            };
            host.CardToggleBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                host.Item.ShowCard = !host.Item.ShowCard;
                ApplyHostStyle(host);
                SettingsStore.Save(_settings);
            };

            _hosts.Add(host);
            WidgetStage.Children.Add(host.Container);
            ApplyHostStyle(host);
        }

        private void ApplyHostStyle(WidgetHost host)
        {
            bool showCard = host.Item.ShowCard;
            host.Card.CornerRadius = new CornerRadius(_settings.CardCornerRadius);
            byte cardA = (byte)Math.Max(0, Math.Min(255, _settings.CardOpacity * 255.0));
            SolidColorBrush cardBg = new SolidColorBrush(Color.FromArgb(cardA, _theme.Surface.R, _theme.Surface.G, _theme.Surface.B));

            if (_editMode)
            {
                host.Card.Background = showCard ? cardBg : new SolidColorBrush(Color.FromArgb(40, _theme.Surface.R, _theme.Surface.G, _theme.Surface.B));
                host.Card.BorderBrush = new SolidColorBrush(Color.FromArgb(170, _theme.Accent.R, _theme.Accent.G, _theme.Accent.B));
                host.Card.BorderThickness = new Thickness(1.4);
                host.EditChrome.Visibility = Visibility.Visible;
                host.ResizeHandle.Visibility = Visibility.Visible;
                host.EditTitle.Text = host.Widget.DisplayTitle.ToUpperInvariant();
                host.EditTitle.Foreground = _theme.AccentBrush;
                host.EditHeaderBg.Background = new SolidColorBrush(Color.FromArgb(200, _theme.Background.R, _theme.Background.G, _theme.Background.B));
                host.CardToggleBtn.Foreground = showCard ? _theme.AccentBrush : _theme.TextMutedBrush;
                host.RemoveBtn.Foreground = _theme.TextPrimaryBrush;
                host.ResizeGlyph.Foreground = _theme.AccentBrush;
            }
            else
            {
                host.Card.Background = showCard ? cardBg : Brushes.Transparent;
                host.Card.BorderBrush = (showCard && _settings.ShowSubtleBorders) ? _theme.BorderBrush : Brushes.Transparent;
                host.Card.BorderThickness = new Thickness(showCard && _settings.ShowSubtleBorders ? 1 : 0);
                host.EditChrome.Visibility = Visibility.Collapsed;
                host.ResizeHandle.Visibility = Visibility.Collapsed;
            }

            host.Widget.Configure(_theme, _settings, host.Item.FontScale);
        }

        private void LayoutAllHosts()
        {
            double cw = WidgetStage.ActualWidth;
            double ch = WidgetStage.ActualHeight;
            if (cw < 40 || ch < 40) return;

            double pad = Math.Max(0.0, Math.Min(18.0, _settings.WidgetSpacing));
            for (int i = 0; i < _hosts.Count; i++)
            {
                WidgetHost h = _hosts[i];
                double x = Math.Max(0, Math.Min(0.95, h.Item.X)) * cw + pad;
                double y = Math.Max(0, Math.Min(0.95, h.Item.Y)) * ch + pad;
                double w = Math.Max(0.10, Math.Min(1.0 - h.Item.X, h.Item.W)) * cw - pad * 2;
                double ht = Math.Max(0.10, Math.Min(1.0 - h.Item.Y, h.Item.H)) * ch - pad * 2;

                Canvas.SetLeft(h.Container, x);
                Canvas.SetTop(h.Container, y);
                h.Container.Width = Math.Max(90, w);
                h.Container.Height = Math.Max(70, ht);
            }
        }

        private VesperWidgetBase CreateWidget(WidgetKind kind)
        {
            switch (kind)
            {
                case WidgetKind.Clock: return new ClockWidget();
                case WidgetKind.Music: return new MusicWidget(_media, SaveSettingsSilently);
                case WidgetKind.Visualizer: return new VisualizerWidget(_audio, SaveSettingsSilently);
                case WidgetKind.Calendar: return new CalendarWidget(SaveSettingsSilently);
                case WidgetKind.Pomodoro: return new PomodoroWidget();
                case WidgetKind.Stopwatch: return new StopwatchWidget();
                case WidgetKind.Weather: return new WeatherWidget(_weather);
                case WidgetKind.SystemStats: return new SystemStatsWidget();
                case WidgetKind.Pet:
                {
                    PetWidget pw = new PetWidget(_audio, SaveSettingsSilently);
                    _activePetWidget = pw;
                    pw.PetRequestedExit += delegate(PetSpecies sp, double gateNormY)
                    {
                        if (_petRoam == null || !_settings.PetFreeRoam) return;
                        Rect roomRect = GetHostRect(WidgetKind.Pet);
                        if (!roomRect.IsEmpty)
                        {
                            _petRoam.Configure(_theme, _settings);
                            _petRoam.BeginExitFromRoom(roomRect, gateNormY);
                        }
                        else pw.TriggerReturnEnter();
                    };
                    pw.CallHomeRequested += delegate
                    {
                        if (_petRoam != null)
                        {
                            Rect roomRect = GetHostRect(WidgetKind.Pet);
                            if (!roomRect.IsEmpty) _petRoam.CallHome(roomRect);
                            else _petRoam.ForceReturnHome();
                        }
                    };
                    pw.PetDragHandoffStart += delegate(Point localPt)
                    {
                        if (_petRoam == null) return;
                        Rect r = GetHostRect(WidgetKind.Pet);
                        if (!r.IsEmpty)
                        {
                            _petRoam.Configure(_theme, _settings);
                            _petRoam.BeginExternalDrag(new Point(r.Left + localPt.X, r.Top + localPt.Y));
                        }
                    };
                    pw.PetDragHandoffMove += delegate(Point localPt)
                    {
                        if (_petRoam == null || !_petRoam.IsActive) return;
                        Rect r = GetHostRect(WidgetKind.Pet);
                        if (!r.IsEmpty) _petRoam.UpdateExternalDrag(new Point(r.Left + localPt.X, r.Top + localPt.Y));
                    };
                    pw.PetDragHandoffEnd += delegate(Point localPt)
                    {
                        if (_petRoam == null || !_petRoam.IsActive) return;
                        Rect r = GetHostRect(WidgetKind.Pet);
                        if (!r.IsEmpty) _petRoam.EndExternalDrag(new Point(r.Left + localPt.X, r.Top + localPt.Y), BuildRoamPlatforms());
                    };
                    return pw;
                }
                default: return new ClockWidget();
            }
        }

        private void SaveSettingsSilently()
        {
            SettingsStore.Save(_settings);
        }

        private void SaveAndRebuild()
        {
            SettingsStore.Save(_settings);
            RebuildWidgets();
            BuildEditDock();
        }

        private void SetEditMode(bool enable)
        {
            _editMode = enable;
            EditGridCanvas.Visibility = enable ? Visibility.Visible : Visibility.Collapsed;
            EditDock.Visibility = enable ? Visibility.Visible : Visibility.Collapsed;
            if (enable)
            {
                Cursor = Cursors.Arrow;
                ShowHud();
                DrawEditGrid();
                BuildEditDock();
            }
            else
            {
                SettingsStore.Save(_settings);
            }
            ApplyThemeVisuals();
        }

        private void DrawEditGrid()
        {
            EditGridCanvas.Children.Clear();
            if (!_editMode) return;
            double w = EditGridCanvas.ActualWidth;
            double h = EditGridCanvas.ActualHeight;
            if (w < 40 || h < 40) return;

            Brush dotBrush = new SolidColorBrush(Color.FromArgb(46, _theme.TextMuted.R, _theme.TextMuted.G, _theme.TextMuted.B));
            for (int gx = 1; gx < 20; gx++)
            {
                double x = w * gx / 20.0;
                for (int gy = 1; gy < 12; gy++)
                {
                    double y = h * gy / 12.0;
                    Ellipse d = new Ellipse { Width = 2.5, Height = 2.5, Fill = dotBrush };
                    Canvas.SetLeft(d, x - 1.25);
                    Canvas.SetTop(d, y - 1.25);
                    EditGridCanvas.Children.Add(d);
                }
            }
        }

        private void BuildEditDock()
        {
            AddWidgetRow.Children.Clear();
            EditPagesRow.Children.Clear();
            PresetRow.Children.Clear();
            _settings.EnsurePages();

            for (int p = 0; p < _settings.PageCount; p++)
            {
                bool pActive = (p == _settings.ActivePage);
                int capturedP = p;
                Border pb = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(8, 3, 8, 3),
                    Margin = new Thickness(0, 0, 3, 0),
                    Cursor = Cursors.Hand,
                    Tag = "interactive",
                    BorderThickness = new Thickness(1),
                    Background = pActive ? _theme.AccentDimBrush : Brushes.Transparent,
                    BorderBrush = pActive ? _theme.AccentBrush : _theme.BorderBrush
                };
                pb.Child = new TextBlock
                {
                    Text = "P" + (p + 1),
                    FontSize = 9.5,
                    FontFamily = new FontFamily("Segoe UI Semibold"),
                    Foreground = pActive ? _theme.AccentBrush : _theme.TextMutedBrush
                };
                WirePill(pb, delegate { SwitchToPage(capturedP); });
                EditPagesRow.Children.Add(pb);
            }
            Border addPageBtn = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(7, 3, 7, 3),
                Margin = new Thickness(0, 0, _settings.PageCount > 1 ? 3 : 0, 0),
                Cursor = Cursors.Hand,
                Tag = "interactive",
                BorderThickness = new Thickness(1),
                Background = Brushes.Transparent,
                BorderBrush = _theme.BorderBrush,
                ToolTip = "Add a new page"
            };
            addPageBtn.Child = new TextBlock
            {
                Text = "+ Page",
                FontSize = 9.5,
                FontFamily = new FontFamily("Segoe UI Semibold"),
                Foreground = _theme.TextMutedBrush
            };
            WirePill(addPageBtn, delegate
            {
                int np = _settings.AddPage();
                SettingsStore.Save(_settings);
                SwitchToPage(np);
            });
            EditPagesRow.Children.Add(addPageBtn);

            if (_settings.PageCount > 1)
            {
                Border remPageBtn = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(6, 3, 6, 3),
                    Cursor = Cursors.Hand,
                    Tag = "interactive",
                    BorderThickness = new Thickness(1),
                    Background = Brushes.Transparent,
                    BorderBrush = _theme.BorderBrush,
                    ToolTip = "Remove current page"
                };
                remPageBtn.Child = new TextBlock
                {
                    Text = "−",
                    FontSize = 9.5,
                    FontFamily = new FontFamily("Segoe UI Semibold"),
                    Foreground = _theme.TextMutedBrush
                };
                WirePill(remPageBtn, delegate
                {
                    if (_settings.RemovePage(_settings.ActivePage))
                    {
                        _lastRenderedPage = -1;
                        SaveAndRebuild();
                        BuildPageIndicators();
                        ShowToast("Removed page · now on " + _settings.GetPageName(_settings.ActivePage), 1600);
                    }
                });
                EditPagesRow.Children.Add(remPageBtn);
            }

            WidgetKind[] allKinds = (WidgetKind[])Enum.GetValues(typeof(WidgetKind));
            for (int i = 0; i < allKinds.Length; i++)
            {
                WidgetKind k = allKinds[i];
                bool enabled = IsKindEnabled(k);
                Border chip = new Border
                {
                    CornerRadius = new CornerRadius(11),
                    Padding = new Thickness(9, 4, 9, 4),
                    Margin = new Thickness(3, 0, 3, 0),
                    Cursor = Cursors.Hand,
                    Tag = "interactive",
                    BorderThickness = new Thickness(1),
                    Background = enabled ? _theme.AccentDimBrush : Brushes.Transparent,
                    BorderBrush = enabled ? _theme.AccentBrush : _theme.BorderBrush
                };
                TextBlock tb = new TextBlock
                {
                    Text = (enabled ? "✓ " : "+ ") + k.ToString(),
                    FontSize = 10.5,
                    FontFamily = new FontFamily("Segoe UI Semibold"),
                    Foreground = enabled ? _theme.AccentBrush : _theme.TextMutedBrush
                };
                chip.Child = tb;
                WidgetKind captured = k;
                chip.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
                chip.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    ToggleWidgetKind(captured);
                };
                AddWidgetRow.Children.Add(chip);
            }

            string[] presets = AppSettings.GetPresetNames();
            for (int i = 0; i < presets.Length; i++)
            {
                string pName = presets[i];
                bool active = (_settings.ActivePreset == pName);
                Border pBtn = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(8, 3, 8, 3),
                    Margin = new Thickness(2, 0, 2, 0),
                    Cursor = Cursors.Hand,
                    Tag = "interactive",
                    BorderThickness = new Thickness(1),
                    Background = active ? _theme.SurfaceHoverBrush : Brushes.Transparent,
                    BorderBrush = active ? _theme.TextMutedBrush : _theme.BorderBrush
                };
                TextBlock pt = new TextBlock
                {
                    Text = pName,
                    FontSize = 9.5,
                    FontFamily = new FontFamily("Segoe UI Semibold"),
                    Foreground = active ? _theme.TextPrimaryBrush : _theme.TextMutedBrush
                };
                pBtn.Child = pt;
                string capturedName = pName;
                pBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
                pBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    _settings.SetPresetForPage(_settings.ActivePage, capturedName);
                    SaveAndRebuild();
                };
                PresetRow.Children.Add(pBtn);
            }
        }

        private bool IsKindEnabled(WidgetKind kind)
        {
            int curPage = _settings.ActivePage;
            for (int i = 0; i < _settings.Widgets.Count; i++)
                if (_settings.Widgets[i].Page == curPage && _settings.Widgets[i].GetKind() == kind && _settings.Widgets[i].Enabled)
                    return true;
            return false;
        }

        private void ToggleWidgetKind(WidgetKind kind)
        {
            int curPage = _settings.ActivePage;
            WidgetLayoutItem existing = null;
            for (int i = 0; i < _settings.Widgets.Count; i++)
            {
                if (_settings.Widgets[i].Page == curPage && _settings.Widgets[i].GetKind() == kind)
                {
                    existing = _settings.Widgets[i];
                    break;
                }
            }

            if (existing != null)
            {
                existing.Enabled = !existing.Enabled;
            }
            else
            {
                WidgetLayoutItem added = new WidgetLayoutItem
                {
                    Kind = kind.ToString(),
                    Page = curPage,
                    Enabled = true,
                    X = (kind == WidgetKind.Pet) ? 0.05 : 0.30,
                    Y = (kind == WidgetKind.Pet) ? 0.25 : 0.30,
                    W = (kind == WidgetKind.Pet) ? 0.58 : 0.28,
                    H = (kind == WidgetKind.Pet) ? 0.45 : 0.28,
                    FontScale = 1.0,
                    ShowCard = true
                };
                _settings.Widgets.Add(added);
            }
            SaveAndRebuild();
        }

        private void StartDrag(WidgetHost host, Point startPt, bool resize)
        {
            _activeHost = host;
            _isResizing = resize;
            _dragStartPoint = startPt;
            _origX = host.Item.X;
            _origY = host.Item.Y;
            _origW = host.Item.W;
            _origH = host.Item.H;
            WidgetStage.CaptureMouse();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_activeHost != null && WidgetStage.IsMouseCaptured)
            {
                Point p = e.GetPosition(WidgetStage);
                double cw = Math.Max(100, WidgetStage.ActualWidth);
                double ch = Math.Max(100, WidgetStage.ActualHeight);
                double dx = (p.X - _dragStartPoint.X) / cw;
                double dy = (p.Y - _dragStartPoint.Y) / ch;

                if (_isResizing)
                {
                    double nw = Math.Max(0.11, Math.Min(1.0 - _origX, _origW + dx));
                    double nh = Math.Max(0.11, Math.Min(1.0 - _origY, _origH + dy));
                    if (_settings.SnapToGrid)
                    {
                        nw = Math.Max(0.10, Math.Round(nw * 50.0) / 50.0);
                        nh = Math.Max(0.10, Math.Round(nh * 40.0) / 40.0);
                    }
                    _activeHost.Item.W = Math.Min(1.0 - _origX, nw);
                    _activeHost.Item.H = Math.Min(1.0 - _origY, nh);
                }
                else
                {
                    double nx = Math.Max(0.0, Math.Min(1.0 - _activeHost.Item.W, _origX + dx));
                    double ny = Math.Max(0.0, Math.Min(1.0 - _activeHost.Item.H, _origY + dy));
                    if (_settings.SnapToGrid)
                    {
                        nx = Math.Round(nx * 50.0) / 50.0;
                        ny = Math.Round(ny * 40.0) / 40.0;
                    }
                    _activeHost.Item.X = Math.Max(0.0, Math.Min(1.0 - _activeHost.Item.W, nx));
                    _activeHost.Item.Y = Math.Max(0.0, Math.Min(1.0 - _activeHost.Item.H, ny));
                }
                LayoutAllHosts();
            }
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (_activeHost != null)
            {
                _activeHost = null;
                WidgetStage.ReleaseMouseCapture();
                SettingsStore.Save(_settings);
            }
        }

        private void CycleTheme()
        {
            List<ThemePalette> themes = ThemePalette.GetBuiltInThemes();
            int idx = 0;
            for (int i = 0; i < themes.Count; i++)
            {
                if (string.Equals(themes[i].Id, _settings.ThemeId, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }
            ThemePalette next = themes[(idx + 1) % themes.Count];
            _settings.ThemeId = next.Id;
            _settings.AutoNightRed = false;
            SettingsStore.Save(_settings);
            ApplyThemeVisuals();
            ShowToast("Theme: " + next.Name, 1600);
        }

        private void OpenSettings()
        {
            if (_openSettings != null && _openSettings.IsLoaded)
            {
                _openSettings.Activate();
                return;
            }
            _openSettings = new SettingsWindow(_settings, delegate(AppSettings updated)
            {
                _settings = updated;
                _media.FetchLyricsEnabled = _settings.FetchSyncedLyrics;
                _weather.UpdateSettings(_settings);
                PositionOnTargetMonitor();
                SetupSecondaryMonitors();
                ApplyThemeVisuals();
                RebuildWidgets();
                BuildPageIndicators();
                LayoutAllHosts();
            });
            _openSettings.Owner = this;
            _openSettings.Closed += delegate { _openSettings = null; };
            _openSettings.Show();
        }

        private Rect GetHostRect(WidgetKind kind)
        {
            for (int i = 0; i < _hosts.Count; i++)
            {
                if (_hosts[i].Item.GetKind() == kind)
                {
                    double x = Canvas.GetLeft(_hosts[i].Container);
                    double y = Canvas.GetTop(_hosts[i].Container);
                    double w = _hosts[i].Container.Width;
                    double h = _hosts[i].Container.Height;
                    if (!double.IsNaN(x) && !double.IsNaN(y) && !double.IsNaN(w) && !double.IsNaN(h))
                        return new Rect(x, y, w, h);
                }
            }
            return Rect.Empty;
        }

        private Point? OnPetTryNibble(WidgetKind kind)
        {
            try
            {
                for (int i = 0; i < _hosts.Count; i++)
                {
                    WidgetHost h = _hosts[i];
                    if (h.Item.GetKind() != kind) continue;
                    Point relPt;
                    bool ok = false;
                    if (kind == WidgetKind.Music && h.Widget is MusicWidget)
                        ok = ((MusicWidget)h.Widget).PetTryNibbleLyrics(out relPt);
                    else if (kind == WidgetKind.Pomodoro && h.Widget is PomodoroWidget)
                        ok = ((PomodoroWidget)h.Widget).PetTryNibbleStart(out relPt);
                    else if (kind == WidgetKind.Stopwatch && h.Widget is StopwatchWidget)
                        ok = ((StopwatchWidget)h.Widget).PetTryNibbleStart(out relPt);
                    else if (kind == WidgetKind.Weather && h.Widget is WeatherWidget)
                        ok = ((WeatherWidget)h.Widget).PetTryNibbleElement(new Random(), out relPt);
                    else if (kind == WidgetKind.Calendar && h.Widget is CalendarWidget)
                        ok = ((CalendarWidget)h.Widget).PetTryNibbleDay(new Random(), out relPt);
                    else
                        return null;

                    if (!ok) return null;
                    double hx = Canvas.GetLeft(h.Container);
                    double hy = Canvas.GetTop(h.Container);
                    return new Point(hx + relPt.X, hy + relPt.Y);
                }
            }
            catch { }
            return null;
        }

        private void OnPetRealAction(WidgetKind kind)
        {
            try
            {
                if (kind == WidgetKind.Music)
                {
                    _media.TogglePlayPause();
                    return;
                }
                if (kind == WidgetKind.Weather)
                {
                    _weather.RefreshNow();
                    return;
                }
                for (int i = 0; i < _hosts.Count; i++)
                {
                    VesperWidgetBase w = _hosts[i].Widget;
                    if (w.Kind != kind) continue;
                    if (kind == WidgetKind.Clock && w is ClockWidget) { ((ClockWidget)w).PetToggleSeconds(); return; }
                    if (kind == WidgetKind.Pomodoro && w is PomodoroWidget) { ((PomodoroWidget)w).PetToggleStartPause(); return; }
                    if (kind == WidgetKind.Stopwatch && w is StopwatchWidget) { ((StopwatchWidget)w).PetToggleStartPause(); return; }
                    if (kind == WidgetKind.Visualizer && w is VisualizerWidget) { ((VisualizerWidget)w).CycleStyle(); return; }
                    if (kind == WidgetKind.Calendar && w is CalendarWidget) { ((CalendarWidget)w).PetTapToday(); return; }
                }
            }
            catch { }
        }

        private List<RoamPlatform> BuildRoamPlatforms()
        {
            List<RoamPlatform> platforms = new List<RoamPlatform>();
            for (int i = 0; i < _hosts.Count; i++)
            {
                WidgetHost h = _hosts[i];
                if (!h.Item.Enabled) continue;
                double x = Canvas.GetLeft(h.Container);
                double y = Canvas.GetTop(h.Container);
                double w = h.Container.Width;
                double ht = h.Container.Height;
                if (double.IsNaN(x) || double.IsNaN(y) || double.IsNaN(w) || double.IsNaN(ht)) continue;
                bool hasBorder = h.Item.ShowCard && _settings.ShowSubtleBorders;

                // Always expose Music progress bar line as a sit-on-able perch ledge!
                MusicWidget mw = h.Widget as MusicWidget;
                if (mw != null)
                {
                    Rect lineRel;
                    if (mw.PetTryGetProgressLine(out lineRel))
                    {
                        platforms.Add(new RoamPlatform
                        {
                            Kind = WidgetKind.Music,
                            Bounds = new Rect(x + lineRel.Left, y + lineRel.Top, lineRel.Width, 6),
                            HasBorder = hasBorder,
                            IsSubLedge = true,
                            MusicWidget = mw
                        });
                    }
                }

                if (!h.Item.ShowCard) continue;
                platforms.Add(new RoamPlatform
                {
                    Kind = h.Item.GetKind(),
                    Bounds = new Rect(x, y, w, ht),
                    IsPetRoom = (h.Item.GetKind() == WidgetKind.Pet),
                    HasBorder = hasBorder,
                    VisWidget = h.Widget as VisualizerWidget,
                    MusicWidget = mw
                });
            }
            return platforms;
        }

        private DateTime _lastFastTickUtc = DateTime.UtcNow;

        private void OnFastTick(object sender, EventArgs e)
        {
            DateTime nowUtc = DateTime.UtcNow;
            double dt = (nowUtc - _lastFastTickUtc).TotalSeconds;
            _lastFastTickUtc = nowUtc;
            if (dt < 0.008 || dt > 0.1) dt = 0.033;

            for (int i = 0; i < _hosts.Count; i++)
                _hosts[i].Widget.OnFastTick();

            if (_petRoam != null && _petRoam.IsActive)
            {
                // Push live Music widget bounds & border state (even when border is OFF!) so Play ball bounces off card OR screen walls!
                MusicWidget foundMw = null;
                Rect musicRect = Rect.Empty;
                bool musicHasBorder = false;
                for (int i = 0; i < _hosts.Count; i++)
                {
                    if (_hosts[i].Item.Enabled && _hosts[i].Widget is MusicWidget)
                    {
                        foundMw = (MusicWidget)_hosts[i].Widget;
                        musicRect = GetHostRect(WidgetKind.Music);
                        musicHasBorder = _hosts[i].Item.ShowCard && _settings.ShowSubtleBorders;
                        break;
                    }
                }
                _petRoam.UpdateMusicSurface(foundMw, musicRect, musicHasBorder);

                List<RoamPlatform> platforms = BuildRoamPlatforms();
                _petRoam.SetPlatformsSnapshot(platforms);
                _petRoam.Tick(dt, platforms);
            }
        }

        private void OnSecondTick(object sender, EventArgs e)
        {
            for (int i = 0; i < _hosts.Count; i++)
                _hosts[i].Widget.OnSecondTick();

            // Check auto night-red transition
            ThemePalette eff = _settings.GetEffectiveTheme();
            if (eff.Id != _lastEffectiveThemeId)
                ApplyThemeVisuals();

            // Gentle OLED burn-in pixel shift (±5px over time)
            _shiftTick++;
            if (_settings.OledPixelShift && !_editMode && _shiftTick % 45 == 0)
            {
                double ang = _shiftTick * 0.17;
                double ox = Math.Sin(ang) * 5.0;
                double oy = Math.Cos(ang * 0.7) * 4.0;
                ShiftTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(ox, TimeSpan.FromSeconds(4)));
                ShiftTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(oy, TimeSpan.FromSeconds(4)));
            }
            else if ((!_settings.OledPixelShift || _editMode) && (Math.Abs(ShiftTransform.X) > 0.1 || Math.Abs(ShiftTransform.Y) > 0.1))
            {
                ShiftTransform.BeginAnimation(TranslateTransform.XProperty, null);
                ShiftTransform.BeginAnimation(TranslateTransform.YProperty, null);
                ShiftTransform.X = 0;
                ShiftTransform.Y = 0;
            }
        }

        private void OnIdleCheck(object sender, EventArgs e)
        {
            if (_editMode || (_openSettings != null && _openSettings.IsLoaded)) return;
            if ((DateTime.UtcNow - _lastMouseMoveUtc).TotalSeconds > 2.6)
            {
                HideHud();
                Cursor = Cursors.None;
            }
        }

        private void ShowHud()
        {
            if (_hudVisible) return;
            _hudVisible = true;
            HudBar.IsHitTestVisible = true;
            HudBar.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180)));
            if (!_editMode && _settings.PageCount > 1)
            {
                PageDotsBar.IsHitTestVisible = true;
                PageDotsBar.BeginAnimation(OpacityProperty, new DoubleAnimation(0.95, TimeSpan.FromMilliseconds(180)));
            }
        }

        private void HideHud()
        {
            if (!_hudVisible) return;
            _hudVisible = false;
            HudBar.IsHitTestVisible = false;
            HudBar.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(320)));
            PageDotsBar.IsHitTestVisible = false;
            PageDotsBar.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(320)));
        }

        private void ShowToast(string text, int durationMs)
        {
            ToastText.Text = text;
            DoubleAnimation fadeIn = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(200));
            DoubleAnimation fadeOut = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(450));
            fadeOut.BeginTime = TimeSpan.FromMilliseconds(durationMs);
            Storyboard sb = new Storyboard();
            Storyboard.SetTarget(fadeIn, ToastBadge);
            Storyboard.SetTargetProperty(fadeIn, new PropertyPath(OpacityProperty));
            Storyboard.SetTarget(fadeOut, ToastBadge);
            Storyboard.SetTargetProperty(fadeOut, new PropertyPath(OpacityProperty));
            sb.Children.Add(fadeIn);
            sb.Children.Add(fadeOut);
            sb.Begin();
        }

        private void Window_MouseMove(object sender, MouseEventArgs e)
        {
            Point p = e.GetPosition(this);
            if (!_initialMouseCaptured)
            {
                _initialMouseCaptured = true;
                _initialMousePos = p;
                return;
            }

            double moved = Math.Abs(p.X - _initialMousePos.X) + Math.Abs(p.Y - _initialMousePos.Y);
            if (moved < 4) return;

            if (_isScreensaver && _settings.ExitOnMouseMove && !_editMode && _openSettings == null && moved > 18)
            {
                Close();
                return;
            }

            _lastMouseMoveUtc = DateTime.UtcNow;
            Cursor = Cursors.Arrow;
            ShowHud();
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount >= 2)
            {
                if (VesperWidgetBase.IsInteractiveElement(e.OriginalSource as DependencyObject))
                    return;

                if (_editMode)
                    SetEditMode(false);
                else
                    Close();
            }
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (_editMode) SetEditMode(false);
                else Close();
                e.Handled = true;
            }
            else if (e.Key == Key.E && !_editMode && !(Keyboard.FocusedElement is TextBox))
            {
                SetEditMode(true);
                e.Handled = true;
            }
            else if (e.Key == Key.E && _editMode)
            {
                SetEditMode(false);
                e.Handled = true;
            }
            else if (e.Key == Key.T && !(Keyboard.FocusedElement is TextBox))
            {
                CycleTheme();
                e.Handled = true;
            }
            else if (e.Key == Key.S && !(Keyboard.FocusedElement is TextBox))
            {
                OpenSettings();
                e.Handled = true;
            }
            else if (e.Key == Key.Space && !_editMode && !(Keyboard.FocusedElement is TextBox))
            {
                _media.TogglePlayPause();
                e.Handled = true;
            }
            else if ((e.Key == Key.Right || e.Key == Key.PageDown) && !(Keyboard.FocusedElement is TextBox))
            {
                SwitchToPage((_settings.ActivePage + 1) % Math.Max(1, _settings.PageCount));
                e.Handled = true;
            }
            else if ((e.Key == Key.Left || e.Key == Key.PageUp) && !(Keyboard.FocusedElement is TextBox))
            {
                int cnt = Math.Max(1, _settings.PageCount);
                SwitchToPage((_settings.ActivePage - 1 + cnt) % cnt);
                e.Handled = true;
            }
            else if (e.Key >= Key.D1 && e.Key <= Key.D9 && !(Keyboard.FocusedElement is TextBox))
            {
                int target = (int)(e.Key - Key.D1);
                if (target < _settings.PageCount)
                {
                    SwitchToPage(target);
                    e.Handled = true;
                }
            }
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            _fastTimer.Stop();
            _secondTimer.Stop();
            _idleTimer.Stop();
            CloseSecondaryMonitors();
            _audio.Dispose();
            _media.Dispose();
            _weather.Dispose();
            _stats.Dispose();
        }

        private sealed class WidgetHost
        {
            public readonly WidgetLayoutItem Item;
            public readonly VesperWidgetBase Widget;
            public readonly Grid Container;
            public readonly Border Card;
            public readonly Grid EditChrome;
            public readonly Border EditHeaderBg;
            public readonly TextBlock EditTitle;
            public readonly TextBlock CardToggleBtn;
            public readonly TextBlock RemoveBtn;
            public readonly Border ResizeHandle;
            public readonly TextBlock ResizeGlyph;

            public WidgetHost(WidgetLayoutItem item, VesperWidgetBase widget)
            {
                Item = item;
                Widget = widget;

                Container = new Grid();
                Card = new Border { ClipToBounds = true };
                Card.Child = widget;
                Container.Children.Add(Card);

                EditChrome = new Grid { Visibility = Visibility.Collapsed };
                EditHeaderBg = new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Top,
                    Height = 28,
                    Padding = new Thickness(10, 0, 8, 0),
                    CornerRadius = new CornerRadius(12, 12, 0, 0)
                };
                DockPanel dp = new DockPanel { LastChildFill = false };
                EditTitle = new TextBlock
                {
                    FontSize = 9.5,
                    FontFamily = new FontFamily("Segoe UI Semibold"),
                    VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(EditTitle, Dock.Left);
                dp.Children.Add(EditTitle);

                RemoveBtn = new TextBlock
                {
                    Text = "✕",
                    FontSize = 11.5,
                    Cursor = Cursors.Hand,
                    Tag = "interactive",
                    Margin = new Thickness(10, 0, 2, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = "Remove widget"
                };
                DockPanel.SetDock(RemoveBtn, Dock.Right);
                dp.Children.Add(RemoveBtn);

                CardToggleBtn = new TextBlock
                {
                    Text = "◻ Card",
                    FontSize = 9.5,
                    FontFamily = new FontFamily("Segoe UI Semibold"),
                    Cursor = Cursors.Hand,
                    Tag = "interactive",
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = "Toggle card background"
                };
                DockPanel.SetDock(CardToggleBtn, Dock.Right);
                dp.Children.Add(CardToggleBtn);

                EditHeaderBg.Child = dp;
                EditChrome.Children.Add(EditHeaderBg);
                Container.Children.Add(EditChrome);

                ResizeHandle = new Border
                {
                    Width = 26,
                    Height = 26,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Cursor = Cursors.SizeNWSE,
                    Tag = "interactive",
                    Background = Brushes.Transparent,
                    Visibility = Visibility.Collapsed
                };
                ResizeGlyph = new TextBlock
                {
                    Text = "◢",
                    FontSize = 13,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 5, 3)
                };
                ResizeHandle.Child = ResizeGlyph;
                Container.Children.Add(ResizeHandle);
            }
        }
    }
}
