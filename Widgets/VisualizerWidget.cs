using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Vesper.Models;
using Vesper.Services;

namespace Vesper.Widgets
{
    public sealed class VisualizerWidget : VesperWidgetBase
    {
        private readonly AudioVisualizerService _audio;
        private readonly Action _saveSettingsCallback;
        private readonly VisCanvas _canvas;
        private readonly TextBlock _stylePillText;
        private readonly Border _stylePill;
        private Color _albumColor;
        private bool _hasAlbumColor;

        private float[] _bands = new float[44];
        private float[] _peaks = new float[44];
        private float _level;
        private double _phase;

        public override WidgetKind Kind { get { return WidgetKind.Visualizer; } }
        public override string DisplayTitle { get { return "Visualizer"; } }

        public VisualizerWidget(AudioVisualizerService audio, Action saveSettingsCallback)
        {
            _audio = audio;
            _saveSettingsCallback = saveSettingsCallback;

            Grid root = new Grid();
            _canvas = new VisCanvas(this);
            root.Children.Add(_canvas);

            _stylePill = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 10, 12, 0),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(9, 3, 9, 3),
                Cursor = Cursors.Hand,
                Tag = "interactive",
                BorderThickness = new Thickness(1),
                Opacity = 0.72
            };
            _stylePillText = new TextBlock
            {
                FontSize = 9.5,
                FontFamily = new FontFamily("Segoe UI Semibold")
            };
            _stylePill.Child = _stylePillText;
            _stylePill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            _stylePill.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                CycleStyle();
            };
            _stylePill.MouseEnter += delegate { _stylePill.Opacity = 1.0; };
            _stylePill.MouseLeave += delegate { _stylePill.Opacity = 0.72; };
            root.Children.Add(_stylePill);

            Content = root;
        }

        public void CycleStyle()
        {
            VisualizerStyle[] all = (VisualizerStyle[])Enum.GetValues(typeof(VisualizerStyle));
            VisualizerStyle cur = Settings.GetVisualizerStyle();
            int idx = Array.IndexOf(all, cur);
            VisualizerStyle next = all[(idx + 1) % all.Length];
            Settings.VisualizerStyleName = next.ToString();
            ApplyThemeAndSettings();
            if (_saveSettingsCallback != null) _saveSettingsCallback();
        }

        public void GetPetSurfaceSnapshot(out VisualizerStyle style, out float[] bands, out float level, out double phase, out bool mirror)
        {
            style = Settings.GetVisualizerStyle();
            bands = _bands;
            level = _level;
            phase = _phase;
            mirror = Settings.VisualizerMirror;
        }

        public void AddPetSpinBoost(double amount)
        {
            _petSpinVel = Math.Max(-0.45, Math.Min(0.45, _petSpinVel + amount));
        }

        private double _petSpinVel;

        protected override void ApplyThemeAndSettings()
        {
            int bc = Math.Max(12, Math.Min(96, Settings.VisualizerBarCount));
            if (_bands.Length != bc)
            {
                _bands = new float[bc];
                _peaks = new float[bc];
            }
            _stylePill.Background = WithAlpha(Theme.Background, 145);
            _stylePill.BorderBrush = Theme.BorderBrush;
            _stylePillText.Foreground = Theme.TextMutedBrush;
            _stylePillText.Text = Settings.GetVisualizerStyle().ToString().ToUpperInvariant() + "  ↻";
            _canvas.InvalidateVisual();
        }

        public override void OnMediaUpdated(MediaSnapshot snap)
        {
            if (snap != null && snap.HasDominantColor)
            {
                _albumColor = snap.DominantColor;
                _hasAlbumColor = true;
            }
            else
            {
                _hasAlbumColor = false;
            }
        }

        public override void OnFastTick()
        {
            if (_audio == null) return;
            _audio.SampleBands(
                _bands,
                _peaks,
                Settings.VisualizerSensitivity,
                Settings.VisualizerSmoothing,
                Settings.VisualizerAutoGain,
                Settings.VisualizerIdleBreathe,
                out _level);
            _phase += 0.035 + _level * 0.065 + _petSpinVel;
            _petSpinVel *= 0.92;
            _canvas.InvalidateVisual();
        }

        private Color ResolveColor(double t)
        {
            VisualizerColorMode mode = Settings.GetVisualizerColorMode();
            if (mode == VisualizerColorMode.SoftText)
                return Theme.TextPrimary;
            if (mode == VisualizerColorMode.AlbumTint && _hasAlbumColor && Theme.Id != "night-red")
                return _albumColor;
            if (mode == VisualizerColorMode.SubtleGradient)
            {
                Color a = Theme.Accent;
                Color b = Theme.TextPrimary;
                return Color.FromRgb(
                    (byte)(a.R + (b.R - a.R) * t * 0.65),
                    (byte)(a.G + (b.G - a.G) * t * 0.65),
                    (byte)(a.B + (b.B - a.B) * t * 0.65));
            }
            return Theme.Accent;
        }

        private sealed class VisCanvas : FrameworkElement
        {
            private readonly VisualizerWidget _owner;

            public VisCanvas(VisualizerWidget owner)
            {
                _owner = owner;
                IsHitTestVisible = false;
            }

            protected override void OnRender(DrawingContext dc)
            {
                double w = ActualWidth;
                double h = ActualHeight;
                if (w < 20 || h < 20) return;

                float[] bands = _owner._bands;
                float[] peaks = _owner._peaks;
                int n = bands.Length;
                VisualizerStyle style = _owner.Settings.GetVisualizerStyle();
                bool mirror = _owner.Settings.VisualizerMirror;
                double barRatio = Math.Max(0.22, Math.Min(0.90, _owner.Settings.VisualizerBarWidth));
                double glowAmt = Math.Max(0.0, Math.Min(1.0, _owner.Settings.VisualizerGlow));

                double padX = 20;
                double padY = 22;
                double drawW = Math.Max(10, w - padX * 2);
                double drawH = Math.Max(10, h - padY * 2);

                if (style == VisualizerStyle.Bars)
                {
                    DrawBars(dc, padX, h, padY, drawW, drawH, bands, peaks, barRatio, mirror, glowAmt);
                }
                else if (style == VisualizerStyle.MirroredWave)
                {
                    DrawMirroredWave(dc, padX, h, drawW, drawH, bands, barRatio, glowAmt);
                }
                else if (style == VisualizerStyle.RadialRing)
                {
                    DrawRadialRing(dc, w, h, drawW, drawH, bands, glowAmt);
                }
                else if (style == VisualizerStyle.HorizonLine)
                {
                    DrawHorizonLine(dc, padX, h, drawW, drawH, bands, glowAmt);
                }
                else if (style == VisualizerStyle.SoftDots)
                {
                    DrawSoftDots(dc, padX, h, padY, drawW, drawH, bands);
                }
                else if (style == VisualizerStyle.Ribbon)
                {
                    DrawFilledRibbon(dc, padX, h - padY, drawW, drawH * 0.88, bands, 0.25, 110, glowAmt);
                    DrawFilledRibbon(dc, padX, h - padY, drawW, drawH * 0.58, bands, 0.65, 70, glowAmt);
                }
                else if (style == VisualizerStyle.DoubleHalo)
                {
                    DrawDoubleHalo(dc, w, h, drawW, drawH, bands, glowAmt);
                }
                else if (style == VisualizerStyle.TwinScope)
                {
                    DrawTwinScope(dc, padX, h, drawW, drawH, bands, glowAmt);
                }
                else if (style == VisualizerStyle.LedSegments)
                {
                    DrawLedSegments(dc, padX, h, padY, drawW, drawH, bands, peaks, barRatio);
                }
                else if (style == VisualizerStyle.Constellation)
                {
                    DrawConstellation(dc, padX, padY, drawW, drawH, bands, glowAmt);
                }
                else if (style == VisualizerStyle.CircularWave)
                {
                    DrawCircularWave(dc, w, h, drawW, drawH, bands, glowAmt);
                }
                else // MinimalLine
                {
                    DrawMinimalLine(dc, padX, h, drawW, drawH, bands, glowAmt);
                }
            }

            private void DrawBars(DrawingContext dc, double padX, double h, double padY, double drawW, double drawH, float[] bands, float[] peaks, double barRatio, bool mirror, double glowAmt)
            {
                int n = bands.Length;
                double step = drawW / n;
                double barW = Math.Max(2.0, step * barRatio);
                double baseY = mirror ? h / 2.0 : (h - padY);
                double maxH = mirror ? (drawH * 0.48) : drawH;

                for (int i = 0; i < n; i++)
                {
                    double v = Math.Max(0.03, bands[i]);
                    double bh = v * maxH;
                    double x = padX + i * step + (step - barW) / 2.0;
                    Color c = _owner.ResolveColor((double)i / Math.Max(1, n - 1));
                    double rad = Math.Min(barW / 2.0, 4.5);

                    if (glowAmt > 0.05 && v > 0.25)
                    {
                        Brush gb = new SolidColorBrush(Color.FromArgb((byte)(v * glowAmt * 42), c.R, c.G, c.B));
                        if (mirror)
                            dc.DrawRoundedRectangle(gb, null, new Rect(x - 2, baseY - bh - 2, barW + 4, bh * 2 + 4), rad + 2, rad + 2);
                        else
                            dc.DrawRoundedRectangle(gb, null, new Rect(x - 2, baseY - bh - 2, barW + 4, bh + 4), rad + 2, rad + 2);
                    }

                    Brush br = new SolidColorBrush(Color.FromArgb((byte)(110 + v * 135), c.R, c.G, c.B));
                    if (mirror)
                    {
                        dc.DrawRoundedRectangle(br, null, new Rect(x, baseY - bh, barW, bh * 2), rad, rad);
                    }
                    else
                    {
                        dc.DrawRoundedRectangle(br, null, new Rect(x, baseY - bh, barW, bh), rad, rad);
                        double py = baseY - peaks[i] * maxH - 3.5;
                        if (peaks[i] > 0.08f)
                            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(145, c.R, c.G, c.B)), null, new Rect(x, py, barW, 2), 1, 1);
                    }
                }
            }

            private void DrawMirroredWave(DrawingContext dc, double padX, double h, double drawW, double drawH, float[] bands, double barRatio, double glowAmt)
            {
                int n = bands.Length;
                double midY = h / 2.0;
                double half = n / 2.0;
                double step = drawW / n;
                double barW = Math.Max(2.0, step * barRatio * 0.85);

                for (int i = 0; i < n; i++)
                {
                    int bi = (int)Math.Min(n - 1, Math.Abs(i - half) / Math.Max(1.0, half) * (n - 1));
                    double v = Math.Max(0.04, bands[bi]);
                    double bh = v * drawH * 0.48;
                    double x = padX + i * step + (step - barW) / 2.0;
                    Color c = _owner.ResolveColor(1.0 - Math.Abs(i - half) / Math.Max(1.0, half));
                    if (glowAmt > 0.05 && v > 0.3)
                        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb((byte)(v * glowAmt * 38), c.R, c.G, c.B)), null, new Rect(x - 2, midY - bh - 2, barW + 4, bh * 2 + 4), barW, barW);
                    dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb((byte)(100 + v * 145), c.R, c.G, c.B)), null, new Rect(x, midY - bh, barW, bh * 2), barW / 2.0, barW / 2.0);
                }
            }

            private void DrawRadialRing(DrawingContext dc, double w, double h, double drawW, double drawH, float[] bands, double glowAmt)
            {
                int n = bands.Length;
                double cx = w / 2.0;
                double cy = h / 2.0;
                double minD = Math.Min(drawW, drawH);
                double baseR = minD * 0.25 + _owner._level * minD * 0.04;
                double maxBar = minD * 0.23;

                Color baseC = _owner.ResolveColor(0.2);
                if (glowAmt > 0.05)
                    dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb((byte)(glowAmt * 48 * (0.4 + _owner._level)), baseC.R, baseC.G, baseC.B), Color.FromArgb(0, baseC.R, baseC.G, baseC.B)), null, new Point(cx, cy), baseR * 1.35, baseR * 1.35);

                dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(65, baseC.R, baseC.G, baseC.B)), 1.4), new Point(cx, cy), baseR, baseR);

                for (int i = 0; i < n; i++)
                {
                    double ang = (i * 2.0 * Math.PI / n) - Math.PI / 2.0 + _owner._phase * 0.08;
                    double v = Math.Max(0.04, bands[i]);
                    double len = v * maxBar;
                    double x1 = cx + Math.Cos(ang) * (baseR + 3);
                    double y1 = cy + Math.Sin(ang) * (baseR + 3);
                    double x2 = cx + Math.Cos(ang) * (baseR + 3 + len);
                    double y2 = cy + Math.Sin(ang) * (baseR + 3 + len);
                    Color c = _owner.ResolveColor((double)i / n);
                    Pen p = new Pen(new SolidColorBrush(Color.FromArgb((byte)(110 + v * 135), c.R, c.G, c.B)), Math.Max(2.0, 2.2 * Math.Min(1.6, minD / 180.0)));
                    p.StartLineCap = PenLineCap.Round;
                    p.EndLineCap = PenLineCap.Round;
                    dc.DrawLine(p, new Point(x1, y1), new Point(x2, y2));
                }
            }

            private void DrawDoubleHalo(DrawingContext dc, double w, double h, double drawW, double drawH, float[] bands, double glowAmt)
            {
                int n = bands.Length;
                double cx = w / 2.0;
                double cy = h / 2.0;
                double minD = Math.Min(drawW, drawH);
                double innerR = minD * 0.17 + _owner._level * minD * 0.04;
                double outerR = minD * 0.34 + _owner._level * minD * 0.025;

                Color c0 = _owner.ResolveColor(0.15);
                Color c1 = _owner.ResolveColor(0.75);

                if (glowAmt > 0.05)
                    dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb((byte)(glowAmt * 65 * (0.3 + _owner._level)), c0.R, c0.G, c0.B), Color.FromArgb(0, c0.R, c0.G, c0.B)), null, new Point(cx, cy), outerR * 1.15, outerR * 1.15);

                // Inner pulsing orb
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(30 + _owner._level * 70), c0.R, c0.G, c0.B)), null, new Point(cx, cy), innerR * 0.72, innerR * 0.72);

                int segs = Math.Min(n, 48);
                for (int i = 0; i < segs; i++)
                {
                    double v = Math.Max(0.05, bands[i % n]);
                    double aOut = (i * 2.0 * Math.PI / segs) + _owner._phase * 0.12;
                    double lOut = v * minD * 0.11;
                    Pen pOut = new Pen(new SolidColorBrush(Color.FromArgb((byte)(95 + v * 145), c0.R, c0.G, c0.B)), 2.0);
                    pOut.StartLineCap = PenLineCap.Round; pOut.EndLineCap = PenLineCap.Round;
                    dc.DrawLine(pOut,
                        new Point(cx + Math.Cos(aOut) * outerR, cy + Math.Sin(aOut) * outerR),
                        new Point(cx + Math.Cos(aOut) * (outerR + lOut), cy + Math.Sin(aOut) * (outerR + lOut)));

                    double aIn = (i * 2.0 * Math.PI / segs) - _owner._phase * 0.16;
                    double lIn = v * minD * 0.07;
                    Pen pIn = new Pen(new SolidColorBrush(Color.FromArgb((byte)(70 + v * 120), c1.R, c1.G, c1.B)), 1.6);
                    pIn.StartLineCap = PenLineCap.Round; pIn.EndLineCap = PenLineCap.Round;
                    dc.DrawLine(pIn,
                        new Point(cx + Math.Cos(aIn) * innerR, cy + Math.Sin(aIn) * innerR),
                        new Point(cx + Math.Cos(aIn) * (innerR + lIn), cy + Math.Sin(aIn) * (innerR + lIn)));
                }
            }

            private void DrawCircularWave(DrawingContext dc, double w, double h, double drawW, double drawH, float[] bands, double glowAmt)
            {
                int n = bands.Length;
                double cx = w / 2.0;
                double cy = h / 2.0;
                double minD = Math.Min(drawW, drawH);
                double baseR = minD * 0.27;
                double amp = minD * 0.18;

                StreamGeometry g1 = BuildPolarGeo(cx, cy, baseR, amp, bands, 1.0, _owner._phase * 0.25);
                StreamGeometry g2 = BuildPolarGeo(cx, cy, baseR * 0.86, amp * 0.72, bands, 0.7, -_owner._phase * 0.18);

                Color c1 = _owner.ResolveColor(0.2);
                Color c2 = _owner.ResolveColor(0.7);
                if (glowAmt > 0.05)
                    dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(glowAmt * 48), c1.R, c1.G, c1.B)), 7.0), g1);

                dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(26, c1.R, c1.G, c1.B)), new Pen(new SolidColorBrush(Color.FromArgb(215, c1.R, c1.G, c1.B)), 2.0), g1);
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(125, c2.R, c2.G, c2.B)), 1.3), g2);
            }

            private static StreamGeometry BuildPolarGeo(double cx, double cy, double baseR, double amp, float[] bands, double gain, double rot)
            {
                int n = bands.Length;
                StreamGeometry geo = new StreamGeometry();
                using (StreamGeometryContext ctx = geo.Open())
                {
                    for (int i = 0; i <= n; i++)
                    {
                        int bi = i % n;
                        // Mirror half smoothly so seam closes gracefully
                        int sym = bi < n / 2 ? bi * 2 : (n - bi) * 2;
                        if (sym >= n) sym = n - 1;
                        double v = bands[sym] * gain;
                        double ang = (i * 2.0 * Math.PI / n) + rot;
                        double r = baseR + v * amp;
                        Point pt = new Point(cx + Math.Cos(ang) * r, cy + Math.Sin(ang) * r);
                        if (i == 0) ctx.BeginFigure(pt, true, true);
                        else ctx.LineTo(pt, true, true);
                    }
                }
                geo.Freeze();
                return geo;
            }

            private void DrawHorizonLine(DrawingContext dc, double padX, double h, double drawW, double drawH, float[] bands, double glowAmt)
            {
                int n = bands.Length;
                double midY = h / 2.0;
                StreamGeometry geo = new StreamGeometry();
                using (StreamGeometryContext ctx = geo.Open())
                {
                    for (int i = 0; i < n; i++)
                    {
                        double x = padX + drawW * i / Math.Max(1, n - 1);
                        double env = Math.Sin(Math.PI * i / Math.Max(1, n - 1));
                        double offset = bands[i] * drawH * 0.45 * env * Math.Sin(i * 0.85 + _owner._phase * 1.9);
                        Point pt = new Point(x, midY - offset);
                        if (i == 0) ctx.BeginFigure(pt, false, false);
                        else ctx.LineTo(pt, true, true);
                    }
                }
                geo.Freeze();

                Color c = _owner.ResolveColor(0.3);
                if (glowAmt > 0.05)
                    dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(glowAmt * 60), c.R, c.G, c.B)), 7.0), geo);
                Pen line = new Pen(new SolidColorBrush(Color.FromArgb(225, c.R, c.G, c.B)), 2.2);
                line.StartLineCap = PenLineCap.Round; line.EndLineCap = PenLineCap.Round;
                dc.DrawGeometry(null, line, geo);
                dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(30, c.R, c.G, c.B)), 1.0), new Point(padX, midY), new Point(padX + drawW, midY));
            }

            private void DrawTwinScope(DrawingContext dc, double padX, double h, double drawW, double drawH, float[] bands, double glowAmt)
            {
                int n = bands.Length;
                double midY = h / 2.0;
                StreamGeometry topG = new StreamGeometry();
                StreamGeometry botG = new StreamGeometry();
                using (StreamGeometryContext tc = topG.Open())
                using (StreamGeometryContext bc = botG.Open())
                {
                    tc.BeginFigure(new Point(padX, midY), true, true);
                    bc.BeginFigure(new Point(padX, midY), true, true);
                    for (int i = 0; i < n; i++)
                    {
                        double x = padX + drawW * i / Math.Max(1, n - 1);
                        double env = 0.25 + 0.75 * Math.Sin(Math.PI * i / Math.Max(1, n - 1));
                        double yOff = Math.Max(2.0, bands[i] * drawH * 0.44 * env);
                        tc.LineTo(new Point(x, midY - yOff), true, true);
                        bc.LineTo(new Point(x, midY + yOff), true, true);
                    }
                    tc.LineTo(new Point(padX + drawW, midY), true, false);
                    bc.LineTo(new Point(padX + drawW, midY), true, false);
                }
                topG.Freeze();
                botG.Freeze();

                Color cTop = _owner.ResolveColor(0.2);
                Color cBot = _owner.ResolveColor(0.7);
                byte fillA = (byte)(36 + glowAmt * 40);
                dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(fillA, cTop.R, cTop.G, cTop.B)), new Pen(new SolidColorBrush(Color.FromArgb(195, cTop.R, cTop.G, cTop.B)), 1.6), topG);
                dc.DrawGeometry(new SolidColorBrush(Color.FromArgb((byte)(fillA * 0.75), cBot.R, cBot.G, cBot.B)), new Pen(new SolidColorBrush(Color.FromArgb(145, cBot.R, cBot.G, cBot.B)), 1.3), botG);
                dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(40, cTop.R, cTop.G, cTop.B)), 1.0), new Point(padX, midY), new Point(padX + drawW, midY));
            }

            private void DrawLedSegments(DrawingContext dc, double padX, double h, double padY, double drawW, double drawH, float[] bands, float[] peaks, double barRatio)
            {
                int n = bands.Length;
                double step = drawW / n;
                double barW = Math.Max(3.0, step * barRatio * 0.85);
                int rows = Math.Max(5, Math.Min(14, (int)(drawH / 9.5)));
                double segStep = drawH / rows;
                double segH = Math.Max(2.5, segStep * 0.62);

                for (int i = 0; i < n; i++)
                {
                    int lit = (int)Math.Round(bands[i] * rows);
                    int pk = (int)Math.Round(peaks[i] * rows) - 1;
                    double x = padX + i * step + (step - barW) / 2.0;
                    Color c = _owner.ResolveColor((double)i / Math.Max(1, n - 1));

                    for (int r = 0; r < rows; r++)
                    {
                        double y = (h - padY) - (r + 1) * segStep + (segStep - segH);
                        bool active = r < lit;
                        bool isPeak = (r == pk && pk > 0);
                        byte a = isPeak ? (byte)215 : (active ? (byte)(105 + (double)r / rows * 125) : (byte)16);
                        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B)), null, new Rect(x, y, barW, segH), 1.5, 1.5);
                    }
                }
            }

            private void DrawSoftDots(DrawingContext dc, double padX, double h, double padY, double drawW, double drawH, float[] bands)
            {
                int n = bands.Length;
                double step = drawW / n;
                int rows = Math.Max(4, Math.Min(10, (int)(drawH / 14)));
                double rowStep = drawH / rows;
                double dotR = Math.Max(1.8, Math.Min(4.6, Math.Min(step, rowStep) * 0.28));

                for (int i = 0; i < n; i++)
                {
                    int lit = (int)Math.Round(bands[i] * rows);
                    double x = padX + i * step + step / 2.0;
                    Color c = _owner.ResolveColor((double)i / Math.Max(1, n - 1));
                    for (int r = 0; r < rows; r++)
                    {
                        double y = (h - padY) - (r + 0.5) * rowStep;
                        bool active = r < lit;
                        byte alpha = active ? (byte)(110 + (double)r / rows * 120) : (byte)18;
                        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B)), null, new Point(x, y), dotR, dotR);
                    }
                }
            }

            private void DrawConstellation(DrawingContext dc, double padX, double padY, double drawW, double drawH, float[] bands, double glowAmt)
            {
                int ptsCount = Math.Max(10, Math.Min(28, bands.Length));
                Point[] pts = new Point[ptsCount];
                double[] amps = new double[ptsCount];
                for (int i = 0; i < ptsCount; i++)
                {
                    double v = bands[i % bands.Length];
                    double x = padX + drawW * i / Math.Max(1, ptsCount - 1);
                    double drift = Math.Sin(i * 1.47 + _owner._phase * 0.65) * 0.35 + 0.5;
                    double y = padY + drawH * (1.0 - Math.Max(0.08, Math.Min(0.95, drift * 0.55 + v * 0.45)));
                    pts[i] = new Point(x, y);
                    amps[i] = v;
                }

                Color c = _owner.ResolveColor(0.35);
                for (int i = 0; i < ptsCount; i++)
                {
                    for (int j = i + 1; j < Math.Min(ptsCount, i + 4); j++)
                    {
                        double dx = pts[i].X - pts[j].X;
                        double dy = pts[i].Y - pts[j].Y;
                        double d = Math.Sqrt(dx * dx + dy * dy);
                        if (d < drawW * 0.24)
                        {
                            double strength = (1.0 - d / (drawW * 0.24)) * (0.35 + (amps[i] + amps[j]) * 0.65);
                            byte a = (byte)Math.Max(10, Math.Min(150, strength * 110));
                            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B)), 1.0), pts[i], pts[j]);
                        }
                    }
                }

                for (int i = 0; i < ptsCount; i++)
                {
                    double r = 2.2 + amps[i] * 5.2;
                    if (glowAmt > 0.05)
                        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(glowAmt * 42 * (0.4 + amps[i])), c.R, c.G, c.B)), null, pts[i], r * 2.1, r * 2.1);
                    dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(125 + amps[i] * 125), c.R, c.G, c.B)), null, pts[i], r, r);
                }
            }

            private void DrawMinimalLine(DrawingContext dc, double padX, double h, double drawW, double drawH, float[] bands, double glowAmt)
            {
                int n = bands.Length;
                double midY = h / 2.0;
                double step = drawW / n;
                Color c = _owner.ResolveColor(0.25);
                dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(30, c.R, c.G, c.B)), 1.0), new Point(padX, midY), new Point(padX + drawW, midY));

                for (int i = 0; i < n; i++)
                {
                    double v = Math.Max(0.02, bands[i]);
                    double x = padX + i * step + step / 2.0;
                    double halfH = v * drawH * 0.44;
                    if (glowAmt > 0.05 && v > 0.35)
                        dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb((byte)(glowAmt * 40 * v), c.R, c.G, c.B)), 4.5), new Point(x, midY - halfH), new Point(x, midY + halfH));
                    Pen p = new Pen(new SolidColorBrush(Color.FromArgb((byte)(95 + v * 150), c.R, c.G, c.B)), 1.6);
                    p.StartLineCap = PenLineCap.Round; p.EndLineCap = PenLineCap.Round;
                    dc.DrawLine(p, new Point(x, midY - halfH), new Point(x, midY + halfH));
                }
            }

            private void DrawFilledRibbon(DrawingContext dc, double startX, double baseY, double drawW, double ampH, float[] bands, double colorT, byte alpha, double glowAmt)
            {
                int n = bands.Length;
                StreamGeometry geo = new StreamGeometry();
                using (StreamGeometryContext ctx = geo.Open())
                {
                    ctx.BeginFigure(new Point(startX, baseY), true, true);
                    for (int i = 0; i < n; i++)
                    {
                        double x = startX + drawW * i / Math.Max(1, n - 1);
                        double wave = Math.Sin(i * 0.45 + _owner._phase) * 0.12 + 0.88;
                        double y = baseY - Math.Max(0.04, bands[i] * wave) * ampH;
                        ctx.LineTo(new Point(x, y), true, true);
                    }
                    ctx.LineTo(new Point(startX + drawW, baseY), true, false);
                }
                geo.Freeze();

                Color c = _owner.ResolveColor(colorT);
                LinearGradientBrush fill = new LinearGradientBrush(
                    Color.FromArgb((byte)Math.Min(200, alpha + glowAmt * 30), c.R, c.G, c.B),
                    Color.FromArgb(10, c.R, c.G, c.B),
                    90);
                Pen topPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)Math.Min(230, alpha + 80), c.R, c.G, c.B)), 1.6);
                dc.DrawGeometry(fill, topPen, geo);
            }
        }
    }
}
