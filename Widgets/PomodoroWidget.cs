using System;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Vesper.Models;

namespace Vesper.Widgets
{
    public sealed class PomodoroWidget : VesperWidgetBase
    {
        private enum PomoPhase { Focus, ShortBreak, LongBreak }

        private readonly Grid _root = new Grid();
        private Canvas _ringCanvas;
        private TextBlock _phaseLabel;
        private TextBlock _timeText;
        private StackPanel _dotsPanel;
        private Border _btnStart, _btnReset, _btnSkip;
        private TextBlock _startLabel;

        private PomoPhase _phase = PomoPhase.Focus;
        private int _totalSeconds = 25 * 60;
        private int _remainingSeconds = 25 * 60;
        private int _completedSessions;
        private bool _running;

        public override WidgetKind Kind { get { return WidgetKind.Pomodoro; } }
        public override string DisplayTitle { get { return "Pomodoro"; } }

        public PomodoroWidget()
        {
            BuildUi();
            Content = _root;
        }

        private void BuildUi()
        {
            Grid layout = new Grid { Margin = new Thickness(12) };
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid center = new Grid();
            _ringCanvas = new Canvas { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            center.Children.Add(_ringCanvas);

            StackPanel innerText = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _phaseLabel = new TextBlock
            {
                FontFamily = new FontFamily("Segoe UI Semibold"),
                FontSize = 9.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 1)
            };
            _timeText = new TextBlock
            {
                FontFamily = new FontFamily("Consolas"),
                FontWeight = FontWeights.Bold,
                FontSize = 26,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _dotsPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0)
            };
            innerText.Children.Add(_phaseLabel);
            innerText.Children.Add(_timeText);
            innerText.Children.Add(_dotsPanel);
            center.Children.Add(innerText);

            Grid.SetRow(center, 0);
            layout.Children.Add(center);

