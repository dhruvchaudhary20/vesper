using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Vesper.Models;
using Vesper.Services;

namespace Vesper.Widgets
{
    public sealed class MusicWidget : VesperWidgetBase
    {
        private readonly MediaService _media;
        private readonly Action _saveSettingsCallback;
        private readonly Grid _root = new Grid();
        private Border _glowBg;
        private Border _artBorder;
        private Border _artDimOverlay;
        private Image _artImage;
        private TextBlock _artPlaceholder;
        private string _processedArtCacheKey = "";
        private ImageSource _processedArtCache;
        private TextBlock _sourceBadge;
        private TextBlock _titleText;
        private TextBlock _artistText;
        private Border _lyricsBox;
        private TextBlock _lyricPrev, _lyricCurr, _lyricNext;
        private Border _progressTrack;
        private Border _progressFill;
        private TextBlock _timeLeft, _timeRight;
        private Border _btnPrev, _btnPlay, _btnNext, _btnLyrics;
        private TextBlock _playIcon;
        private MediaSnapshot _lastSnap = new MediaSnapshot();

        public override WidgetKind Kind { get { return WidgetKind.Music; } }
        public override string DisplayTitle { get { return "Music"; } }

        public MusicWidget(MediaService media, Action saveSettingsCallback)
        {
            _media = media;
            _saveSettingsCallback = saveSettingsCallback;
            BuildUi();
            Content = _root;
        }

