using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Vesper.Models;

namespace Vesper.Widgets
{
    public sealed class ClockWidget : VesperWidgetBase
    {
        private readonly Grid _root = new Grid();
        private ClockStyle _builtStyle = (ClockStyle)(-1);

        // Flip elements
        private TextBlock _flipHourTop, _flipHourBot, _flipMinTop, _flipMinBot, _flipAmPm, _flipDate, _flipSec;
        private Border _flipHourCard, _flipMinCard, _flipHourSheen, _flipMinSheen;
        private ScaleTransform _flipHourScale, _flipMinScale;
        private string _lastHour = "";
        private string _lastMin = "";

        // Stacked elements
        private TextBlock _stackHour, _stackMin, _stackDate, _stackAmPm;
        private Rectangle _stackAccentBar;

        // Minimal elements
        private TextBlock _minTime, _minAmPm, _minDate;

        // Analog elements
        private Canvas _analogCanvas;
        private Line _hourHand, _minHand, _secHand;
        private Ellipse _analogDot;
        private TextBlock _analogDate;

        // World elements
        private TextBlock _worldLocalTime, _worldLocalDate;
        private TextBlock _world1Label, _world1Time, _world2Label, _world2Time;

        public override WidgetKind Kind { get { return WidgetKind.Clock; } }
        public override string DisplayTitle { get { return "Clock"; } }

        public ClockWidget()
        {
            Content = _root;
        }

        protected override void ApplyThemeAndSettings()
        {
            ClockStyle style = Settings.GetClockStyle();
            _builtStyle = style;
            _root.Children.Clear();
            _lastHour = "";
            _lastMin = "";

            if (style == ClockStyle.Flip) BuildFlip();
            else if (style == ClockStyle.Stacked) BuildStacked();
            else if (style == ClockStyle.Analog) BuildAnalog();
            else if (style == ClockStyle.World) BuildWorld();
            else BuildMinimal();

            UpdateClockText();
        }

        public override void OnSecondTick()
        {
            UpdateClockText();
        }

        public void PetToggleSeconds()
        {
            Settings.ShowSeconds = !Settings.ShowSeconds;
            ApplyThemeAndSettings();
            OnResized(ActualWidth, ActualHeight);
        }

        protected override void OnResized(double width, double height)
        {
            if (width < 40 || height < 40) return;
            double s = FontScale;
            double minDim = Math.Min(width, height);

            if (_builtStyle == ClockStyle.Flip && _flipHourCard != null)
            {
                double gap = Math.Max(8, Math.Min(26, width * 0.032));
                double maxCardW = (width - gap - 28) / 2.0;
                double maxCardH = height - (Settings.ShowDate ? 48 : 20);
                double cardSize = Math.Max(52, Math.Min(maxCardW, maxCardH));
                double cardW = Math.Min(maxCardW, cardSize * 1.04);
                double cardH = Math.Min(maxCardH, cardSize * 0.96);

                double rRad = Math.Max(10, cardH * 0.11);
                _flipHourCard.Width = cardW;
                _flipHourCard.Height = cardH;
                _flipHourCard.CornerRadius = new CornerRadius(rRad);
                _flipMinCard.Width = cardW;
                _flipMinCard.Height = cardH;
                _flipMinCard.CornerRadius = new CornerRadius(rRad);
                if (_flipHourSheen != null) _flipHourSheen.CornerRadius = new CornerRadius(rRad, rRad, 0, 0);
                if (_flipMinSheen != null) _flipMinSheen.CornerRadius = new CornerRadius(rRad, rRad, 0, 0);

                double digitSize = Math.Max(22, Math.Min(cardH * 0.72, cardW * 0.56) * Math.Min(1.25, s));
                _flipHourTop.FontSize = digitSize;
                _flipHourBot.FontSize = digitSize;
                _flipMinTop.FontSize = digitSize;
                _flipMinBot.FontSize = digitSize;
                _flipAmPm.FontSize = Math.Max(10, cardH * 0.095);
                _flipSec.FontSize = Math.Max(11, cardH * 0.105);
                _flipDate.FontSize = Math.Max(11, Math.Min(22, height * 0.068));
            }
            else if (_builtStyle == ClockStyle.Stacked && _stackHour != null)
            {
                double fz = Math.Max(34, Math.Min(height * 0.43, width * 0.52) * Math.Min(1.25, s));
                _stackHour.FontSize = fz;
                _stackMin.FontSize = fz;
                _stackDate.FontSize = Math.Max(11, Math.Min(20, height * 0.06));
                _stackAmPm.FontSize = Math.Max(10, Math.Min(18, height * 0.055));
                _stackAccentBar.Height = Math.Max(4, fz * 0.06);
                _stackAccentBar.Width = Math.Max(28, fz * 0.55);
            }
            else if (_builtStyle == ClockStyle.Minimal && _minTime != null)
            {
                double fz = Math.Max(28, Math.Min(width * 0.25, height * 0.52) * Math.Min(1.25, s));
                _minTime.FontSize = fz;
                _minAmPm.FontSize = Math.Max(11, fz * 0.22);
                _minDate.FontSize = Math.Max(11, Math.Min(22, height * 0.10));
            }
            else if (_builtStyle == ClockStyle.Analog && _analogCanvas != null)
            {
                double dial = Math.Max(70, Math.Min(width - 20, height - (Settings.ShowDate ? 34 : 16)));
                DrawAnalogDial(dial);
                _analogDate.FontSize = Math.Max(11, Math.Min(18, height * 0.065));
            }
            else if (_builtStyle == ClockStyle.World && _worldLocalTime != null)
            {
                double fz = Math.Max(24, Math.Min(width * 0.17, height * 0.36) * Math.Min(1.2, s));
                _worldLocalTime.FontSize = fz;
                _worldLocalDate.FontSize = Math.Max(10, Math.Min(16, height * 0.06));
                double subFz = Math.Max(13, Math.Min(30, minDim * 0.11));
                _world1Time.FontSize = subFz;
                _world2Time.FontSize = subFz;
                _world1Label.FontSize = Math.Max(9, subFz * 0.42);
                _world2Label.FontSize = Math.Max(9, subFz * 0.42);
            }
        }

