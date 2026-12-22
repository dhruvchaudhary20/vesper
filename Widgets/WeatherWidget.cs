using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Vesper.Models;
using Vesper.Services;

namespace Vesper.Widgets
{
    public sealed class WeatherWidget : VesperWidgetBase
    {
        private readonly WeatherService _service;
        private TextBlock _cityText;
        private Canvas _iconCanvas;
        private TextBlock _tempText;
        private TextBlock _condText;
        private TextBlock _metaText;
        private Grid _hourlyGrid;
        private WeatherData _lastData = new WeatherData();

        public override WidgetKind Kind { get { return WidgetKind.Weather; } }
        public override string DisplayTitle { get { return "Weather"; } }

        public WeatherWidget(WeatherService service)
        {
            _service = service;
            BuildUi();
        }

        private void BuildUi()
        {
            Grid layout = new Grid { Margin = new Thickness(16, 14, 16, 12) };
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid top = new Grid();
            _cityText = new TextBlock
            {
                Text = "WEATHER",
                FontFamily = new FontFamily("Segoe UI Semibold"),
                FontSize = 10,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            TextBlock refresh = new TextBlock
            {
                Text = "↻",
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Right,
                Cursor = Cursors.Hand,
                Tag = "interactive",
                Opacity = 0.65
            };
            refresh.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            refresh.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; if (_service != null) _service.RefreshNow(); };
            top.Children.Add(_cityText);
            top.Children.Add(refresh);
            Grid.SetRow(top, 0);
            layout.Children.Add(top);

            StackPanel hero = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 2)
            };
            _iconCanvas = new Canvas { Width = 44, Height = 44, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            _tempText = new TextBlock
            {
                Text = "--°",
                FontFamily = new FontFamily("Segoe UI Light"),
                FontSize = 40,
                VerticalAlignment = VerticalAlignment.Center
            };
            hero.Children.Add(_iconCanvas);
            hero.Children.Add(_tempText);
            Grid.SetRow(hero, 1);
            layout.Children.Add(hero);

            StackPanel desc = new StackPanel();
            _condText = new TextBlock
            {
                Text = "Loading...",
                FontFamily = new FontFamily("Segoe UI Semibold"),
                FontSize = 12.5,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _metaText = new TextBlock
            {
                Text = "",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 10.5,
                Margin = new Thickness(0, 1, 0, 0)
            };
            desc.Children.Add(_condText);
            desc.Children.Add(_metaText);
            Grid.SetRow(desc, 2);
            layout.Children.Add(desc);

            _hourlyGrid = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            Grid.SetRow(_hourlyGrid, 3);
            layout.Children.Add(_hourlyGrid);

            Content = layout;
        }

        protected override void ApplyThemeAndSettings()
        {
            _cityText.Foreground = Theme.AccentBrush;
            _tempText.Foreground = Theme.TextPrimaryBrush;
            _condText.Foreground = Theme.TextPrimaryBrush;
            _metaText.Foreground = Theme.TextMutedBrush;
            Grid layout = (Grid)Content;
            Grid top = (Grid)layout.Children[0];
            ((TextBlock)top.Children[1]).Foreground = Theme.TextMutedBrush;
            RenderData(_lastData);
        }

        public override void OnWeatherUpdated(WeatherData data)
        {
            _lastData = data ?? new WeatherData();
            RenderData(_lastData);
        }

        public bool PetTryNibbleElement(Random rng, out Point relCenter)
        {
            relCenter = new Point(0, 0);
            System.Collections.Generic.List<FrameworkElement> candidates = new System.Collections.Generic.List<FrameworkElement>();
            if (_iconCanvas != null) candidates.Add(_iconCanvas);
            if (_tempText != null) candidates.Add(_tempText);
            if (_condText != null) candidates.Add(_condText);
            if (_metaText != null) candidates.Add(_metaText);
            if (_hourlyGrid != null && _hourlyGrid.Visibility == Visibility.Visible)
            {
                for (int i = 0; i < _hourlyGrid.Children.Count; i++)
                {
                    FrameworkElement fe = _hourlyGrid.Children[i] as FrameworkElement;
                    if (fe != null) candidates.Add(fe);
                }
            }
            // Filter intact candidates
            System.Collections.Generic.List<FrameworkElement> intact = new System.Collections.Generic.List<FrameworkElement>();
            for (int i = 0; i < candidates.Count; i++)
                if (candidates[i].IsVisible && candidates[i].Opacity >= 0.85) intact.Add(candidates[i]);
            if (intact.Count == 0) return false;
            FrameworkElement pick = intact[rng != null ? rng.Next(intact.Count) : 0];
            return NibbleElementTemporarily(pick, 18.0, this, out relCenter);
        }

        protected override void OnResized(double width, double height)
        {
            if (width < 40 || height < 40) return;
            _tempText.FontSize = Math.Max(22, Math.Min(54, height * 0.28) * Math.Min(1.2, FontScale));
            _iconCanvas.Width = Math.Max(26, Math.Min(52, height * 0.25));
            _iconCanvas.Height = _iconCanvas.Width;
            _hourlyGrid.Visibility = (height > 180 && width > 190) ? Visibility.Visible : Visibility.Collapsed;
            RenderData(_lastData);
        }

        private void RenderData(WeatherData d)
        {
            if (d == null || !d.HasData)
            {
                _cityText.Text = "WEATHER";
                _tempText.Text = "--°";
                _condText.Text = (d != null && !string.IsNullOrEmpty(d.StatusMessage)) ? d.StatusMessage : "Unavailable";
                _metaText.Text = "";
                _hourlyGrid.Children.Clear();
                DrawWeatherIcon(3, true);
                return;
            }

            bool f = Settings.WeatherUseFahrenheit;
            _cityText.Text = (d.CityName ?? "LOCAL").ToUpperInvariant();
            _tempText.Text = WeatherService.FormatTemp(d.TempC, f);
            _condText.Text = d.Condition;
            _metaText.Text = "H " + WeatherService.FormatTemp(d.HighC, f)
                + "  L " + WeatherService.FormatTemp(d.LowC, f)
                + "  ·  " + d.Humidity + "%";
            DrawWeatherIcon(d.WeatherCode, d.IsDay);

            _hourlyGrid.Children.Clear();
            _hourlyGrid.ColumnDefinitions.Clear();
            int show = Math.Min(5, d.Hourly.Count);
            if (show > 0 && _hourlyGrid.Visibility == Visibility.Visible)
            {
                for (int i = 0; i < show; i++)
                {
                    _hourlyGrid.ColumnDefinitions.Add(new ColumnDefinition());
                    HourlyForecastItem it = d.Hourly[i];
                    StackPanel col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                    col.Children.Add(new TextBlock { Text = it.HourLabel, FontSize = 9, Foreground = Theme.TextMutedBrush, HorizontalAlignment = HorizontalAlignment.Center });
                    col.Children.Add(new TextBlock { Text = WeatherService.FormatTemp(it.TempC, f), FontSize = 11, FontFamily = new FontFamily("Segoe UI Semibold"), Foreground = Theme.TextPrimaryBrush, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) });
                    Grid.SetColumn(col, i);
                    _hourlyGrid.Children.Add(col);
                }
            }
        }