        private void BuildUi()
        {
            _glowBg = new Border { CornerRadius = new CornerRadius(20), IsHitTestVisible = false };
            _root.Children.Add(_glowBg);

            Grid layout = new Grid { Margin = new Thickness(18, 16, 18, 14) };
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Main top section: art + metadata + optional lyrics
            Grid top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _artBorder = new Border
            {
                Width = 96,
                Height = 96,
                CornerRadius = new CornerRadius(14),
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 16, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid artInner = new Grid();
            _artPlaceholder = new TextBlock
            {
                Text = "♪",
                FontSize = 34,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _artImage = new Image { Stretch = Stretch.UniformToFill };
            _artDimOverlay = new Border { IsHitTestVisible = false };
            artInner.Children.Add(_artPlaceholder);
            artInner.Children.Add(_artImage);
            artInner.Children.Add(_artDimOverlay);
            _artBorder.Child = artInner;
            Grid.SetColumn(_artBorder, 0);
            top.Children.Add(_artBorder);

            StackPanel meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _sourceBadge = new TextBlock
            {
                FontFamily = new FontFamily("Segoe UI Semibold"),
                FontSize = 10,
                Margin = new Thickness(0, 0, 0, 4)
            };
            _titleText = new TextBlock
            {
                FontFamily = new FontFamily("Segoe UI Semibold"),
                FontSize = 20,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.NoWrap,
                Text = "Nothing playing"
            };
            _artistText = new TextBlock
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 14,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 8),
                Text = "Spotify · YouTube · VLC"
            };

            _lyricsBox = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(0, 6, 0, 2),
                Visibility = Visibility.Collapsed
            };
            StackPanel lStack = new StackPanel();
            _lyricPrev = new TextBlock { FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 2) };
            _lyricCurr = new TextBlock { FontSize = 13.5, FontFamily = new FontFamily("Segoe UI Semibold"), TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.Wrap, MaxHeight = 40 };
            _lyricNext = new TextBlock { FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) };
            lStack.Children.Add(_lyricPrev);
            lStack.Children.Add(_lyricCurr);
            lStack.Children.Add(_lyricNext);
            _lyricsBox.Child = lStack;

            meta.Children.Add(_sourceBadge);
            meta.Children.Add(_titleText);
            meta.Children.Add(_artistText);
            meta.Children.Add(_lyricsBox);
            Grid.SetColumn(meta, 1);
            top.Children.Add(meta);

            Grid.SetRow(top, 0);
            layout.Children.Add(top);

            // Progress bar
            Grid progRow = new Grid { Margin = new Thickness(0, 12, 0, 10) };
            progRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            progRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            progRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _timeLeft = new TextBlock { FontSize = 10.5, FontFamily = new FontFamily("Consolas"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), Text = "0:00" };
            _timeRight = new TextBlock { FontSize = 10.5, FontFamily = new FontFamily("Consolas"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Text = "0:00" };

            _progressTrack = new Border { Height = 3.5, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center };
            _progressFill = new Border { Height = 3.5, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            _progressTrack.Child = _progressFill;

            Grid.SetColumn(_timeLeft, 0);
            Grid.SetColumn(_progressTrack, 1);
            Grid.SetColumn(_timeRight, 2);
            progRow.Children.Add(_timeLeft);
            progRow.Children.Add(_progressTrack);
            progRow.Children.Add(_timeRight);
            Grid.SetRow(progRow, 1);
            layout.Children.Add(progRow);

            // Controls row
            Grid controls = new Grid();
            controls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            controls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            StackPanel mid = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            _btnPrev = MakeControlCircle("⟨⟨", 32, 11, false, delegate { if (_media != null) _media.SkipPrevious(); });
            _btnPlay = MakeControlCircle("▶", 40, 14, true, delegate { if (_media != null) _media.TogglePlayPause(); });
            _playIcon = (TextBlock)_btnPlay.Child;
            _btnNext = MakeControlCircle("⟩⟩", 32, 11, false, delegate { if (_media != null) _media.SkipNext(); });
            _btnPrev.Margin = new Thickness(0, 0, 12, 0);
            _btnNext.Margin = new Thickness(12, 0, 0, 0);
            mid.Children.Add(_btnPrev);
            mid.Children.Add(_btnPlay);
            mid.Children.Add(_btnNext);
            Grid.SetColumn(mid, 1);
            controls.Children.Add(mid);

            _btnLyrics = MakeLyricsToggle();
            _btnLyrics.HorizontalAlignment = HorizontalAlignment.Right;
            _btnLyrics.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_btnLyrics, 2);
            controls.Children.Add(_btnLyrics);

            Grid.SetRow(controls, 2);
            layout.Children.Add(controls);

            _root.Children.Add(layout);
        }

        private Border MakeControlCircle(string glyph, double size, double fontSize, bool primary, Action onClick)
        {
            Border b = new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(size / 2.0),
                Cursor = Cursors.Hand,
                Tag = "interactive",
                BorderThickness = new Thickness(1)
            };
            TextBlock tb = new TextBlock
            {
                Text = glyph,
                FontSize = fontSize,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            b.Child = tb;
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            b.MouseEnter += delegate { b.Opacity = 0.85; };
            b.MouseLeave += delegate { b.Opacity = 1.0; };
            return b;
        }

        private Border MakeLyricsToggle()
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(9, 4, 9, 4),
                Cursor = Cursors.Hand,
                Tag = "interactive",
                BorderThickness = new Thickness(1)
            };
            TextBlock tb = new TextBlock
            {
                Text = "LYRICS",
                FontSize = 9.5,
                FontFamily = new FontFamily("Segoe UI Semibold")
            };
            b.Child = tb;
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                Settings.ShowLyrics = !Settings.ShowLyrics;
                ApplyLyricsToggleVisual();
                RefreshView(_lastSnap);
                if (_saveSettingsCallback != null) _saveSettingsCallback();
            };
            return b;
        }

        public bool PetIsPlayButtonPopped { get; private set; }

        public bool PetTryNibbleLyrics(out Point relCenter)
        {
            return NibbleElementTemporarily(_btnLyrics, 18.0, this, out relCenter);
        }

        public bool PetTryGetProgressLine(out Rect relRect)
        {
            relRect = Rect.Empty;
            if (_progressTrack == null || !_progressTrack.IsVisible || _progressTrack.ActualWidth < 30) return false;
            try
            {
                Point tl = _progressTrack.TranslatePoint(new Point(0, 0), this);
                relRect = new Rect(tl.X, tl.Y, _progressTrack.ActualWidth, Math.Max(4.0, _progressTrack.ActualHeight));
                return true;
            }
            catch { return false; }
        }

        public bool PetTryGetPlayButtonRect(out Point relCenter, out double diameter, out bool isPlaying)
        {
            relCenter = new Point(0, 0);
            diameter = 40;
            isPlaying = (_lastSnap != null && _lastSnap.IsPlaying);
            if (PetIsPlayButtonPopped || _btnPlay == null || !_btnPlay.IsVisible || _btnPlay.Opacity < 0.8) return false;
            try
            {
                Point tl = _btnPlay.TranslatePoint(new Point(0, 0), this);
                diameter = Math.Max(28, _btnPlay.ActualWidth);
                relCenter = new Point(tl.X + _btnPlay.ActualWidth * 0.5, tl.Y + _btnPlay.ActualHeight * 0.5);
                return true;
            }
            catch { return false; }
        }

        public bool PetTryPopPlayButton(out Point relCenter, out double diameter, out bool isPlaying)
        {
            relCenter = new Point(0, 0);
            diameter = 40;
            isPlaying = (_lastSnap != null && _lastSnap.IsPlaying);
            if (PetIsPlayButtonPopped || _btnPlay == null || !_btnPlay.IsVisible || _btnPlay.Opacity < 0.8) return false;
            try
            {
                Point tl = _btnPlay.TranslatePoint(new Point(0, 0), this);
                diameter = Math.Max(28, _btnPlay.ActualWidth);
                relCenter = new Point(tl.X + _btnPlay.ActualWidth * 0.5, tl.Y + _btnPlay.ActualHeight * 0.5);
                PetIsPlayButtonPopped = true;
                _btnPlay.IsHitTestVisible = false;
                _btnPlay.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.18, TimeSpan.FromMilliseconds(120)));
                return true;
            }
            catch { return false; }
        }

        public void PetRestorePlayButton()
        {
            if (!PetIsPlayButtonPopped || _btnPlay == null) return;
            PetIsPlayButtonPopped = false;
            _btnPlay.IsHitTestVisible = true;
            _btnPlay.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1.0, TimeSpan.FromMilliseconds(260)));
        }

        private void ApplyLyricsToggleVisual()
        {
            if (_btnLyrics == null) return;
            TextBlock tb = (TextBlock)_btnLyrics.Child;
            if (Settings.ShowLyrics)
            {
                _btnLyrics.Background = Theme.AccentDimBrush;
                _btnLyrics.BorderBrush = WithAlpha(Theme.Accent, 140);
                tb.Foreground = Theme.AccentBrush;
            }
            else
            {
                _btnLyrics.Background = WithAlpha(Theme.TextPrimary, 14);
                _btnLyrics.BorderBrush = Theme.BorderBrush;
                tb.Foreground = Theme.TextMutedBrush;
            }
        }

        protected override void ApplyThemeAndSettings()
        {
            _glowBg.CornerRadius = new CornerRadius(Settings.CardCornerRadius);
            _artBorder.Background = Theme.FlipCardBrush;
            _artBorder.BorderBrush = Theme.BorderBrush;
            _artBorder.BorderThickness = new Thickness(1);
            _artBorder.Visibility = Settings.ShowAlbumArt ? Visibility.Visible : Visibility.Collapsed;
            _artPlaceholder.Foreground = WithAlpha(Theme.TextMuted, 120);
            _artDimOverlay.Background = WithAlpha(Theme.Background, (byte)Math.Max(0, Math.Min(210, Settings.AlbumArtDim * 255.0)));
            _processedArtCacheKey = "";

            _sourceBadge.Foreground = Theme.AccentBrush;
            _titleText.Foreground = Theme.TextPrimaryBrush;
            _artistText.Foreground = Theme.TextMutedBrush;
            _lyricPrev.Foreground = WithAlpha(Theme.TextMuted, 120);
            _lyricCurr.Foreground = Theme.TextPrimaryBrush;
            _lyricNext.Foreground = WithAlpha(Theme.TextMuted, 120);
            _timeLeft.Foreground = Theme.TextMutedBrush;
            _timeRight.Foreground = Theme.TextMutedBrush;
            _progressTrack.Background = WithAlpha(Theme.TextPrimary, 26);
            _progressFill.Background = Theme.AccentBrush;

            StyleCircle(_btnPrev, false);
            StyleCircle(_btnPlay, true);
            StyleCircle(_btnNext, false);
            ApplyLyricsToggleVisual();
            RefreshView(_lastSnap);
        }

        private void StyleCircle(Border b, bool primary)
        {
            if (b == null) return;
            TextBlock tb = (TextBlock)b.Child;
            if (primary)
            {
                b.Background = Theme.AccentDimBrush;
                b.BorderBrush = WithAlpha(Theme.Accent, 150);
                tb.Foreground = Theme.AccentBrush;
            }
            else
            {
                b.Background = WithAlpha(Theme.TextPrimary, 14);
                b.BorderBrush = Theme.BorderBrush;
                tb.Foreground = Theme.TextPrimaryBrush;
            }
        }

        protected override void OnResized(double width, double height)
        {
            if (width < 80 || height < 60) return;
            bool showArt = Settings.ShowAlbumArt && width > 240 && height > 120;
            _artBorder.Visibility = showArt ? Visibility.Visible : Visibility.Collapsed;

            double artSize = Math.Max(64, Math.Min(180, Math.Min(height * 0.56, width * 0.34)));
            _artBorder.Width = artSize;
            _artBorder.Height = artSize;
            _artBorder.CornerRadius = new CornerRadius(Math.Max(10, artSize * 0.12));

            double s = Math.Min(1.25, Math.Max(0.75, FontScale));
            _titleText.FontSize = Math.Max(14, Math.Min(28, height * 0.088) * s);
            _artistText.FontSize = Math.Max(11, Math.Min(18, height * 0.056) * s);
            _lyricCurr.FontSize = Math.Max(11.5, Math.Min(17, height * 0.05) * s);
            _lyricPrev.FontSize = Math.Max(10, _lyricCurr.FontSize * 0.85);
            _lyricNext.FontSize = _lyricPrev.FontSize;

            RefreshProgress(_lastSnap);
        }

        public override void OnMediaUpdated(MediaSnapshot snap)
        {
            _lastSnap = snap ?? new MediaSnapshot();
            RefreshView(_lastSnap);
        }

        public override void OnFastTick()
        {
            if (_lastSnap != null && _lastSnap.HasSession && _lastSnap.IsPlaying)
            {
                RefreshProgress(_lastSnap);
                if (Settings.ShowLyrics && _lastSnap.SyncedLyrics != null && _lastSnap.SyncedLyrics.Count > 0)
                    RefreshLyricLine(_lastSnap);
            }
        }

        private void RefreshView(MediaSnapshot snap)
        {
            if (snap == null || !snap.HasSession)
            {
                _sourceBadge.Text = "MEDIA";
                _titleText.Text = "Nothing playing";
                _artistText.Text = "Spotify · YouTube · VLC";
                _artImage.Source = null;
                _artPlaceholder.Visibility = Visibility.Visible;
                _playIcon.Text = "▶";
                _lyricsBox.Visibility = Visibility.Collapsed;
                _glowBg.Background = Brushes.Transparent;
                _timeLeft.Text = "0:00";
                _timeRight.Text = "0:00";
                _progressFill.Width = 0;
                return;
            }

            _sourceBadge.Text = string.IsNullOrEmpty(snap.SourceApp) ? "NOW PLAYING" : snap.SourceApp.ToUpperInvariant();
            _titleText.Text = snap.Title;
            _artistText.Text = string.IsNullOrEmpty(snap.Artist) ? snap.Album : snap.Artist;
            _playIcon.Text = snap.IsPlaying ? "⏸" : "▶";

            if (snap.Thumbnail != null)
            {
                _artImage.Source = GetThemeMatchedArt(snap.TrackKey, snap.Thumbnail);
                _artPlaceholder.Visibility = Visibility.Collapsed;
            }
            else
            {
                _artImage.Source = null;
                _artPlaceholder.Visibility = Visibility.Visible;
            }

            // Very soft, eye-safe album ambient glow only if enabled and not Night Red
            if (Settings.SubtleAlbumGlow && snap.HasDominantColor && Theme.Id != "night-red")
            {
                Color c = snap.DominantColor;
                RadialGradientBrush rg = new RadialGradientBrush(
                    Color.FromArgb(30, c.R, c.G, c.B),
                    Color.FromArgb(0, c.R, c.G, c.B));
                rg.GradientOrigin = new Point(0.18, 0.35);
                rg.Center = new Point(0.18, 0.35);
                rg.RadiusX = 0.9;
                rg.RadiusY = 0.9;
                _glowBg.Background = rg;
            }
            else
            {
                _glowBg.Background = Brushes.Transparent;
            }

            bool showLyrics = Settings.ShowLyrics && Settings.FetchSyncedLyrics;
            if (showLyrics)
            {
                _lyricsBox.Visibility = Visibility.Visible;
                RefreshLyricLine(snap);
            }
            else
            {
                _lyricsBox.Visibility = Visibility.Collapsed;
            }

            RefreshProgress(snap);
        }

        private void RefreshLyricLine(MediaSnapshot snap)
        {
            if (snap.SyncedLyrics != null && snap.SyncedLyrics.Count > 0)
            {
                TimeSpan pos = snap.GetLivePosition();
                int idx = -1;
                for (int i = 0; i < snap.SyncedLyrics.Count; i++)
                {
                    if (snap.SyncedLyrics[i].Time <= pos) idx = i;
                    else break;
                }
                _lyricPrev.Text = (idx > 0) ? snap.SyncedLyrics[idx - 1].Text : "";
                _lyricCurr.Text = (idx >= 0) ? snap.SyncedLyrics[idx].Text : "· · ·";
                _lyricNext.Text = (idx + 1 < snap.SyncedLyrics.Count) ? snap.SyncedLyrics[idx + 1].Text : "";
            }
            else
            {
                _lyricPrev.Text = "";
                _lyricCurr.Text = string.IsNullOrEmpty(snap.LyricsStatus) ? "" : snap.LyricsStatus;
                _lyricNext.Text = "";
            }
        }

        private void RefreshProgress(MediaSnapshot snap)
        {
            if (snap == null || !snap.HasSession || snap.Duration <= TimeSpan.Zero)
            {
                _progressFill.Width = 0;
                _timeLeft.Text = "0:00";
                _timeRight.Text = "0:00";
                return;
            }
            TimeSpan live = snap.GetLivePosition();
            double frac = Math.Max(0.0, Math.Min(1.0, live.TotalSeconds / snap.Duration.TotalSeconds));
            double trackW = _progressTrack.ActualWidth;
            if (trackW > 4)
                _progressFill.Width = trackW * frac;
            _timeLeft.Text = FormatTime(live);
            _timeRight.Text = FormatTime(snap.Duration);
        }

        private ImageSource GetThemeMatchedArt(string trackKey, ImageSource raw)
        {
            BitmapSource bs = raw as BitmapSource;
            if (bs == null) return raw;

            double match = Math.Max(0.0, Math.Min(1.0, Settings.AlbumArtThemeMatch));
            if (Theme.Id == "night-red") match = Math.Max(match, 0.92);

            // Cap maximum luminance to never shine brighter than the active theme's text element
            double themeTextLuma = (0.299 * Theme.TextPrimary.R + 0.587 * Theme.TextPrimary.G + 0.114 * Theme.TextPrimary.B) / 255.0;
            double maxLuma = Math.Max(0.22, Math.Min(0.88, Math.Min(Settings.AlbumArtMaxLuminance, themeTextLuma * 0.92)));

            string key = (trackKey ?? "") + "|" + Theme.Id + "|" + Theme.Accent + "|" + Math.Round(match, 2) + "|" + Math.Round(maxLuma, 2);
            if (key == _processedArtCacheKey && _processedArtCache != null)
                return _processedArtCache;

            try
            {
                FormatConvertedBitmap src = new FormatConvertedBitmap(bs, PixelFormats.Bgra32, null, 0);
                int w = src.PixelWidth;
                int h = src.PixelHeight;
                int stride = w * 4;
                byte[] px = new byte[stride * h];
                src.CopyPixels(px, stride, 0);

                Color bg = Theme.Surface;
                Color fg = Theme.TextPrimary;
                Color ac = Theme.Accent;

                for (int i = 0; i < px.Length; i += 4)
                {
                    double b = px[i] / 255.0;
                    double g = px[i + 1] / 255.0;
                    double r = px[i + 2] / 255.0;

                    double luma = 0.299 * r + 0.587 * g + 0.114 * b;
                    // Gentle contrast toe + soft luminance ceiling so white covers turn velvety & calm
                    double clampedLuma = Math.Pow(luma, 1.12) * maxLuma;

                    // Duotone theme remap (dark shadows -> Surface, brights -> subtle TextPrimary/Accent blend)
                    double tr = (bg.R + (fg.R * 0.72 + ac.R * 0.28 - bg.R) * (clampedLuma / Math.Max(0.1, maxLuma))) / 255.0;
                    double tg = (bg.G + (fg.G * 0.72 + ac.G * 0.28 - bg.G) * (clampedLuma / Math.Max(0.1, maxLuma))) / 255.0;
                    double tb = (bg.B + (fg.B * 0.72 + ac.B * 0.28 - bg.B) * (clampedLuma / Math.Max(0.1, maxLuma))) / 255.0;

                    // Scale original pixel down to clampedLuma too, gently desaturated
                    double lumScale = luma > 0.001 ? (clampedLuma / luma) : 0.0;
                    double or = Math.Min(maxLuma * 1.1, r * lumScale);
                    double og = Math.Min(maxLuma * 1.1, g * lumScale);
                    double ob = Math.Min(maxLuma * 1.1, b * lumScale);
                    double om = (or + og + ob) / 3.0;
                    or = or * 0.72 + om * 0.28;
                    og = og * 0.72 + om * 0.28;
                    ob = ob * 0.72 + om * 0.28;

                    double fr = or * (1.0 - match) + tr * match;
                    double fgv = og * (1.0 - match) + tg * match;
                    double fb = ob * (1.0 - match) + tb * match;

                    px[i] = (byte)Math.Max(0, Math.Min(255, fb * 255.0));
                    px[i + 1] = (byte)Math.Max(0, Math.Min(255, fgv * 255.0));
                    px[i + 2] = (byte)Math.Max(0, Math.Min(255, fr * 255.0));
                }

                WriteableBitmap wb = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
                wb.WritePixels(new Int32Rect(0, 0, w, h), px, stride, 0);
                wb.Freeze();
                _processedArtCacheKey = key;
                _processedArtCache = wb;
                return wb;
            }
            catch
            {
                return raw;
            }
        }

        private static string FormatTime(TimeSpan t)
        {
            if (t.TotalHours >= 1)
                return ((int)t.TotalHours) + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00");
            return ((int)t.TotalMinutes) + ":" + t.Seconds.ToString("00");
        }
    }
}