        private void BuildFlip()
        {
            Grid layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            StackPanel cards = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            _flipHourCard = MakeFlipCard(out _flipHourTop, out _flipHourBot, out _flipHourScale, out _flipAmPm, out _flipHourSheen, true);
            _flipHourCard.Margin = new Thickness(0, 0, 12, 0);
            _flipMinCard = MakeFlipCard(out _flipMinTop, out _flipMinBot, out _flipMinScale, out _flipSec, out _flipMinSheen, false);
            cards.Children.Add(_flipHourCard);
            cards.Children.Add(_flipMinCard);
            Grid.SetRow(cards, 0);
            layout.Children.Add(cards);

            _flipDate = new TextBlock
            {
                Foreground = Theme.TextMutedBrush,
                FontFamily = new FontFamily("Segoe UI Semibold"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 6),
                Visibility = Settings.ShowDate ? Visibility.Visible : Visibility.Collapsed
            };
            Grid.SetRow(_flipDate, 1);
            layout.Children.Add(_flipDate);

            _root.Children.Add(layout);
        }

        private FontFamily ActiveFont()
        {
            try
            {
                if (!string.IsNullOrEmpty(Settings.FontFamilyName))
                    return new FontFamily(Settings.FontFamilyName);
            }
            catch { }
            return new FontFamily("Segoe UI");
        }

