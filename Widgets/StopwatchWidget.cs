using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Vesper.Models;

namespace Vesper.Widgets
{
    public sealed class StopwatchWidget : VesperWidgetBase
    {
        private readonly Stopwatch _sw = new Stopwatch();
        private readonly List<TimeSpan> _laps = new List<TimeSpan>();
        private TextBlock _header;
        private TextBlock _timeMain;
        private TextBlock _timeMs;
        private StackPanel _lapPanel;
        private Border _btnStart, _btnLap, _btnReset;
        private TextBlock _startLabel;

        public override WidgetKind Kind { get { return WidgetKind.Stopwatch; } }
        public override string DisplayTitle { get { return "Stopwatch"; } }

        public StopwatchWidget()
        {
            BuildUi();
        }

        private void BuildUi()
        {
            Grid layout = new Grid { Margin = new Thickness(16, 14, 16, 14) };
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _header = new TextBlock
            {
                Text = "STOPWATCH",
                FontFamily = new FontFamily("Segoe UI Semibold"),
                FontSize = 10,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Grid.SetRow(_header, 0);
            layout.Children.Add(_header);

            StackPanel timeRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 4)
            };
            _timeMain = new TextBlock
            {
                Text = "00:00",
                FontFamily = new FontFamily("Consolas"),
                FontWeight = FontWeights.Bold,
                FontSize = 32,
                VerticalAlignment = VerticalAlignment.Bottom
            };
            _timeMs = new TextBlock
            {
                Text = ".00",
                FontFamily = new FontFamily("Consolas"),
                FontSize = 18,
                Margin = new Thickness(2, 0, 0, 4),
                VerticalAlignment = VerticalAlignment.Bottom
            };
            timeRow.Children.Add(_timeMain);
            timeRow.Children.Add(_timeMs);
            Grid.SetRow(timeRow, 1);
            layout.Children.Add(timeRow);

            ScrollViewer sc = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                Margin = new Thickness(0, 2, 0, 4)
            };
            _lapPanel = new StackPanel();
            sc.Content = _lapPanel;
            Grid.SetRow(sc, 2);
            layout.Children.Add(sc);

            StackPanel buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 0)
            };
            _btnReset = MakeBtn("↻", delegate { _sw.Reset(); _laps.Clear(); RefreshLaps(); UpdateTime(); });
            _btnStart = MakeBtn("START", delegate { if (_sw.IsRunning) _sw.Stop(); else _sw.Start(); UpdateButtons(); });
            _startLabel = (TextBlock)_btnStart.Child;
            _btnLap = MakeBtn("LAP", delegate { if (_sw.ElapsedMilliseconds > 0) { _laps.Insert(0, _sw.Elapsed); if (_laps.Count > 12) _laps.RemoveAt(_laps.Count - 1); RefreshLaps(); } });
            _btnReset.Margin = new Thickness(0, 0, 6, 0);
            _btnLap.Margin = new Thickness(6, 0, 0, 0);
            buttons.Children.Add(_btnReset);
            buttons.Children.Add(_btnStart);
            buttons.Children.Add(_btnLap);
            Grid.SetRow(buttons, 3);
            layout.Children.Add(buttons);

            Content = layout;
        }

        private static Border MakeBtn(string text, Action onClick)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(text.Length > 1 ? 12 : 9, 5, text.Length > 1 ? 12 : 9, 5),
                Cursor = Cursors.Hand,
                Tag = "interactive",
                BorderThickness = new Thickness(1)
            };
            TextBlock tb = new TextBlock
            {
                Text = text,
                FontSize = 10,
                FontFamily = new FontFamily("Segoe UI Semibold"),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            b.Child = tb;
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; if (onClick != null) onClick(); };
            return b;
        }

        protected override void ApplyThemeAndSettings()
        {
            _header.Foreground = Theme.AccentBrush;
            _timeMain.Foreground = Theme.TextPrimaryBrush;
            _timeMs.Foreground = Theme.TextMutedBrush;
            StyleBtn(_btnReset, false);
            StyleBtn(_btnStart, true);
            StyleBtn(_btnLap, false);
            RefreshLaps();
            UpdateButtons();
            UpdateTime();
        }

        private void StyleBtn(Border b, bool primary)
        {
            TextBlock tb = (TextBlock)b.Child;
            b.Background = primary ? Theme.AccentDimBrush : WithAlpha(Theme.TextPrimary, 14);
            b.BorderBrush = primary ? WithAlpha(Theme.Accent, 160) : Theme.BorderBrush;
            tb.Foreground = primary ? Theme.AccentBrush : Theme.TextPrimaryBrush;
        }

        private void UpdateButtons()
        {
            _startLabel.Text = _sw.IsRunning ? "PAUSE" : "START";
        }

        public override void OnFastTick()
        {
            if (_sw.IsRunning) UpdateTime();
        }

        public void PetToggleStartPause()
        {
            if (_sw.IsRunning) _sw.Stop();
            else _sw.Start();
            UpdateButtons();
            UpdateTime();
        }

        public bool PetTryNibbleStart(out Point relCenter)
        {
            return NibbleElementTemporarily(_btnStart, 18.0, this, out relCenter);
        }

        protected override void OnResized(double width, double height)
        {
            if (width < 40 || height < 40) return;
            double fz = Math.Max(20, Math.Min(46, width * 0.175) * Math.Min(1.2, FontScale));
            _timeMain.FontSize = fz;
            _timeMs.FontSize = Math.Max(12, fz * 0.52);
        }

        private void UpdateTime()
        {
            TimeSpan e = _sw.Elapsed;
            if (e.TotalHours >= 1)
                _timeMain.Text = ((int)e.TotalHours).ToString("00") + ":" + e.Minutes.ToString("00") + ":" + e.Seconds.ToString("00");
            else
                _timeMain.Text = e.Minutes.ToString("00") + ":" + e.Seconds.ToString("00");
            _timeMs.Text = "." + (e.Milliseconds / 10).ToString("00");
        }

        private void RefreshLaps()
        {
            _lapPanel.Children.Clear();
            for (int i = 0; i < _laps.Count; i++)
            {
                int lapNum = _laps.Count - i;
                TimeSpan t = _laps[i];
                Grid row = new Grid { Margin = new Thickness(4, 1.5, 4, 1.5) };
                TextBlock l = new TextBlock
                {
                    Text = "LAP " + lapNum.ToString("00"),
                    FontSize = 10,
                    FontFamily = new FontFamily("Segoe UI Semibold"),
                    Foreground = Theme.TextMutedBrush
                };
                TextBlock r = new TextBlock
                {
                    Text = t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00") + "." + (t.Milliseconds / 10).ToString("00"),
                    FontSize = 10.5,
                    FontFamily = new FontFamily("Consolas"),
                    Foreground = Theme.TextPrimaryBrush,
                    HorizontalAlignment = HorizontalAlignment.Right
                };
                row.Children.Add(l);
                row.Children.Add(r);
                _lapPanel.Children.Add(row);
            }
        }
    }
}
