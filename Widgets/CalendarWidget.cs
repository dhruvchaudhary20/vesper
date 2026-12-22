using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Vesper.Models;

namespace Vesper.Widgets
{
    public sealed class CalendarWidget : VesperWidgetBase
    {
        private readonly Action _saveSettingsCallback;
        private readonly Grid _root = new Grid();
        private TextBlock _monthTitle;
        private Grid _dayGrid;
        private Border _notePanel;
        private TextBlock _noteDateLabel;
        private TextBox _noteInput;
        private DateTime _viewMonth = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1);
        private DateTime _selectedDate = DateTime.Today;
        private string _lastTodayKey = DateTime.Today.ToString("yyyy-MM-dd");

        public override WidgetKind Kind { get { return WidgetKind.Calendar; } }
        public override string DisplayTitle { get { return "Calendar"; } }

        public CalendarWidget(Action saveSettingsCallback)
        {
            _saveSettingsCallback = saveSettingsCallback;
            BuildUi();
            Content = _root;
        }

        private void BuildUi()
        {
            Grid layout = new Grid { Margin = new Thickness(16, 14, 16, 12) };
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _monthTitle = new TextBlock
            {
                FontFamily = new FontFamily("Segoe UI Semibold"),
                FontSize = 14,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_monthTitle, 0);
            header.Children.Add(_monthTitle);

            StackPanel nav = new StackPanel { Orientation = Orientation.Horizontal };
            Border prevBtn = MakeNavBtn("‹", delegate { _viewMonth = _viewMonth.AddMonths(-1); RebuildGrid(); });
            Border nextBtn = MakeNavBtn("›", delegate { _viewMonth = _viewMonth.AddMonths(1); RebuildGrid(); });
            prevBtn.Margin = new Thickness(0, 0, 4, 0);
            nav.Children.Add(prevBtn);
            nav.Children.Add(nextBtn);
            Grid.SetColumn(nav, 1);
            header.Children.Add(nav);

            Grid.SetRow(header, 0);
            layout.Children.Add(header);

            Grid weekdays = new Grid { Margin = new Thickness(0, 0, 0, 3) };
            string[] names = new string[] { "M", "T", "W", "T", "F", "S", "S" };
            for (int i = 0; i < 7; i++)
            {
                weekdays.ColumnDefinitions.Add(new ColumnDefinition());
                TextBlock wt = new TextBlock
                {
                    Text = names[i],
                    Tag = "weekday",
                    FontSize = 9.5,
                    FontFamily = new FontFamily("Segoe UI Semibold"),
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                Grid.SetColumn(wt, i);
                weekdays.Children.Add(wt);
            }
            Grid.SetRow(weekdays, 1);
            layout.Children.Add(weekdays);

            _dayGrid = new Grid();
            for (int c = 0; c < 7; c++) _dayGrid.ColumnDefinitions.Add(new ColumnDefinition());
            for (int r = 0; r < 6; r++) _dayGrid.RowDefinitions.Add(new RowDefinition());
            Grid.SetRow(_dayGrid, 2);
            layout.Children.Add(_dayGrid);

            _notePanel = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 6, 0, 0),
                Visibility = Visibility.Collapsed,
                BorderThickness = new Thickness(1)
            };
            DockPanel nd = new DockPanel();
            _noteDateLabel = new TextBlock
            {
                FontSize = 9.5,
                FontFamily = new FontFamily("Segoe UI Semibold"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            DockPanel.SetDock(_noteDateLabel, Dock.Left);
            Border saveBtn = MakeNavBtn("✓", SaveNote);
            DockPanel.SetDock(saveBtn, Dock.Right);
            _noteInput = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FontSize = 11,
                VerticalContentAlignment = VerticalAlignment.Center,
                Tag = "interactive"
            };
            _noteInput.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { SaveNote(); e.Handled = true; }
                else if (e.Key == Key.Escape) { _notePanel.Visibility = Visibility.Collapsed; e.Handled = true; }
            };
            nd.Children.Add(_noteDateLabel);
            nd.Children.Add(saveBtn);
            nd.Children.Add(_noteInput);
            _notePanel.Child = nd;
            Grid.SetRow(_notePanel, 3);
            layout.Children.Add(_notePanel);