        private void DrawWeatherIcon(int code, bool isDay)
        {
            _iconCanvas.Children.Clear();
            double s = _iconCanvas.Width;
            if (s < 16) s = 40;

            bool isClear = (code == 0 || code == 1);
            bool isRain = (code >= 51 && code <= 67) || (code >= 80 && code <= 82);
            bool isSnow = (code >= 71 && code <= 77) || code == 85 || code == 86;
            bool isStorm = (code >= 95);

            if (isClear && isDay)
            {
                double r = s * 0.24;
                Ellipse sun = new Ellipse { Width = r * 2, Height = r * 2, Fill = WithAlpha(Theme.Accent, 210) };
                Canvas.SetLeft(sun, s / 2 - r);
                Canvas.SetTop(sun, s / 2 - r);
                _iconCanvas.Children.Add(sun);
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4.0;
                    _iconCanvas.Children.Add(new Line
                    {
                        X1 = s / 2 + Math.Cos(a) * (r + s * 0.08),
                        Y1 = s / 2 + Math.Sin(a) * (r + s * 0.08),
                        X2 = s / 2 + Math.Cos(a) * (r + s * 0.17),
                        Y2 = s / 2 + Math.Sin(a) * (r + s * 0.17),
                        Stroke = WithAlpha(Theme.Accent, 185),
                        StrokeThickness = 1.8,
                        StrokeStartLineCap = PenLineCap.Round,
                        StrokeEndLineCap = PenLineCap.Round
                    });
                }
            }
            else if (isClear && !isDay)
            {
                Ellipse moon = new Ellipse { Width = s * 0.48, Height = s * 0.48, Fill = WithAlpha(Theme.TextPrimary, 210) };
                Canvas.SetLeft(moon, s * 0.22);
                Canvas.SetTop(moon, s * 0.24);
                _iconCanvas.Children.Add(moon);
                Ellipse cut = new Ellipse { Width = s * 0.42, Height = s * 0.42, Fill = Theme.SurfaceBrush };
                Canvas.SetLeft(cut, s * 0.36);
                Canvas.SetTop(cut, s * 0.18);
                _iconCanvas.Children.Add(cut);
            }
            else
            {
                // Minimal calm cloud shape
                Ellipse c1 = new Ellipse { Width = s * 0.42, Height = s * 0.34, Fill = WithAlpha(Theme.TextPrimary, 195) };
                Ellipse c2 = new Ellipse { Width = s * 0.34, Height = s * 0.30, Fill = WithAlpha(Theme.TextPrimary, 195) };
                Rectangle baseR = new Rectangle { Width = s * 0.62, Height = s * 0.22, RadiusX = s * 0.1, RadiusY = s * 0.1, Fill = WithAlpha(Theme.TextPrimary, 195) };
                Canvas.SetLeft(c1, s * 0.26); Canvas.SetTop(c1, s * 0.22);
                Canvas.SetLeft(c2, s * 0.15); Canvas.SetTop(c2, s * 0.30);
                Canvas.SetLeft(baseR, s * 0.15); Canvas.SetTop(baseR, s * 0.38);
                _iconCanvas.Children.Add(c1);
                _iconCanvas.Children.Add(c2);
                _iconCanvas.Children.Add(baseR);

                if (isRain || isStorm)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        double dx = s * (0.28 + i * 0.18);
                        _iconCanvas.Children.Add(new Line
                        {
                            X1 = dx, Y1 = s * 0.66, X2 = dx - s * 0.05, Y2 = s * 0.80,
                            Stroke = Theme.AccentBrush, StrokeThickness = 1.8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
                        });
                    }
                }
                else if (isSnow)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        Ellipse f = new Ellipse { Width = 3.5, Height = 3.5, Fill = Theme.AccentBrush };
                        Canvas.SetLeft(f, s * (0.26 + i * 0.19));
                        Canvas.SetTop(f, s * (0.69 + (i % 2) * 0.07));
                        _iconCanvas.Children.Add(f);
                    }
                }
            }
        }
    }
}