            StackPanel controls = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 2)
            };
            _btnReset = MakeMiniBtn("↻", delegate { ResetPhase(); });
            _btnStart = MakeMiniBtn("START", delegate { _running = !_running; UpdateVisuals(); });
            _startLabel = (TextBlock)_btnStart.Child;
            _btnSkip = MakeMiniBtn("→", delegate { AdvancePhase(false); });
            _btnReset.Margin = new Thickness(0, 0, 6, 0);
            _btnSkip.Margin = new Thickness(6, 0, 0, 0);
            controls.Children.Add(_btnReset);
            controls.Children.Add(_btnStart);
            controls.Children.Add(_btnSkip);
            Grid.SetRow(controls, 1);
            layout.Children.Add(controls);

            _root.Children.Add(layout);
        }

        private Border MakeMiniBtn(string text, Action onClick)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(text.Length > 1 ? 14 : 9, 5, text.Length > 1 ? 14 : 9, 5),
                Cursor = Cursors.Hand,
                Tag = "interactive",
                BorderThickness = new Thickness(1)
            };
            TextBlock tb = new TextBlock
            {
                Text = text,
                FontSize = 10,
                FontFamily = new FontFamily("Segoe UI Semibold"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            b.Child = tb;
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; if (onClick != null) onClick(); };
            return b;
        }

        protected override void ApplyThemeAndSettings()
        {
            if (!_running)
                ResetDurationForCurrentPhase();
            _phaseLabel.Foreground = Theme.AccentBrush;
            _timeText.Foreground = Theme.TextPrimaryBrush;
            StyleBtn(_btnReset, false);
            StyleBtn(_btnStart, true);
            StyleBtn(_btnSkip, false);
            UpdateVisuals();
        }

        private void StyleBtn(Border b, bool primary)
        {
            TextBlock tb = (TextBlock)b.Child;
            b.Background = primary ? Theme.AccentDimBrush : WithAlpha(Theme.TextPrimary, 14);
            b.BorderBrush = primary ? WithAlpha(Theme.Accent, 160) : Theme.BorderBrush;
            tb.Foreground = primary ? Theme.AccentBrush : Theme.TextPrimaryBrush;
        }

        private void ResetDurationForCurrentPhase()
        {
            int min = Settings.PomodoroFocusMin > 0 ? Settings.PomodoroFocusMin : 25;
            if (_phase == PomoPhase.ShortBreak) min = Settings.PomodoroShortBreakMin > 0 ? Settings.PomodoroShortBreakMin : 5;
            else if (_phase == PomoPhase.LongBreak) min = Settings.PomodoroLongBreakMin > 0 ? Settings.PomodoroLongBreakMin : 15;
            _totalSeconds = min * 60;
            _remainingSeconds = _totalSeconds;
        }

        private void ResetPhase()
        {
            _running = false;
            ResetDurationForCurrentPhase();
            UpdateVisuals();
        }

        private void AdvancePhase(bool completed)
        {
            if (completed && _phase == PomoPhase.Focus)
                _completedSessions++;
            if (_phase == PomoPhase.Focus)
                _phase = (_completedSessions > 0 && _completedSessions % 4 == 0) ? PomoPhase.LongBreak : PomoPhase.ShortBreak;
            else
                _phase = PomoPhase.Focus;

            _running = false;
            ResetDurationForCurrentPhase();
            if (completed && Settings.PomodoroPlayChime)
                PlayGentleChime();
            UpdateVisuals();
        }

        public override void OnSecondTick()
        {
            if (!_running) return;
            _remainingSeconds--;
            if (_remainingSeconds <= 0)
            {
                _remainingSeconds = 0;
                AdvancePhase(true);
                return;
            }
            UpdateVisuals();
        }

        public void PetToggleStartPause()
        {
            _running = !_running;
            UpdateVisuals();
        }

        public bool PetTryNibbleStart(out Point relCenter)
        {
            return NibbleElementTemporarily(_btnStart, 18.0, this, out relCenter);
        }

        protected override void OnResized(double width, double height)
        {
            if (width < 40 || height < 40) return;
            double dial = Math.Max(68, Math.Min(width - 28, height - 62));
            _ringCanvas.Width = dial;
            _ringCanvas.Height = dial;
            _timeText.FontSize = Math.Max(14, Math.Min(40, dial * 0.25) * Math.Min(1.2, FontScale));
            _phaseLabel.FontSize = Math.Max(8.5, Math.Min(12, dial * 0.08));
            DrawRing(dial);
        }

        private void UpdateVisuals()
        {
            string pName = _phase == PomoPhase.Focus ? "FOCUS" : (_phase == PomoPhase.ShortBreak ? "SHORT BREAK" : "LONG BREAK");
            _phaseLabel.Text = pName;
            int m = _remainingSeconds / 60;
            int s = _remainingSeconds % 60;
            _timeText.Text = m.ToString("00") + ":" + s.ToString("00");
            _startLabel.Text = _running ? "PAUSE" : "START";

            _dotsPanel.Children.Clear();
            int shown = _completedSessions % 4;
            for (int i = 0; i < 4; i++)
            {
                Ellipse dot = new Ellipse
                {
                    Width = 5,
                    Height = 5,
                    Margin = new Thickness(2.5, 0, 2.5, 0),
                    Fill = (i < shown) ? Theme.AccentBrush : WithAlpha(Theme.TextMuted, 70)
                };
                _dotsPanel.Children.Add(dot);
            }

            DrawRing(_ringCanvas.Width);
        }

        private void DrawRing(double dial)
        {
            if (double.IsNaN(dial) || dial < 30) return;
            _ringCanvas.Children.Clear();

            double stroke = Math.Max(3.5, Math.Min(7.0, dial * 0.042));
            double r = (dial - stroke) / 2.0;
            double cx = dial / 2.0;
            double cy = dial / 2.0;

            Ellipse track = new Ellipse
            {
                Width = r * 2,
                Height = r * 2,
                Stroke = WithAlpha(Theme.TextPrimary, 22),
                StrokeThickness = stroke
            };
            Canvas.SetLeft(track, cx - r);
            Canvas.SetTop(track, cy - r);
            _ringCanvas.Children.Add(track);

            double frac = _totalSeconds > 0 ? Math.Max(0.0, Math.Min(1.0, (double)_remainingSeconds / _totalSeconds)) : 0;
            if (frac >= 0.999)
            {
                Ellipse full = new Ellipse
                {
                    Width = r * 2,
                    Height = r * 2,
                    Stroke = Theme.AccentBrush,
                    StrokeThickness = stroke
                };
                Canvas.SetLeft(full, cx - r);
                Canvas.SetTop(full, cy - r);
                _ringCanvas.Children.Add(full);
            }
            else if (frac > 0.004)
            {
                double angle = frac * 360.0;
                double rad = (angle - 90.0) * Math.PI / 180.0;
                Point start = new Point(cx, cy - r);
                Point end = new Point(cx + Math.Cos(rad) * r, cy + Math.Sin(rad) * r);

                PathFigure pf = new PathFigure { StartPoint = start, IsClosed = false };
                pf.Segments.Add(new ArcSegment(end, new Size(r, r), 0, angle > 180.0, SweepDirection.Clockwise, true));
                PathGeometry pg = new PathGeometry();
                pg.Figures.Add(pf);

                System.Windows.Shapes.Path arc = new System.Windows.Shapes.Path
                {
                    Data = pg,
                    Stroke = Theme.AccentBrush,
                    StrokeThickness = stroke,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
                _ringCanvas.Children.Add(arc);
            }
        }

        private static void PlayGentleChime()
        {
            System.Threading.Tasks.Task.Run(delegate
            {
                try
                {
                    int sampleRate = 22050;
                    double dur = 0.85;
                    int samples = (int)(sampleRate * dur);
                    byte[] pcm = new byte[samples * 2];
                    for (int i = 0; i < samples; i++)
                    {
                        double t = (double)i / sampleRate;
                        double env = Math.Sin(Math.Min(1.0, t / 0.04) * Math.PI / 2.0) * Math.Exp(-t * 3.8);
                        double wave = Math.Sin(2.0 * Math.PI * 528.0 * t) * 0.55 + Math.Sin(2.0 * Math.PI * 792.0 * t) * 0.25;
                        short s = (short)(wave * env * 12000);
                        pcm[i * 2] = (byte)(s & 0xFF);
                        pcm[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
                    }
                    using (MemoryStream ms = new MemoryStream())
                    using (BinaryWriter bw = new BinaryWriter(ms))
                    {
                        bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                        bw.Write(36 + pcm.Length);
                        bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                        bw.Write(16);
                        bw.Write((short)1);
                        bw.Write((short)1);
                        bw.Write(sampleRate);
                        bw.Write(sampleRate * 2);
                        bw.Write((short)2);
                        bw.Write((short)16);
                        bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                        bw.Write(pcm.Length);
                        bw.Write(pcm);
                        ms.Position = 0;
                        using (SoundPlayer sp = new SoundPlayer(ms))
                        {
                            sp.PlaySync();
                        }
                    }
                }
                catch { }
            });
        }
    }
}
