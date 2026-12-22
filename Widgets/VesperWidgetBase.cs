using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Vesper.Models;

namespace Vesper.Widgets
{
    public abstract class VesperWidgetBase : UserControl
    {
        protected ThemePalette Theme { get; private set; }
        protected AppSettings Settings { get; private set; }
        protected double FontScale { get; private set; }

        public abstract WidgetKind Kind { get; }
        public abstract string DisplayTitle { get; }

        protected VesperWidgetBase()
        {
            Theme = ThemePalette.GetById("obsidian-warm");
            Settings = new AppSettings();
            FontScale = 1.0;
            Background = Brushes.Transparent;
            SizeChanged += OnWidgetSizeChanged;
        }

        public virtual void Configure(ThemePalette theme, AppSettings settings, double fontScale)
        {
            Theme = theme;
            Settings = settings;
            FontScale = fontScale > 0.3 ? fontScale : 1.0;
            ApplyThemeAndSettings();
            OnResized(ActualWidth, ActualHeight);
        }

        public virtual void OnFastTick() { }
        public virtual void OnSecondTick() { }
        public virtual void OnMediaUpdated(MediaSnapshot snap) { }
        public virtual void OnWeatherUpdated(WeatherData data) { }
        public virtual void OnStatsUpdated(SystemStatsSnapshot stats) { }

        protected abstract void ApplyThemeAndSettings();
        protected virtual void OnResized(double width, double height) { }

        private void OnWidgetSizeChanged(object sender, SizeChangedEventArgs e)
        {
            OnResized(e.NewSize.Width, e.NewSize.Height);
        }

        protected static Border MakePillButton(string text, ThemePalette theme, double fontSize, Action onClick, bool isPrimary)
        {
            Border b = new Border();
            b.CornerRadius = new CornerRadius(fontSize * 0.9);
            b.Padding = new Thickness(fontSize * 0.9, fontSize * 0.38, fontSize * 0.9, fontSize * 0.38);
            b.Cursor = Cursors.Hand;
            b.Tag = isPrimary ? "interactive-primary" : "interactive";
            b.Background = isPrimary ? theme.AccentDimBrush : new SolidColorBrush(Color.FromArgb(24, theme.TextPrimary.R, theme.TextPrimary.G, theme.TextPrimary.B));
            b.BorderThickness = new Thickness(1);
            b.BorderBrush = isPrimary ? theme.AccentBrush : new SolidColorBrush(Color.FromArgb(30, theme.TextPrimary.R, theme.TextPrimary.G, theme.TextPrimary.B));

            TextBlock tb = new TextBlock();
            tb.Text = text;
            tb.FontSize = fontSize;
            tb.FontFamily = new FontFamily("Segoe UI Semibold");
            tb.Foreground = isPrimary ? theme.AccentBrush : theme.TextPrimaryBrush;
            tb.HorizontalAlignment = HorizontalAlignment.Center;
            tb.VerticalAlignment = VerticalAlignment.Center;
            b.Child = tb;

            b.MouseEnter += delegate
            {
                b.Background = isPrimary
                    ? new SolidColorBrush(Color.FromArgb(90, theme.Accent.R, theme.Accent.G, theme.Accent.B))
                    : new SolidColorBrush(Color.FromArgb(44, theme.TextPrimary.R, theme.TextPrimary.G, theme.TextPrimary.B));
            };
            b.MouseLeave += delegate
            {
                b.Background = isPrimary
                    ? theme.AccentDimBrush
                    : new SolidColorBrush(Color.FromArgb(24, theme.TextPrimary.R, theme.TextPrimary.G, theme.TextPrimary.B));
            };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
            };
            return b;
        }

        public static bool IsInteractiveElement(DependencyObject source)
        {
            DependencyObject cur = source;
            while (cur != null)
            {
                FrameworkElement fe = cur as FrameworkElement;
                if (fe != null)
                {
                    if (fe is Button || fe is TextBox || fe is ComboBox || fe is Slider || fe is CheckBox)
                        return true;
                    string tag = fe.Tag as string;
                    if (tag != null && tag.StartsWith("interactive"))
                        return true;
                }
                cur = VisualTreeHelper.GetParent(cur);
            }
            return false;
        }

        protected static bool NibbleElementTemporarily(FrameworkElement el, double restoreSeconds, FrameworkElement relativeTo, out Point relCenter)
        {
            relCenter = new Point(0, 0);
            if (el == null || !el.IsVisible || el.Opacity < 0.85) return false;
            try
            {
                if (relativeTo != null && el.ActualWidth > 1 && el.ActualHeight > 1)
                {
                    Point topLeft = el.TranslatePoint(new Point(0, 0), relativeTo);
                    relCenter = new Point(topLeft.X + el.ActualWidth * 0.5, topLeft.Y + el.ActualHeight * 0.5);
                }
            }
            catch { }

            el.IsHitTestVisible = false;
            el.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.0, TimeSpan.FromMilliseconds(220)));

            System.Windows.Threading.DispatcherTimer restore = new System.Windows.Threading.DispatcherTimer();
            restore.Interval = TimeSpan.FromSeconds(Math.Max(6.0, restoreSeconds));
            restore.Tick += delegate
            {
                restore.Stop();
                el.IsHitTestVisible = true;
                el.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1.0, TimeSpan.FromMilliseconds(520)));
            };
            restore.Start();
            return true;
        }

        protected static Brush WithAlpha(Color c, byte alpha)
        {
            SolidColorBrush b = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
            b.Freeze();
            return b;
        }
    }
}
