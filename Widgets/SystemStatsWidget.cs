using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Vesper.Models;

namespace Vesper.Widgets
{
    public sealed class SystemStatsWidget : VesperWidgetBase
    {
        private TextBlock _header;
        private TextBlock _uptimeText;
        private Sparkline _spark;
        private StackPanel _barsHost;
        private SystemStatsSnapshot _last = new SystemStatsSnapshot();

        public override WidgetKind Kind { get { return WidgetKind.SystemStats; } }
        public override string DisplayTitle { get { return "System"; } }

        public SystemStatsWidget()
        {
            BuildUi();
        }

        private void BuildUi()
        {
            Grid layout = new Grid { Margin = new Thickness(16, 13, 16, 12) };
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            _header = new TextBlock { Text = "SYSTEM", FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 10 };
            _uptimeText = new TextBlock { Text = "", FontFamily = new FontFamily("Consolas"), FontSize = 9.5, HorizontalAlignment = HorizontalAlignment.Right };
            header.Children.Add(_header);
            header.Children.Add(_uptimeText);
            Grid.SetRow(header, 0);
            layout.Children.Add(header);

            _barsHost = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(_barsHost, 1);
            layout.Children.Add(_barsHost);

            _spark = new Sparkline(this) { Height = 26, Margin = new Thickness(0, 6, 0, 0) };
            Grid.SetRow(_spark, 2);
            layout.Children.Add(_spark);

            Content = layout;
        }

        protected override void ApplyThemeAndSettings()
        {
            _header.Foreground = Theme.AccentBrush;
            _uptimeText.Foreground = Theme.TextMutedBrush;
            Render(_last);
        }

        public override void OnStatsUpdated(SystemStatsSnapshot stats)
        {
            _last = stats ?? new SystemStatsSnapshot();
            Render(_last);
        }

        protected override void OnResized(double width, double height)
        {
            _spark.Visibility = (height > 140 && Settings.StatsShowCpu) ? Visibility.Visible : Visibility.Collapsed;
            Render(_last);
        }

        private void Render(SystemStatsSnapshot s)
        {
            if (s == null) return;
            _uptimeText.Text = string.Format("UP {0}h {1:00}m", (int)s.Uptime.TotalHours, s.Uptime.Minutes);
            _barsHost.Children.Clear();

            if (Settings.StatsShowCpu)
                AddMetricBar("CPU", s.CpuPercent.ToString("0") + "%", s.CpuPercent / 100.0);
            if (Settings.StatsShowRam)
                AddMetricBar("RAM", s.RamUsedGb.ToString("0.0") + "G", s.RamPercent / 100.0);
            if (Settings.StatsShowDisk)
                AddMetricBar("DISK", s.DiskFreeGb.ToString("0") + "G FREE", s.DiskPercent / 100.0);
            if (Settings.StatsShowBattery && s.HasBattery)
                AddMetricBar(s.IsCharging ? "CHG" : "BAT", s.BatteryPercent + "%", s.BatteryPercent / 100.0);
            if (Settings.StatsShowNet)
            {
                Grid row = new Grid { Margin = new Thickness(0, 3, 0, 1) };
                row.Children.Add(new TextBlock { Text = "NET", FontSize = 9.5, FontFamily = new FontFamily("Segoe UI Semibold"), Foreground = Theme.TextMutedBrush });
                row.Children.Add(new TextBlock
                {
                    Text = "↓ " + FormatRate(s.NetDownKbps) + "  ↑ " + FormatRate(s.NetUpKbps),
                    FontSize = 10,
                    FontFamily = new FontFamily("Consolas"),
                    Foreground = Theme.TextPrimaryBrush,
                    HorizontalAlignment = HorizontalAlignment.Right
                });
                _barsHost.Children.Add(row);
            }

            _spark.InvalidateVisual();
        }

        private void AddMetricBar(string label, string valText, double frac)
        {
            frac = Math.Max(0.0, Math.Min(1.0, frac));
            StackPanel sp = new StackPanel { Margin = new Thickness(0, 2.5, 0, 2.5) };
            Grid top = new Grid { Margin = new Thickness(0, 0, 0, 2) };
            top.Children.Add(new TextBlock { Text = label, FontSize = 9.5, FontFamily = new FontFamily("Segoe UI Semibold"), Foreground = Theme.TextMutedBrush });
            top.Children.Add(new TextBlock { Text = valText, FontSize = 10, FontFamily = new FontFamily("Consolas"), Foreground = Theme.TextPrimaryBrush, HorizontalAlignment = HorizontalAlignment.Right });
            sp.Children.Add(top);

            Grid bar = new Grid { Height = 3.5 };
            bar.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = WithAlpha(Theme.TextPrimary, 20) });
            Border fill = new Border
            {
                CornerRadius = new CornerRadius(2),
                Background = Theme.AccentBrush,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                RenderTransformOrigin = new Point(0, 0.5),
                RenderTransform = new ScaleTransform(Math.Max(0.02, frac), 1.0)
            };
            bar.Children.Add(fill);
            sp.Children.Add(bar);
            _barsHost.Children.Add(sp);
        }

        private static string FormatRate(double kbps)
        {
            if (kbps >= 1024) return (kbps / 1024.0).ToString("0.0") + "M";
            return kbps.ToString("0") + "K";
        }

        private sealed class Sparkline : FrameworkElement
        {
            private readonly SystemStatsWidget _owner;
            public Sparkline(SystemStatsWidget owner) { _owner = owner; }

            protected override void OnRender(DrawingContext dc)
            {
                float[] hist = _owner._last.CpuHistory;
                if (hist == null || hist.Length < 2 || ActualWidth < 20 || ActualHeight < 10) return;

                double w = ActualWidth;
                double h = ActualHeight;
                StreamGeometry lineGeo = new StreamGeometry();
                StreamGeometry fillGeo = new StreamGeometry();

                using (StreamGeometryContext lc = lineGeo.Open())
                using (StreamGeometryContext fc = fillGeo.Open())
                {
                    fc.BeginFigure(new Point(0, h), true, true);
                    for (int i = 0; i < hist.Length; i++)
                    {
                        double x = w * i / (hist.Length - 1);
                        double y = h - Math.Max(0.03, Math.Min(1.0, hist[i] / 100.0)) * (h - 2);
                        Point p = new Point(x, y);
                        if (i == 0) lc.BeginFigure(p, false, false);
                        else lc.LineTo(p, true, true);
                        fc.LineTo(p, true, true);
                    }
                    fc.LineTo(new Point(w, h), true, false);
                }
                lineGeo.Freeze();
                fillGeo.Freeze();

                Color c = _owner.Theme.Accent;
                dc.DrawGeometry(new LinearGradientBrush(Color.FromArgb(55, c.R, c.G, c.B), Color.FromArgb(4, c.R, c.G, c.B), 90), null, fillGeo);
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(190, c.R, c.G, c.B)), 1.4), lineGeo);
            }
        }
    }
}