            _root.Children.Add(layout);
        }

        private static Border MakeNavBtn(string glyph, Action onClick)
        {
            Border b = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Cursor = Cursors.Hand,
                Tag = "interactive",
                Background = Brushes.Transparent
            };
            TextBlock tb = new TextBlock
            {
                Text = glyph,
                FontSize = 14,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -1, 0, 0)
            };
            b.Child = tb;
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; if (onClick != null) onClick(); };
            return b;
        }

        private void SaveNote()
        {
            string key = _selectedDate.ToString("yyyy-MM-dd");
            string text = (_noteInput.Text ?? "").Trim();
            if (text.Length == 0) Settings.CalendarNotes.Remove(key);
            else Settings.CalendarNotes[key] = text;
            _notePanel.Visibility = Visibility.Collapsed;
            if (_saveSettingsCallback != null) _saveSettingsCallback();
            RebuildGrid();
        }

        protected override void ApplyThemeAndSettings()
        {
            _monthTitle.Foreground = Theme.TextPrimaryBrush;
            _notePanel.Background = WithAlpha(Theme.TextPrimary, 14);
            _notePanel.BorderBrush = Theme.BorderBrush;
            _noteDateLabel.Foreground = Theme.AccentBrush;
            _noteInput.Foreground = Theme.TextPrimaryBrush;
            _noteInput.CaretBrush = Theme.AccentBrush;

            // Update weekday header & nav glyphs
            Grid layout = (Grid)_root.Children[0];
            Grid header = (Grid)layout.Children[0];
            StackPanel nav = (StackPanel)header.Children[1];
            foreach (UIElement el in nav.Children)
            {
                Border nb = el as Border;
                if (nb != null && nb.Child is TextBlock)
                    ((TextBlock)nb.Child).Foreground = Theme.TextMutedBrush;
            }
            Grid weekdays = (Grid)layout.Children[1];
            foreach (UIElement el in weekdays.Children)
            {
                TextBlock wt = el as TextBlock;
                if (wt != null) wt.Foreground = WithAlpha(Theme.TextMuted, 175);
            }

            RebuildGrid();
        }

        public override void OnSecondTick()
        {
            string tk = DateTime.Today.ToString("yyyy-MM-dd");
            if (tk != _lastTodayKey)
            {
                _lastTodayKey = tk;
                RebuildGrid();
            }
        }

        public void PetTapToday()
        {
            _viewMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            _selectedDate = DateTime.Today;
            RebuildGrid();
        }

        public bool PetTryNibbleDay(Random rng, out Point relCenter)
        {
            relCenter = new Point(0, 0);
            if (_dayGrid == null || _dayGrid.Children.Count == 0) return false;
            System.Collections.Generic.List<FrameworkElement> intact = new System.Collections.Generic.List<FrameworkElement>();
            for (int i = 0; i < _dayGrid.Children.Count; i++)
            {
                FrameworkElement fe = _dayGrid.Children[i] as FrameworkElement;
                if (fe != null && fe.IsVisible && fe.Opacity >= 0.85) intact.Add(fe);
            }
            if (intact.Count == 0) return false;
            FrameworkElement pick = intact[rng != null ? rng.Next(intact.Count) : 0];
            return NibbleElementTemporarily(pick, 18.0, this, out relCenter);
        }

        protected override void OnResized(double width, double height)
        {
            if (width < 40 || height < 40) return;
            _monthTitle.FontSize = Math.Max(11.5, Math.Min(20, Math.Min(width, height) * 0.072) * Math.Min(1.2, FontScale));
            RebuildGrid();
        }

        private void RebuildGrid()
        {
            if (_dayGrid == null) return;
            _monthTitle.Text = _viewMonth.ToString("MMMM yyyy", CultureInfo.InvariantCulture).ToUpperInvariant();
            _dayGrid.Children.Clear();

            int daysInMonth = DateTime.DaysInMonth(_viewMonth.Year, _viewMonth.Month);
            int offset = ((int)_viewMonth.DayOfWeek + 6) % 7; // Monday = 0
            double cellFz = Math.Max(9.0, Math.Min(15, Math.Min(Math.Max(100, ActualWidth), Math.Max(100, ActualHeight)) * 0.052));
            DateTime today = DateTime.Today;

            for (int d = 1; d <= daysInMonth; d++)
            {
                int slot = offset + d - 1;
                int row = slot / 7;
                int col = slot % 7;
                DateTime date = new DateTime(_viewMonth.Year, _viewMonth.Month, d);
                string key = date.ToString("yyyy-MM-dd");
                bool isToday = (date == today);
                bool hasNote = Settings.CalendarNotes != null && Settings.CalendarNotes.ContainsKey(key) && !string.IsNullOrEmpty(Settings.CalendarNotes[key]);

                Border cell = new Border
                {
                    CornerRadius = new CornerRadius(Math.Max(6, cellFz * 0.7)),
                    Background = isToday ? Theme.AccentDimBrush : Brushes.Transparent,
                    BorderBrush = isToday ? WithAlpha(Theme.Accent, 180) : Brushes.Transparent,
                    BorderThickness = new Thickness(isToday ? 1 : 0),
                    Cursor = Cursors.Hand,
                    Tag = "interactive",
                    Margin = new Thickness(1)
                };

                Grid inner = new Grid();
                TextBlock num = new TextBlock
                {
                    Text = d.ToString(),
                    FontSize = cellFz,
                    FontFamily = new FontFamily(isToday ? "Segoe UI Semibold" : "Segoe UI"),
                    Foreground = isToday ? Theme.AccentBrush : Theme.TextPrimaryBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                inner.Children.Add(num);

                if (hasNote)
                {
                    Ellipse dot = new Ellipse
                    {
                        Width = 3.5,
                        Height = 3.5,
                        Fill = Theme.AccentBrush,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Margin = new Thickness(0, 0, 0, 2)
                    };
                    inner.Children.Add(dot);
                }

                cell.Child = inner;
                DateTime captured = date;
                cell.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
                cell.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    _selectedDate = captured;
                    string ck = captured.ToString("yyyy-MM-dd");
                    _noteDateLabel.Text = captured.ToString("d MMM").ToUpperInvariant();
                    string existing = "";
                    if (Settings.CalendarNotes != null && Settings.CalendarNotes.ContainsKey(ck))
                        existing = Settings.CalendarNotes[ck];
                    _noteInput.Text = existing;
                    _notePanel.Visibility = Visibility.Visible;
                    _noteInput.Focus();
                    _noteInput.SelectAll();
                };

                if (ActualHeight > 150 && hasNote)
                    cell.ToolTip = Settings.CalendarNotes[key];

                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, col);
                _dayGrid.Children.Add(cell);
            }
        }
    }
}
