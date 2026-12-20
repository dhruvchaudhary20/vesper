using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Vesper.Models;
using Vesper.Services;

namespace Vesper.Views
{
    public partial class SettingsWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly Action<AppSettings> _onApplied;
        private readonly WeatherService _weatherHelper;
        private bool _uiReady;
        private readonly Dictionary<string, FrameworkElement> _pages = new Dictionary<string, FrameworkElement>();
        private readonly List<Border> _navButtons = new List<Border>();
        private string _activePage = "Layout";

        public SettingsWindow(AppSettings settings, Action<AppSettings> onApplied)
        {
            InitializeComponent();
            _settings = settings ?? new AppSettings();
            _onApplied = onApplied;
            _weatherHelper = new WeatherService(_settings);

            _pages["Layout"] = PageLayout;
            _pages["Themes"] = PageThemes;
            _pages["Clock"] = PageClock;
            _pages["Media"] = PageMedia;
            _pages["Widgets"] = PageWidgets;
            _pages["Screensaver"] = PageScreensaver;

            ApplyDynamicPalette();
            BuildNav();
            PopulateControls();
            _uiReady = true;
            UpdateSliderLabels();
            SelectPage("Layout");
            Loaded += delegate { Activate(); };
        }

        private void ApplyDynamicPalette()
        {
            ThemePalette t = _settings.GetEffectiveTheme();
            Resources["ThemeBg"] = new SolidColorBrush(t.Background);
            Resources["ThemeRail"] = new SolidColorBrush(Darken(t.Background, 0.25));
            Resources["ThemeSurface"] = new SolidColorBrush(t.Surface);
            Resources["ThemeSurfaceAlt"] = new SolidColorBrush(t.SurfaceHover);
            Resources["ThemeBorder"] = new SolidColorBrush(t.Border);
            Resources["ThemeText"] = new SolidColorBrush(t.TextPrimary);
            Resources["ThemeMuted"] = new SolidColorBrush(t.TextMuted);
            Resources["ThemeAccent"] = new SolidColorBrush(t.Accent);
            Resources["ThemeAccentDim"] = new SolidColorBrush(t.AccentDim);
        }

        private static Color Darken(Color c, double amt)
        {
            double k = 1.0 - amt;
            return Color.FromRgb((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k));
        }

        private void BuildNav()
        {
            NavStack.Children.Clear();
            _navButtons.Clear();

            string[][] items = new string[][]
            {
                new string[] { "Layout", "Layout & Widgets" },
                new string[] { "Themes", "Themes & UI" },
                new string[] { "Clock", "Clock" },
                new string[] { "Media", "Music & Visualizer" },
                new string[] { "Widgets", "Pomodoro & Weather" },
                new string[] { "Screensaver", "Screensaver" }
            };

            for (int i = 0; i < items.Length; i++)
            {
                string key = items[i][0];
                string label = items[i][1];
                Border b = new Border
                {
                    Tag = key,
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(12, 9, 12, 9),
                    Margin = new Thickness(0, 0, 0, 4),
                    Cursor = Cursors.Hand,
                    BorderThickness = new Thickness(1)
                };
                TextBlock tb = new TextBlock
                {
                    Text = label,
                    FontSize = 12,
                    FontFamily = new FontFamily("Segoe UI Semibold")
                };
                b.Child = tb;
                string captured = key;
                b.MouseLeftButtonUp += delegate { SelectPage(captured); };
                _navButtons.Add(b);
                NavStack.Children.Add(b);
            }
        }