        private Border MakeFlipCard(out TextBlock topText, out TextBlock botText, out ScaleTransform flipScale, out TextBlock cornerLabel, out Border upperSheen, bool isLeft)
        {
            Border card = new Border
            {
                Background = Theme.FlipCardBrush,
                BorderBrush = Theme.FlipCardEdgeBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(18),
                ClipToBounds = true,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
            flipScale = new ScaleTransform(1.0, 1.0);
            card.RenderTransform = flipScale;

            Grid g = new Grid();
            topText = new TextBlock
            {
                Text = "00",
                FontFamily = ActiveFont(),
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextPrimaryBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            botText = new TextBlock
            {
                Text = "00",
                FontFamily = new FontFamily("Segoe UI"),
                FontWeight = FontWeights.Bold,
                Foreground = WithAlpha(Theme.TextPrimary, 232),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            g.Children.Add(topText);
            g.Children.Add(botText);

            // Subtle upper sheen for authentic calm split-flap look
            upperSheen = new Border
            {
                CornerRadius = new CornerRadius(18, 18, 0, 0),
                VerticalAlignment = VerticalAlignment.Stretch,
                Background = new LinearGradientBrush(
                    Color.FromArgb(14, Theme.TextPrimary.R, Theme.TextPrimary.G, Theme.TextPrimary.B),
                    Color.FromArgb(0, 0, 0, 0),
                    90)
            };
            Grid halfMask = new Grid();
            halfMask.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            halfMask.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(upperSheen, 0);
            halfMask.Children.Add(upperSheen);
            g.Children.Add(halfMask);

            // Split hinge crease
            Rectangle crease = new Rectangle
            {
                Height = 2,
                VerticalAlignment = VerticalAlignment.Center,
                Fill = WithAlpha(Theme.Background, 210)
            };
            g.Children.Add(crease);

            cornerLabel = new TextBlock
            {
                Foreground = isLeft ? Theme.AccentBrush : Theme.TextMutedBrush,
                FontFamily = new FontFamily("Segoe UI Semibold"),
                HorizontalAlignment = isLeft ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(12, 0, 12, 10)
            };
            g.Children.Add(cornerLabel);

            card.Child = g;
            return card;
        }

        private void BuildStacked()
        {
            Grid layout = new Grid();
            StackPanel sp = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            _stackDate = new TextBlock
            {
                Foreground = Theme.AccentBrush,
                FontFamily = new FontFamily("Segoe UI Semibold"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 4),
                Visibility = Settings.ShowDate ? Visibility.Visible : Visibility.Collapsed
            };
            _stackHour = new TextBlock
            {
                Foreground = Theme.TextPrimaryBrush,
                FontFamily = ActiveFont(),
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                Margin = new Thickness(0, -10, 0, -16)
            };
            _stackAccentBar = new Rectangle
            {
                Fill = WithAlpha(Theme.Accent, 180),
                RadiusX = 3,
                RadiusY = 3,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0)
            };
            _stackMin = new TextBlock
            {
                Foreground = WithAlpha(Theme.TextPrimary, 215),
                FontFamily = new FontFamily("Segoe UI Light"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, -8, 0, -6)
            };
            _stackAmPm = new TextBlock
            {
                Foreground = Theme.TextMutedBrush,
                FontFamily = new FontFamily("Segoe UI Semibold"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0)
            };

            sp.Children.Add(_stackDate);
            sp.Children.Add(_stackHour);
            sp.Children.Add(_stackAccentBar);
            sp.Children.Add(_stackMin);
            sp.Children.Add(_stackAmPm);
            layout.Children.Add(sp);
            _root.Children.Add(layout);
        }

        private void BuildMinimal()
        {
            StackPanel sp = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            StackPanel row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _minTime = new TextBlock
            {
                Foreground = Theme.TextPrimaryBrush,
                FontFamily = ActiveFont(),
                VerticalAlignment = VerticalAlignment.Bottom
            };
            _minAmPm = new TextBlock
            {
                Foreground = Theme.AccentBrush,
                FontFamily = new FontFamily("Segoe UI Semibold"),
                Margin = new Thickness(10, 0, 0, 10),
                VerticalAlignment = VerticalAlignment.Bottom
            };
            row.Children.Add(_minTime);
            row.Children.Add(_minAmPm);

            _minDate = new TextBlock
            {
                Foreground = Theme.TextMutedBrush,
                FontFamily = new FontFamily("Segoe UI"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 0),
                Visibility = Settings.ShowDate ? Visibility.Visible : Visibility.Collapsed
            };
            sp.Children.Add(row);
            sp.Children.Add(_minDate);
            _root.Children.Add(sp);
        }

        private void BuildAnalog()
        {
            Grid layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _analogCanvas = new Canvas
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(_analogCanvas, 0);
            layout.Children.Add(_analogCanvas);

            _analogDate = new TextBlock
            {
                Foreground = Theme.TextMutedBrush,
                FontFamily = new FontFamily("Segoe UI Semibold"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 4),
                Visibility = Settings.ShowDate ? Visibility.Visible : Visibility.Collapsed
            };
            Grid.SetRow(_analogDate, 1);
            layout.Children.Add(_analogDate);

            _root.Children.Add(layout);
            DrawAnalogDial(Math.Max(80, Math.Min(ActualWidth - 20, ActualHeight - 36)));
        }

        private void DrawAnalogDial(double dial)
        {
            if (_analogCanvas == null || dial < 30) return;
            _analogCanvas.Width = dial;
            _analogCanvas.Height = dial;
            _analogCanvas.Children.Clear();

            double cx = dial / 2.0;
            double cy = dial / 2.0;
            double r = dial / 2.0 - 4;

            Ellipse ring = new Ellipse
            {
                Width = r * 2,
                Height = r * 2,
                Stroke = Theme.BorderBrush,
                StrokeThickness = 1.5,
                Fill = Theme.FlipCardBrush
            };
            Canvas.SetLeft(ring, cx - r);
            Canvas.SetTop(ring, cy - r);
            _analogCanvas.Children.Add(ring);

            for (int i = 0; i < 60; i++)
            {
                bool major = (i % 5 == 0);
                double ang = (i * 6 - 90) * Math.PI / 180.0;
                double outer = r - 7;
                double inner = major ? outer - Math.Max(7, r * 0.11) : outer - Math.Max(3, r * 0.045);
                Line tick = new Line
                {
                    X1 = cx + Math.Cos(ang) * inner,
                    Y1 = cy + Math.Sin(ang) * inner,
                    X2 = cx + Math.Cos(ang) * outer,
                    Y2 = cy + Math.Sin(ang) * outer,
                    Stroke = major ? Theme.TextPrimaryBrush : WithAlpha(Theme.TextMuted, 95),
                    StrokeThickness = major ? Math.Max(1.8, dial * 0.012) : 1.0,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
                _analogCanvas.Children.Add(tick);
            }

            _hourHand = new Line
            {
                X1 = cx, Y1 = cy, X2 = cx, Y2 = cy - r * 0.5,
                Stroke = Theme.TextPrimaryBrush,
                StrokeThickness = Math.Max(3.0, dial * 0.025),
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            _minHand = new Line
            {
                X1 = cx, Y1 = cy, X2 = cx, Y2 = cy - r * 0.72,
                Stroke = WithAlpha(Theme.TextPrimary, 230),
                StrokeThickness = Math.Max(2.0, dial * 0.017),
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            _secHand = new Line
            {
                X1 = cx, Y1 = cy, X2 = cx, Y2 = cy - r * 0.8,
                Stroke = Theme.AccentBrush,
                StrokeThickness = Math.Max(1.2, dial * 0.008),
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Visibility = Settings.ShowSeconds ? Visibility.Visible : Visibility.Collapsed
            };
            double dotR = Math.Max(3.5, dial * 0.026);
            _analogDot = new Ellipse
            {
                Width = dotR * 2,
                Height = dotR * 2,
                Fill = Theme.AccentBrush
            };
            Canvas.SetLeft(_analogDot, cx - dotR);
            Canvas.SetTop(_analogDot, cy - dotR);

            _analogCanvas.Children.Add(_hourHand);
            _analogCanvas.Children.Add(_minHand);
            _analogCanvas.Children.Add(_secHand);
            _analogCanvas.Children.Add(_analogDot);
        }

        private void BuildWorld()
        {
            Grid layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.2, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0.9, GridUnitType.Star) });

            StackPanel local = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _worldLocalTime = new TextBlock { Foreground = Theme.TextPrimaryBrush, FontFamily = new FontFamily("Segoe UI Light"), HorizontalAlignment = HorizontalAlignment.Center };
            _worldLocalDate = new TextBlock { Foreground = Theme.AccentBrush, FontFamily = new FontFamily("Segoe UI Semibold"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };
            local.Children.Add(_worldLocalTime);
            local.Children.Add(_worldLocalDate);
            Grid.SetRow(local, 0);
            layout.Children.Add(local);

            Rectangle div = new Rectangle { Height = 1, Fill = Theme.BorderBrush, Margin = new Thickness(18, 4, 18, 4) };
            Grid.SetRow(div, 1);
            layout.Children.Add(div);

            Grid subs = new Grid();
            subs.ColumnDefinitions.Add(new ColumnDefinition());
            subs.ColumnDefinitions.Add(new ColumnDefinition());

            StackPanel w1 = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _world1Label = new TextBlock { Foreground = Theme.TextMutedBrush, FontFamily = new FontFamily("Segoe UI Semibold"), HorizontalAlignment = HorizontalAlignment.Center };
            _world1Time = new TextBlock { Foreground = Theme.TextPrimaryBrush, FontFamily = new FontFamily("Segoe UI"), HorizontalAlignment = HorizontalAlignment.Center };
            w1.Children.Add(_world1Label);
            w1.Children.Add(_world1Time);
            Grid.SetColumn(w1, 0);

            StackPanel w2 = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _world2Label = new TextBlock { Foreground = Theme.TextMutedBrush, FontFamily = new FontFamily("Segoe UI Semibold"), HorizontalAlignment = HorizontalAlignment.Center };
            _world2Time = new TextBlock { Foreground = Theme.TextPrimaryBrush, FontFamily = new FontFamily("Segoe UI"), HorizontalAlignment = HorizontalAlignment.Center };
            w2.Children.Add(_world2Label);
            w2.Children.Add(_world2Time);
            Grid.SetColumn(w2, 1);

            subs.Children.Add(w1);
            subs.Children.Add(w2);
            Grid.SetRow(subs, 2);
            layout.Children.Add(subs);

            _root.Children.Add(layout);
        }

        private void UpdateClockText()
        {
            DateTime now = DateTime.Now;
            string hh = Settings.Use24Hour ? now.ToString("HH") : now.ToString("hh");
            string mm = now.ToString("mm");
            string ss = now.ToString("ss");
            string ampm = Settings.Use24Hour ? "" : now.ToString("tt").ToUpperInvariant();
            string dateStr = now.ToString("dddd  ·  d MMMM").ToUpperInvariant();

            if (_builtStyle == ClockStyle.Flip && _flipHourTop != null)
            {
                if (hh != _lastHour)
                {
                    _flipHourTop.Text = hh;
                    if (_lastHour != "") PulseFlip(_flipHourScale);
                    _lastHour = hh;
                }
                if (mm != _lastMin)
                {
                    _flipMinTop.Text = mm;
                    if (_lastMin != "") PulseFlip(_flipMinScale);
                    _lastMin = mm;
                }
                _flipAmPm.Text = ampm;
                _flipSec.Text = Settings.ShowSeconds ? ss : "";
                _flipDate.Text = dateStr;
            }
            else if (_builtStyle == ClockStyle.Stacked && _stackHour != null)
            {
                _stackHour.Text = hh;
                _stackMin.Text = mm;
                _stackDate.Text = now.ToString("ddd d MMM").ToUpperInvariant();
                _stackAmPm.Text = (Settings.ShowSeconds ? ss + "s" : "") + (ampm.Length > 0 ? (Settings.ShowSeconds ? "  ·  " : "") + ampm : "");
            }
            else if (_builtStyle == ClockStyle.Minimal && _minTime != null)
            {
                _minTime.Text = hh + ":" + mm + (Settings.ShowSeconds ? ":" + ss : "");
                _minAmPm.Text = ampm;
                _minDate.Text = dateStr;
            }
            else if (_builtStyle == ClockStyle.Analog && _analogCanvas != null && _hourHand != null)
            {
                double cx = _analogCanvas.Width / 2.0;
                double cy = _analogCanvas.Height / 2.0;
                double r = Math.Max(10, _analogCanvas.Width / 2.0 - 4);

                double sAng = (now.Second * 6 - 90) * Math.PI / 180.0;
                double mAng = ((now.Minute + now.Second / 60.0) * 6 - 90) * Math.PI / 180.0;
                double hAng = (((now.Hour % 12) + now.Minute / 60.0) * 30 - 90) * Math.PI / 180.0;

                _hourHand.X1 = cx; _hourHand.Y1 = cy;
                _hourHand.X2 = cx + Math.Cos(hAng) * (r * 0.50);
                _hourHand.Y2 = cy + Math.Sin(hAng) * (r * 0.50);

                _minHand.X1 = cx; _minHand.Y1 = cy;
                _minHand.X2 = cx + Math.Cos(mAng) * (r * 0.72);
                _minHand.Y2 = cy + Math.Sin(mAng) * (r * 0.72);

                _secHand.Visibility = Settings.ShowSeconds ? Visibility.Visible : Visibility.Collapsed;
                _secHand.X1 = cx - Math.Cos(sAng) * (r * 0.14);
                _secHand.Y1 = cy - Math.Sin(sAng) * (r * 0.14);
                _secHand.X2 = cx + Math.Cos(sAng) * (r * 0.80);
                _secHand.Y2 = cy + Math.Sin(sAng) * (r * 0.80);

                _analogDate.Text = dateStr;
            }
            else if (_builtStyle == ClockStyle.World && _worldLocalTime != null)
            {
                _worldLocalTime.Text = hh + ":" + mm + (Settings.ShowSeconds ? ":" + ss : "") + (ampm.Length > 0 ? " " + ampm : "");
                _worldLocalDate.Text = "LOCAL  ·  " + now.ToString("ddd d MMM").ToUpperInvariant();
                _world1Label.Text = (Settings.WorldCity1Label ?? "LONDON").ToUpperInvariant();
                _world2Label.Text = (Settings.WorldCity2Label ?? "TOKYO").ToUpperInvariant();
                _world1Time.Text = FormatZoneTime(Settings.WorldCity1TzId);
                _world2Time.Text = FormatZoneTime(Settings.WorldCity2TzId);
            }
        }

        private string FormatZoneTime(string tzId)
        {
            try
            {
                TimeZoneInfo tz = TimeZoneInfo.FindSystemTimeZoneById(tzId);
                DateTime dt = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz);
                return Settings.Use24Hour ? dt.ToString("HH:mm") : dt.ToString("hh:mm tt");
            }
            catch
            {
                return "--:--";
            }
        }

        private static void PulseFlip(ScaleTransform scale)
        {
            if (scale == null) return;
            DoubleAnimation anim = new DoubleAnimation(0.84, 1.0, TimeSpan.FromMilliseconds(220));
            anim.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
        }
    }
}