        private void SelectPage(string key)
        {
            _activePage = key;
            ThemePalette t = _settings.GetEffectiveTheme();
            foreach (KeyValuePair<string, FrameworkElement> kv in _pages)
                kv.Value.Visibility = (kv.Key == key) ? Visibility.Visible : Visibility.Collapsed;

            for (int i = 0; i < _navButtons.Count; i++)
            {
                Border b = _navButtons[i];
                TextBlock tb = (TextBlock)b.Child;
                bool active = ((string)b.Tag == key);
                b.Background = active ? t.AccentDimBrush : Brushes.Transparent;
                b.BorderBrush = active ? new SolidColorBrush(Color.FromArgb(120, t.Accent.R, t.Accent.G, t.Accent.B)) : Brushes.Transparent;
                tb.Foreground = active ? t.TextPrimaryBrush : t.TextMutedBrush;
            }
        }

        private void PopulateControls()
        {
            BuildPresetsAndWidgetRows();
            BuildThemeCards();
            BuildAccentSwatches();

            ChkCustomAccent.IsChecked = _settings.UseCustomAccent;
            TxtAccentHex.Text = _settings.CustomAccentHex ?? "#C49B63";

            string[] fonts = new string[] { "Segoe UI", "Segoe UI Light", "Bahnschrift", "Calibri", "Consolas", "Georgia" };
            CmbFont.ItemsSource = fonts;
            CmbFont.SelectedItem = string.IsNullOrEmpty(_settings.FontFamilyName) ? "Segoe UI" : _settings.FontFamilyName;

            CmbBgStyle.ItemsSource = Enum.GetNames(typeof(BackgroundStyle));
            CmbBgStyle.SelectedItem = string.IsNullOrEmpty(_settings.BackgroundStyleName) ? "SoftVignette" : _settings.BackgroundStyleName;

            SldCardOpacity.Value = _settings.CardOpacity;
            SldRadius.Value = _settings.CardCornerRadius;
            SldSpacing.Value = _settings.WidgetSpacing;
            SldDim.Value = _settings.DimOpacity;
            ChkBorders.IsChecked = _settings.ShowSubtleBorders;
            ChkOledShift.IsChecked = _settings.OledPixelShift;

            ChkAutoNight.IsChecked = _settings.AutoNightRed;
            TxtNightStart.Text = _settings.NightStartHour.ToString();
            TxtNightEnd.Text = _settings.NightEndHour.ToString();
            ChkSnapGrid.IsChecked = _settings.SnapToGrid;
            ChkDimOthers.IsChecked = _settings.MultiMonitorDimOthers;
            ChkExitMouse.IsChecked = _settings.ExitOnMouseMove;

            CmbClockStyle.ItemsSource = Enum.GetNames(typeof(ClockStyle));
            CmbClockStyle.SelectedItem = _settings.ClockStyleName;
            Chk24Hour.IsChecked = _settings.Use24Hour;
            ChkShowSeconds.IsChecked = _settings.ShowSeconds;
            ChkShowDate.IsChecked = _settings.ShowDate;
            TxtWorld1Label.Text = _settings.WorldCity1Label;
            TxtWorld2Label.Text = _settings.WorldCity2Label;

            List<string> tzIds = new List<string>();
            foreach (TimeZoneInfo tz in TimeZoneInfo.GetSystemTimeZones())
                tzIds.Add(tz.Id);
            CmbWorld1Tz.ItemsSource = tzIds;
            CmbWorld2Tz.ItemsSource = tzIds;
            CmbWorld1Tz.SelectedItem = _settings.WorldCity1TzId;
            CmbWorld2Tz.SelectedItem = _settings.WorldCity2TzId;

            ChkAlbumArt.IsChecked = _settings.ShowAlbumArt;
            SldArtDim.Value = _settings.AlbumArtDim;
            SldArtMatch.Value = _settings.AlbumArtThemeMatch;
            SldArtLuma.Value = _settings.AlbumArtMaxLuminance;
            ChkAlbumGlow.IsChecked = _settings.SubtleAlbumGlow;
            ChkFetchLyrics.IsChecked = _settings.FetchSyncedLyrics;
            ChkShowLyrics.IsChecked = _settings.ShowLyrics;

            CmbVisStyle.ItemsSource = Enum.GetNames(typeof(VisualizerStyle));
            CmbVisStyle.SelectedItem = _settings.VisualizerStyleName;
            CmbVisColor.ItemsSource = Enum.GetNames(typeof(VisualizerColorMode));
            CmbVisColor.SelectedItem = _settings.VisualizerColorModeName;
            SldVisSens.Value = _settings.VisualizerSensitivity;
            SldVisSmooth.Value = _settings.VisualizerSmoothing;
            SldVisBars.Value = _settings.VisualizerBarCount;
            SldVisWidth.Value = _settings.VisualizerBarWidth;
            SldVisGlow.Value = _settings.VisualizerGlow;
            ChkVisAutoGain.IsChecked = _settings.VisualizerAutoGain;
            ChkVisIdle.IsChecked = _settings.VisualizerIdleBreathe;
            ChkVisMirror.IsChecked = _settings.VisualizerMirror;

            TxtPomoFocus.Text = _settings.PomodoroFocusMin.ToString();
            TxtPomoShort.Text = _settings.PomodoroShortBreakMin.ToString();
            TxtPomoLong.Text = _settings.PomodoroLongBreakMin.ToString();
            ChkPomoChime.IsChecked = _settings.PomodoroPlayChime;

            LblSelectedCity.Text = _settings.WeatherHasCoords
                ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "Current: {0} ({1:F4}, {2:F4})", _settings.WeatherCity, _settings.WeatherLat, _settings.WeatherLon)
                : "Current: Auto-detect (GPS / Wi-Fi, fallback IP)";
            TxtCityLabel.Text = _settings.WeatherCity ?? "";
            ChkWeatherF.IsChecked = _settings.WeatherUseFahrenheit;

            ChkStatCpu.IsChecked = _settings.StatsShowCpu;
            ChkStatRam.IsChecked = _settings.StatsShowRam;
            ChkStatDisk.IsChecked = _settings.StatsShowDisk;
            ChkStatNet.IsChecked = _settings.StatsShowNet;
            ChkStatBat.IsChecked = _settings.StatsShowBattery;

            string curScr = ScreensaverHelper.GetCurrentWindowsScreensaver();
            LblCurrentScr.Text = "Current Windows screensaver: " + (string.IsNullOrEmpty(curScr) ? "(None)" : curScr);
        }

        private void BuildAccentSwatches()
        {
            AccentSwatchesPanel.Children.Clear();
            string[] mutedHexes = new string[]
            {
                "#C49B63", "#B85C52", "#7E9BB5", "#82A68E", "#9E8CB8", "#B58E7A", "#8A9E6B", "#A3A3A3"
            };
            for (int i = 0; i < mutedHexes.Length; i++)
            {
                string hx = mutedHexes[i];
                Color c = ThemePalette.FromHex(hx);
                bool sel = _settings.UseCustomAccent && string.Equals(_settings.CustomAccentHex, hx, StringComparison.OrdinalIgnoreCase);
                Border sw = new Border
                {
                    Width = 24,
                    Height = 24,
                    CornerRadius = new CornerRadius(12),
                    Background = new SolidColorBrush(c),
                    BorderBrush = sel ? new SolidColorBrush(Color.FromRgb(235, 232, 226)) : new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)),
                    BorderThickness = new Thickness(sel ? 2 : 1),
                    Margin = new Thickness(0, 0, 8, 4),
                    Cursor = Cursors.Hand,
                    ToolTip = hx
                };
                string captured = hx;
                sw.MouseLeftButtonUp += delegate
                {
                    _settings.UseCustomAccent = true;
                    _settings.CustomAccentHex = captured;
                    ChkCustomAccent.IsChecked = true;
                    TxtAccentHex.Text = captured;
                    ApplyDynamicPalette();
                    BuildAccentSwatches();
                    SelectPage(_activePage);
                };
                AccentSwatchesPanel.Children.Add(sw);
            }
        }

        private void OnThemeControlChanged(object sender, RoutedEventArgs e)
        {
            if (!_uiReady) return;
            _settings.UseCustomAccent = ChkCustomAccent.IsChecked == true;
            _settings.CustomAccentHex = TxtAccentHex.Text.Trim();
            ApplyDynamicPalette();
            BuildAccentSwatches();
            SelectPage(_activePage);
        }

        private void TxtAccentHex_LostFocus(object sender, RoutedEventArgs e)
        {
            if (!_uiReady) return;
            _settings.CustomAccentHex = TxtAccentHex.Text.Trim();
            ApplyDynamicPalette();
            BuildAccentSwatches();
            SelectPage(_activePage);
        }

        private void BuildPresetsAndWidgetRows()
        {
            ThemePalette t = _settings.GetEffectiveTheme();
            PresetButtonsPanel.Children.Clear();
            string[] presets = AppSettings.GetPresetNames();
            for (int i = 0; i < presets.Length; i++)
            {
                string name = presets[i];
                bool active = (_settings.ActivePreset == name);
                Button b = new Button
                {
                    Content = name,
                    Margin = new Thickness(0, 0, 6, 6),
                    Style = active ? (Style)FindResource("AccentBtn") : (Style)FindResource("DarkBtn")
                };
                string captured = name;
                b.Click += delegate
                {
                    _settings.ActivePreset = captured;
                    _settings.Widgets = AppSettings.CreatePreset(captured);
                    BuildPresetsAndWidgetRows();
                };
                PresetButtonsPanel.Children.Add(b);
            }

            WidgetRowsPanel.Children.Clear();
            WidgetKind[] all = (WidgetKind[])Enum.GetValues(typeof(WidgetKind));
            Style compactStyle = (Style)FindResource("CompactSwitch");

            for (int i = 0; i < all.Length; i++)
            {
                WidgetKind kind = all[i];
                WidgetLayoutItem item = FindOrCreateItem(kind);

                Border row = new Border
                {
                    Background = t.SurfaceHoverBrush,
                    BorderBrush = t.BorderBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(12, 8, 12, 8),
                    Margin = new Thickness(0, 0, 0, 7)
                };

                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(136) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                CheckBox chkEn = new CheckBox
                {
                    Content = kind.ToString(),
                    IsChecked = item.Enabled,
                    Style = compactStyle,
                    FontFamily = new FontFamily("Segoe UI Semibold"),
                    VerticalAlignment = VerticalAlignment.Center
                };
                chkEn.Checked += delegate { item.Enabled = true; };
                chkEn.Unchecked += delegate { item.Enabled = false; };
                Grid.SetColumn(chkEn, 0);
                g.Children.Add(chkEn);

                CheckBox chkCard = new CheckBox
                {
                    Content = "Card",
                    IsChecked = item.ShowCard,
                    Style = compactStyle,
                    Foreground = t.TextMutedBrush,
                    VerticalAlignment = VerticalAlignment.Center
                };
                chkCard.Checked += delegate { item.ShowCard = true; };
                chkCard.Unchecked += delegate { item.ShowCard = false; };
                Grid.SetColumn(chkCard, 1);
                g.Children.Add(chkCard);

                g.Children.Add(MakeCompactSlider("W", 0.12, 0.96, item.W, 2, delegate(double v) { item.W = v; }));
                g.Children.Add(MakeCompactSlider("H", 0.12, 0.94, item.H, 3, delegate(double v) { item.H = v; }));
                g.Children.Add(MakeCompactSlider("Text", 0.6, 1.6, item.FontScale, 4, delegate(double v) { item.FontScale = v; }));

                row.Child = g;
                WidgetRowsPanel.Children.Add(row);
            }
        }

        private StackPanel MakeCompactSlider(string label, double min, double max, double val, int col, Action<double> onChanged)
        {
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            TextBlock tb = new TextBlock { Text = label, FontSize = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
            sp.Children.Add(tb);
            Slider s = new Slider { Minimum = min, Maximum = max, Value = Math.Max(min, Math.Min(max, val)), Width = 68, VerticalAlignment = VerticalAlignment.Center };
            s.ValueChanged += delegate { onChanged(s.Value); };
            sp.Children.Add(s);
            Grid.SetColumn(sp, col);
            return sp;
        }

        private WidgetLayoutItem FindOrCreateItem(WidgetKind kind)
        {
            for (int i = 0; i < _settings.Widgets.Count; i++)
                if (_settings.Widgets[i].GetKind() == kind)
                    return _settings.Widgets[i];

            WidgetLayoutItem created = new WidgetLayoutItem
            {
                Kind = kind.ToString(),
                Enabled = false,
                X = 0.25,
                Y = 0.25,
                W = 0.30,
                H = 0.30,
                FontScale = 1.0,
                ShowCard = true
            };
            _settings.Widgets.Add(created);
            return created;
        }

        private void BuildThemeCards()
        {
            ThemeCardsPanel.Children.Clear();
            List<ThemePalette> themes = ThemePalette.GetBuiltInThemes();
            for (int i = 0; i < themes.Count; i++)
            {
                ThemePalette t = themes[i];
                bool selected = string.Equals(_settings.ThemeId, t.Id, StringComparison.OrdinalIgnoreCase);

                Border card = new Border
                {
                    Background = t.SurfaceBrush,
                    BorderBrush = selected ? t.AccentBrush : t.BorderBrush,
                    BorderThickness = new Thickness(selected ? 2 : 1),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(14, 13, 14, 13),
                    Margin = new Thickness(0, 0, 10, 10),
                    Cursor = Cursors.Hand
                };

                StackPanel sp = new StackPanel();
                StackPanel dots = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 9) };
                dots.Children.Add(new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = t.TextPrimaryBrush, Margin = new Thickness(0, 0, 6, 0) });
                dots.Children.Add(new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = t.AccentBrush, Margin = new Thickness(0, 0, 6, 0) });
                dots.Children.Add(new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = t.BgBrush, BorderBrush = t.BorderBrush, BorderThickness = new Thickness(1) });
                sp.Children.Add(dots);

                sp.Children.Add(new TextBlock
                {
                    Text = t.Name,
                    FontSize = 12.5,
                    FontFamily = new FontFamily("Segoe UI Semibold"),
                    Foreground = t.TextPrimaryBrush
                });
                sp.Children.Add(new TextBlock
                {
                    Text = selected ? "Active" : "Apply",
                    FontSize = 10,
                    Foreground = selected ? t.AccentBrush : t.TextMutedBrush,
                    Margin = new Thickness(0, 2, 0, 0)
                });
                card.Child = sp;

                string capturedId = t.Id;
                card.MouseLeftButtonUp += delegate
                {
                    _settings.ThemeId = capturedId;
                    ApplyDynamicPalette();
                    BuildThemeCards();
                    BuildPresetsAndWidgetRows();
                    SelectPage(_activePage);
                };
                ThemeCardsPanel.Children.Add(card);
            }
        }

        private void AnySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_uiReady) return;
            UpdateSliderLabels();
        }

        private void UpdateSliderLabels()
        {
            LblCardOpacity.Text = Math.Round(SldCardOpacity.Value * 100) + "%";
            LblRadius.Text = Math.Round(SldRadius.Value).ToString();
            LblSpacing.Text = Math.Round(SldSpacing.Value) + "px";
            LblDim.Text = Math.Round(SldDim.Value * 100) + "%";
            LblArtDim.Text = Math.Round(SldArtDim.Value * 100) + "%";
            LblArtMatch.Text = Math.Round(SldArtMatch.Value * 100) + "%";
            LblArtLuma.Text = Math.Round(SldArtLuma.Value * 100) + "%";
            LblVisSens.Text = SldVisSens.Value.ToString("0.0");
            LblVisSmooth.Text = SldVisSmooth.Value.ToString("0.00");
            LblVisBars.Text = Math.Round(SldVisBars.Value).ToString();
            LblVisWidth.Text = Math.Round(SldVisWidth.Value * 100) + "%";
            LblVisGlow.Text = Math.Round(SldVisGlow.Value * 100) + "%";
        }

        private void ApplyFormToSettings()
        {
            _settings.UseCustomAccent = ChkCustomAccent.IsChecked == true;
            _settings.CustomAccentHex = TxtAccentHex.Text.Trim();
            if (CmbFont.SelectedItem != null) _settings.FontFamilyName = CmbFont.SelectedItem.ToString();
            if (CmbBgStyle.SelectedItem != null) _settings.BackgroundStyleName = CmbBgStyle.SelectedItem.ToString();
            _settings.CardOpacity = SldCardOpacity.Value;
            _settings.CardCornerRadius = SldRadius.Value;
            _settings.WidgetSpacing = SldSpacing.Value;
            _settings.DimOpacity = SldDim.Value;
            _settings.ShowSubtleBorders = ChkBorders.IsChecked == true;
            _settings.OledPixelShift = ChkOledShift.IsChecked == true;

            _settings.AutoNightRed = ChkAutoNight.IsChecked == true;
            _settings.NightStartHour = ParseClamped(TxtNightStart.Text, 22, 0, 23);
            _settings.NightEndHour = ParseClamped(TxtNightEnd.Text, 7, 0, 23);
            _settings.SnapToGrid = ChkSnapGrid.IsChecked == true;
            _settings.MultiMonitorDimOthers = ChkDimOthers.IsChecked == true;
            _settings.ExitOnMouseMove = ChkExitMouse.IsChecked == true;

            if (CmbClockStyle.SelectedItem != null) _settings.ClockStyleName = CmbClockStyle.SelectedItem.ToString();
            _settings.Use24Hour = Chk24Hour.IsChecked == true;
            _settings.ShowSeconds = ChkShowSeconds.IsChecked == true;
            _settings.ShowDate = ChkShowDate.IsChecked == true;
            _settings.WorldCity1Label = TxtWorld1Label.Text.Trim();
            _settings.WorldCity2Label = TxtWorld2Label.Text.Trim();
            if (CmbWorld1Tz.SelectedItem != null) _settings.WorldCity1TzId = CmbWorld1Tz.SelectedItem.ToString();
            if (CmbWorld2Tz.SelectedItem != null) _settings.WorldCity2TzId = CmbWorld2Tz.SelectedItem.ToString();

            _settings.ShowAlbumArt = ChkAlbumArt.IsChecked == true;
            _settings.AlbumArtDim = SldArtDim.Value;
            _settings.AlbumArtThemeMatch = SldArtMatch.Value;
            _settings.AlbumArtMaxLuminance = SldArtLuma.Value;
            _settings.SubtleAlbumGlow = ChkAlbumGlow.IsChecked == true;
            _settings.FetchSyncedLyrics = ChkFetchLyrics.IsChecked == true;
            _settings.ShowLyrics = ChkShowLyrics.IsChecked == true;

            if (CmbVisStyle.SelectedItem != null) _settings.VisualizerStyleName = CmbVisStyle.SelectedItem.ToString();
            if (CmbVisColor.SelectedItem != null) _settings.VisualizerColorModeName = CmbVisColor.SelectedItem.ToString();
            _settings.VisualizerSensitivity = SldVisSens.Value;
            _settings.VisualizerSmoothing = SldVisSmooth.Value;
            _settings.VisualizerBarCount = (int)Math.Round(SldVisBars.Value);
            _settings.VisualizerBarWidth = SldVisWidth.Value;
            _settings.VisualizerGlow = SldVisGlow.Value;
            _settings.VisualizerAutoGain = ChkVisAutoGain.IsChecked == true;
            _settings.VisualizerIdleBreathe = ChkVisIdle.IsChecked == true;
            _settings.VisualizerMirror = ChkVisMirror.IsChecked == true;

            _settings.PomodoroFocusMin = ParseClamped(TxtPomoFocus.Text, 25, 1, 180);
            _settings.PomodoroShortBreakMin = ParseClamped(TxtPomoShort.Text, 5, 1, 60);
            _settings.PomodoroLongBreakMin = ParseClamped(TxtPomoLong.Text, 15, 1, 90);
            _settings.PomodoroPlayChime = ChkPomoChime.IsChecked == true;

            _settings.WeatherUseFahrenheit = ChkWeatherF.IsChecked == true;
            if (_settings.WeatherHasCoords && !string.IsNullOrWhiteSpace(TxtCityLabel.Text))
                _settings.WeatherCity = TxtCityLabel.Text.Trim();

            _settings.StatsShowCpu = ChkStatCpu.IsChecked == true;
            _settings.StatsShowRam = ChkStatRam.IsChecked == true;
            _settings.StatsShowDisk = ChkStatDisk.IsChecked == true;
            _settings.StatsShowNet = ChkStatNet.IsChecked == true;
            _settings.StatsShowBattery = ChkStatBat.IsChecked == true;

            SettingsStore.Save(_settings);
        }

        private static int ParseClamped(string s, int fallback, int min, int max)
        {
            int v;
            if (!int.TryParse((s ?? "").Trim(), out v)) return fallback;
            return Math.Max(min, Math.Min(max, v));
        }

        private void TxtCityQuery_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                BtnCitySearch_Click(sender, e);
            }
        }

        private async void BtnCitySearch_Click(object sender, RoutedEventArgs e)
        {
            BtnCitySearch.IsEnabled = false;
            LblSelectedCity.Text = "Searching villages, towns, PIN codes & places...";
            try
            {
                List<CitySearchResult> list = await _weatherHelper.SearchCitiesAsync(TxtCityQuery.Text);
                CityResultsPanel.Children.Clear();
                ThemePalette t = _settings.GetEffectiveTheme();
                for (int i = 0; i < list.Count; i++)
                {
                    CitySearchResult c = list[i];
                    Border row = new Border
                    {
                        Background = t.SurfaceHoverBrush,
                        BorderBrush = t.BorderBrush,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(9),
                        Padding = new Thickness(12, 8, 12, 8),
                        Margin = new Thickness(0, 0, 0, 5),
                        Cursor = Cursors.Hand
                    };

                    DockPanel dp = new DockPanel();
                    if (!string.IsNullOrEmpty(c.Source))
                    {
                        TextBlock badge = new TextBlock
                        {
                            Text = c.Source.ToUpperInvariant(),
                            FontSize = 9,
                            FontFamily = new FontFamily("Segoe UI Semibold"),
                            Foreground = t.AccentBrush,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(10, 0, 0, 0),
                            Opacity = 0.85
                        };
                        DockPanel.SetDock(badge, Dock.Right);
                        dp.Children.Add(badge);
                    }

                    StackPanel text = new StackPanel();
                    text.Children.Add(new TextBlock
                    {
                        Text = c.Name,
                        FontSize = 12.5,
                        FontFamily = new FontFamily("Segoe UI Semibold"),
                        Foreground = t.TextPrimaryBrush
                    });
                    string sub = c.Subtitle;
                    if (!string.IsNullOrEmpty(sub))
                    {
                        text.Children.Add(new TextBlock
                        {
                            Text = sub,
                            FontSize = 10.5,
                            Foreground = t.TextMutedBrush,
                            TextTrimming = TextTrimming.CharacterEllipsis,
                            Margin = new Thickness(0, 1, 0, 0)
                        });
                    }
                    dp.Children.Add(text);
                    row.Child = dp;

                    CitySearchResult captured = c;
                    row.MouseEnter += delegate { row.BorderBrush = t.AccentBrush; };
                    row.MouseLeave += delegate { row.BorderBrush = t.BorderBrush; };
                    row.MouseLeftButtonUp += delegate
                    {
                        _settings.WeatherCity = captured.Name;
                        _settings.WeatherLat = captured.Latitude;
                        _settings.WeatherLon = captured.Longitude;
                        _settings.WeatherHasCoords = true;
                        TxtCityLabel.Text = captured.Name;
                        LblSelectedCity.Text = "Selected: " + captured.DisplayName;
                        CityResultsPanel.Children.Clear();
                    };
                    CityResultsPanel.Children.Add(row);
                }
                if (list.Count == 0)
                    LblSelectedCity.Text = "No match — try adding state/district or pasting lat, lon.";
                else
                    LblSelectedCity.Text = list.Count + " location match" + (list.Count == 1 ? "" : "es") + " found — click one to select:";
            }
            finally
            {
                BtnCitySearch.IsEnabled = true;
            }
        }

        private async void BtnDetectGps_Click(object sender, RoutedEventArgs e)
        {
            BtnDetectGps.IsEnabled = false;
            LblSelectedCity.Text = "Checking Windows Location Services (GPS / Wi-Fi)...";
            try
            {
                CitySearchResult loc = await _weatherHelper.TryDetectDeviceLocationAsync(4500);
                if (loc != null)
                {
                    _settings.WeatherCity = loc.Name;
                    _settings.WeatherLat = loc.Latitude;
                    _settings.WeatherLon = loc.Longitude;
                    _settings.WeatherHasCoords = true;
                    TxtCityLabel.Text = loc.Name;
                    LblSelectedCity.Text = "Detected: " + loc.DisplayName;
                    CityResultsPanel.Children.Clear();
                }
                else
                {
                    LblSelectedCity.Text = "Windows Location unavailable — enable it in Windows Privacy Settings or search your village/PIN above.";
                }
            }
            finally
            {
                BtnDetectGps.IsEnabled = true;
            }
        }

        private void BtnCityAuto_Click(object sender, RoutedEventArgs e)
        {
            _settings.WeatherCity = "";
            _settings.WeatherHasCoords = false;
            TxtCityLabel.Text = "";
            LblSelectedCity.Text = "Current: Auto-detect (GPS / Wi-Fi, fallback IP)";
            CityResultsPanel.Children.Clear();
        }

        private void BtnInstallScr_Click(object sender, RoutedEventArgs e)
        {
            ApplyFormToSettings();
            int mins = ParseClamped(TxtScrTimeout.Text, 5, 1, 120);
            string msg;
            bool ok = ScreensaverHelper.SetAsWindowsScreensaver(mins * 60, out msg);
            LblScrStatus.Foreground = ok
                ? new SolidColorBrush(Color.FromRgb(130, 166, 142))
                : new SolidColorBrush(Color.FromRgb(200, 110, 100));
            LblScrStatus.Text = msg;
            LblCurrentScr.Text = "Current Windows screensaver: " + ScreensaverHelper.GetCurrentWindowsScreensaver();
        }

        private void BtnOpenScrDlg_Click(object sender, RoutedEventArgs e)
        {
            ScreensaverHelper.OpenWindowsScreensaverDialog();
        }

        private void BtnLaunchNow_Click(object sender, RoutedEventArgs e)
        {
            ApplyFormToSettings();
            if (_onApplied != null)
            {
                _onApplied(_settings);
                Close();
            }
            else
            {
                MainWindow mw = new MainWindow(_settings, false);
                mw.Show();
                Close();
            }
        }

        private void BtnSaveClose_Click(object sender, RoutedEventArgs e)
        {
            ApplyFormToSettings();
            if (_onApplied != null) _onApplied(_settings);
            Close();
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            _weatherHelper.Dispose();
        }
    }
}
