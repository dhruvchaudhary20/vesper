using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace Vesper.Models
{
    public class WidgetLayoutItem
    {
        public string Id { get; set; }
        public string Kind { get; set; }
        public bool Enabled { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double W { get; set; }
        public double H { get; set; }
        public double FontScale { get; set; }
        public bool ShowCard { get; set; }

        public WidgetLayoutItem()
        {
            Id = Guid.NewGuid().ToString("N").Substring(0, 8);
            Kind = "Clock";
            Enabled = true;
            X = 0.05;
            Y = 0.08;
            W = 0.42;
            H = 0.42;
            FontScale = 1.0;
            ShowCard = true;
        }

        public WidgetKind GetKind()
        {
            WidgetKind k;
            if (Enum.TryParse<WidgetKind>(Kind, true, out k))
                return k;
            return WidgetKind.Clock;
        }

        public WidgetLayoutItem Clone()
        {
            return new WidgetLayoutItem
            {
                Id = Id,
                Kind = Kind,
                Enabled = Enabled,
                X = X,
                Y = Y,
                W = W,
                H = H,
                FontScale = FontScale,
                ShowCard = ShowCard
            };
        }
    }

    public class AppSettings
    {
        // Appearance & Theme
        public string ThemeId { get; set; }
        public bool UseCustomAccent { get; set; }
        public string CustomAccentHex { get; set; }
        public bool AutoNightRed { get; set; }
        public int NightStartHour { get; set; }
        public int NightEndHour { get; set; }
        public double DimOpacity { get; set; }
        public bool OledPixelShift { get; set; }
        public double CardCornerRadius { get; set; }
        public double CardOpacity { get; set; }
        public double WidgetSpacing { get; set; }
        public string FontFamilyName { get; set; }
        public string BackgroundStyleName { get; set; }
        public bool ShowSubtleBorders { get; set; }

        // Behavior
        public bool ExitOnMouseMove { get; set; }
        public bool MultiMonitorDimOthers { get; set; }
        public string TargetMonitorDevice { get; set; }
        public bool SnapToGrid { get; set; }

        // Clock
        public string ClockStyleName { get; set; }
        public bool Use24Hour { get; set; }
        public bool ShowSeconds { get; set; }
        public bool ShowDate { get; set; }
        public string WorldCity1Label { get; set; }
        public string WorldCity1TzId { get; set; }
        public string WorldCity2Label { get; set; }
        public string WorldCity2TzId { get; set; }

        // Music & Lyrics
        public bool ShowLyrics { get; set; }
        public bool ShowAlbumArt { get; set; }
        public double AlbumArtDim { get; set; }
        public double AlbumArtThemeMatch { get; set; }
        public double AlbumArtMaxLuminance { get; set; }
        public bool SubtleAlbumGlow { get; set; }
        public bool FetchSyncedLyrics { get; set; }

        // Visualizer
        public string VisualizerStyleName { get; set; }
        public string VisualizerColorModeName { get; set; }
        public int VisualizerBarCount { get; set; }
        public double VisualizerSensitivity { get; set; }
        public double VisualizerSmoothing { get; set; }
        public double VisualizerBarWidth { get; set; }
        public double VisualizerGlow { get; set; }
        public bool VisualizerAutoGain { get; set; }
        public bool VisualizerIdleBreathe { get; set; }
        public bool VisualizerMirror { get; set; }

        // Pomodoro
        public int PomodoroFocusMin { get; set; }
        public int PomodoroShortBreakMin { get; set; }
        public int PomodoroLongBreakMin { get; set; }
        public bool PomodoroPlayChime { get; set; }

        // Weather
        public string WeatherCity { get; set; }
        public double WeatherLat { get; set; }
        public double WeatherLon { get; set; }
        public bool WeatherHasCoords { get; set; }
        public bool WeatherUseFahrenheit { get; set; }

        // System Stats
        public bool StatsShowCpu { get; set; }
        public bool StatsShowRam { get; set; }
        public bool StatsShowDisk { get; set; }
        public bool StatsShowNet { get; set; }
        public bool StatsShowBattery { get; set; }

        // Calendar Notes (yyyy-MM-dd -> note text)
        public Dictionary<string, string> CalendarNotes { get; set; }

        // Active layout preset & items
        public string ActivePreset { get; set; }
        public List<WidgetLayoutItem> Widgets { get; set; }

        public AppSettings()
        {
            ThemeId = "obsidian-warm";
            UseCustomAccent = false;
            CustomAccentHex = "#C49B63";
            AutoNightRed = false;
            NightStartHour = 22;
            NightEndHour = 7;
            DimOpacity = 0.0;
            OledPixelShift = true;
            CardCornerRadius = 24;
            CardOpacity = 0.96;
            WidgetSpacing = 0.0;
            FontFamilyName = "Segoe UI";
            BackgroundStyleName = "SoftVignette";
            ShowSubtleBorders = true;

            ExitOnMouseMove = false;
            MultiMonitorDimOthers = true;
            TargetMonitorDevice = "";
            SnapToGrid = true;

            ClockStyleName = "Flip";
            Use24Hour = false;
            ShowSeconds = false;
            ShowDate = true;
            WorldCity1Label = "LONDON";
            WorldCity1TzId = "GMT Standard Time";
            WorldCity2Label = "TOKYO";
            WorldCity2TzId = "Tokyo Standard Time";

            ShowLyrics = true;
            ShowAlbumArt = true;
            AlbumArtDim = 0.35;
            AlbumArtThemeMatch = 0.58;
            AlbumArtMaxLuminance = 0.68;
            SubtleAlbumGlow = true;
            FetchSyncedLyrics = true;

            VisualizerStyleName = "Bars";
            VisualizerColorModeName = "Accent";
            VisualizerBarCount = 44;
            VisualizerSensitivity = 2.4;
            VisualizerSmoothing = 0.64;
            VisualizerBarWidth = 0.60;
            VisualizerGlow = 0.35;
            VisualizerAutoGain = true;
            VisualizerIdleBreathe = true;
            VisualizerMirror = false;

            PomodoroFocusMin = 25;
            PomodoroShortBreakMin = 5;
            PomodoroLongBreakMin = 15;
            PomodoroPlayChime = true;

            WeatherCity = "";
            WeatherUseFahrenheit = false;

            StatsShowCpu = true;
            StatsShowRam = true;
            StatsShowDisk = true;
            StatsShowNet = true;
            StatsShowBattery = true;

            CalendarNotes = new Dictionary<string, string>();
            ActivePreset = "Vesper Dual";
            Widgets = CreatePreset("Vesper Dual");
        }

        public ClockStyle GetClockStyle()
        {
            ClockStyle s;
            if (Enum.TryParse<ClockStyle>(ClockStyleName, true, out s)) return s;
            return ClockStyle.Flip;
        }

        public VisualizerStyle GetVisualizerStyle()
        {
            VisualizerStyle s;
            if (Enum.TryParse<VisualizerStyle>(VisualizerStyleName, true, out s)) return s;
            return VisualizerStyle.Bars;
        }

        public VisualizerColorMode GetVisualizerColorMode()
        {
            VisualizerColorMode m;
            if (Enum.TryParse<VisualizerColorMode>(VisualizerColorModeName, true, out m)) return m;
            return VisualizerColorMode.Accent;
        }

        public BackgroundStyle GetBackgroundStyle()
        {
            BackgroundStyle b;
            if (Enum.TryParse<BackgroundStyle>(BackgroundStyleName, true, out b)) return b;
            return BackgroundStyle.SoftVignette;
        }

        public ThemePalette GetEffectiveTheme()
        {
            ThemePalette baseTheme;
            bool forcedNight = false;
            if (AutoNightRed)
            {
                int h = DateTime.Now.Hour;
                bool isNight = NightStartHour > NightEndHour
                    ? (h >= NightStartHour || h < NightEndHour)
                    : (h >= NightStartHour && h < NightEndHour);
                if (isNight)
                {
                    baseTheme = ThemePalette.GetById("night-red");
                    forcedNight = true;
                }
                else
                {
                    baseTheme = ThemePalette.GetById(ThemeId);
                }
            }
            else
            {
                baseTheme = ThemePalette.GetById(ThemeId);
            }

            if (!forcedNight && UseCustomAccent && !string.IsNullOrWhiteSpace(CustomAccentHex))
            {
                try
                {
                    System.Windows.Media.Color ac = ThemePalette.FromHex(CustomAccentHex.Trim());
                    return new ThemePalette
                    {
                        Id = baseTheme.Id,
                        Name = baseTheme.Name,
                        Background = baseTheme.Background,
                        Surface = baseTheme.Surface,
                        SurfaceHover = baseTheme.SurfaceHover,
                        Border = baseTheme.Border,
                        TextPrimary = baseTheme.TextPrimary,
                        TextMuted = baseTheme.TextMuted,
                        Accent = ac,
                        AccentDim = System.Windows.Media.Color.FromRgb(
                            (byte)(baseTheme.Background.R + (ac.R - baseTheme.Background.R) * 0.25),
                            (byte)(baseTheme.Background.G + (ac.G - baseTheme.Background.G) * 0.25),
                            (byte)(baseTheme.Background.B + (ac.B - baseTheme.Background.B) * 0.25)),
                        FlipCard = baseTheme.FlipCard,
                        FlipCardEdge = baseTheme.FlipCardEdge
                    };
                }
                catch { }
            }
            return baseTheme;
        }

        public static string[] GetPresetNames()
        {
            return new string[]
            {
                "Vesper Dual",
                "Fliqlo Solo",
                "Clock & Music",
                "Focus Desk",
                "Audio Studio",
                "Full Dashboard"
            };
        }

        public static List<WidgetLayoutItem> CreatePreset(string name)
        {
            List<WidgetLayoutItem> list = new List<WidgetLayoutItem>();

            if (name == "Fliqlo Solo")
            {
                list.Add(Make("clock", WidgetKind.Clock, 0.08, 0.14, 0.84, 0.72, 1.3, false));
                return list;
            }

            if (name == "Clock & Music")
            {
                list.Add(Make("clock", WidgetKind.Clock, 0.04, 0.07, 0.46, 0.56, 1.0, false));
                list.Add(Make("music", WidgetKind.Music, 0.52, 0.07, 0.44, 0.56, 1.0, true));
                list.Add(Make("vis", WidgetKind.Visualizer, 0.04, 0.67, 0.92, 0.25, 1.0, true));
                return list;
            }

            if (name == "Focus Desk")
            {
                list.Add(Make("clock", WidgetKind.Clock, 0.04, 0.06, 0.44, 0.40, 0.95, true));
                list.Add(Make("pomo", WidgetKind.Pomodoro, 0.04, 0.49, 0.44, 0.44, 1.0, true));
                list.Add(Make("cal", WidgetKind.Calendar, 0.50, 0.06, 0.46, 0.48, 1.0, true));
                list.Add(Make("stop", WidgetKind.Stopwatch, 0.50, 0.57, 0.225, 0.36, 0.95, true));
                list.Add(Make("weather", WidgetKind.Weather, 0.74, 0.57, 0.22, 0.36, 0.9, true));
                return list;
            }

            if (name == "Audio Studio")
            {
                list.Add(Make("music", WidgetKind.Music, 0.04, 0.06, 0.52, 0.52, 1.0, true));
                list.Add(Make("clock", WidgetKind.Clock, 0.58, 0.06, 0.38, 0.28, 0.85, true));
                list.Add(Make("stats", WidgetKind.SystemStats, 0.58, 0.37, 0.38, 0.21, 0.95, true));
                list.Add(Make("vis", WidgetKind.Visualizer, 0.04, 0.61, 0.92, 0.33, 1.0, true));
                return list;
            }

            if (name == "Full Dashboard")
            {
                list.Add(Make("clock", WidgetKind.Clock, 0.03, 0.05, 0.36, 0.36, 0.9, true));
                list.Add(Make("music", WidgetKind.Music, 0.41, 0.05, 0.32, 0.52, 0.95, true));
                list.Add(Make("cal", WidgetKind.Calendar, 0.75, 0.05, 0.22, 0.42, 0.9, true));
                list.Add(Make("weather", WidgetKind.Weather, 0.03, 0.44, 0.18, 0.26, 0.9, true));
                list.Add(Make("pomo", WidgetKind.Pomodoro, 0.225, 0.44, 0.165, 0.26, 0.85, true));
                list.Add(Make("stats", WidgetKind.SystemStats, 0.75, 0.50, 0.22, 0.20, 0.9, true));
                list.Add(Make("vis", WidgetKind.Visualizer, 0.03, 0.73, 0.69, 0.22, 1.0, true));
                list.Add(Make("stop", WidgetKind.Stopwatch, 0.75, 0.73, 0.22, 0.22, 0.9, true));
                return list;
            }

            // Default: Vesper Dual
            list.Add(Make("clock", WidgetKind.Clock, 0.04, 0.08, 0.44, 0.54, 1.05, true));
            list.Add(Make("music", WidgetKind.Music, 0.50, 0.08, 0.46, 0.54, 1.0, true));
            list.Add(Make("weather", WidgetKind.Weather, 0.04, 0.65, 0.22, 0.27, 0.95, true));
            list.Add(Make("cal", WidgetKind.Calendar, 0.28, 0.65, 0.20, 0.27, 0.88, true));
            list.Add(Make("vis", WidgetKind.Visualizer, 0.50, 0.65, 0.29, 0.27, 0.95, true));
            list.Add(Make("pomo", WidgetKind.Pomodoro, 0.81, 0.65, 0.15, 0.27, 0.85, true));
            return list;
        }

        private static WidgetLayoutItem Make(string id, WidgetKind kind, double x, double y, double w, double h, double fontScale, bool showCard)
        {
            return new WidgetLayoutItem
            {
                Id = id,
                Kind = kind.ToString(),
                Enabled = true,
                X = x,
                Y = y,
                W = w,
                H = h,
                FontScale = fontScale,
                ShowCard = showCard
            };
        }
    }

    public static class SettingsStore
    {
        public static string SettingsDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Vesper");
            }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(SettingsDir, "settings.json"); }
        }

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    string json = File.ReadAllText(SettingsPath);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    ser.MaxJsonLength = 4 * 1024 * 1024;
                    AppSettings loaded = ser.Deserialize<AppSettings>(json);
                    if (loaded != null)
                    {
                        if (loaded.Widgets == null || loaded.Widgets.Count == 0)
                            loaded.Widgets = AppSettings.CreatePreset("Vesper Dual");
                        if (loaded.CalendarNotes == null)
                            loaded.CalendarNotes = new Dictionary<string, string>();
                        // Safe defaults for newly added settings on older JSON files
                        if (loaded.CardOpacity <= 0.05) loaded.CardOpacity = 0.96;
                        if (loaded.AlbumArtMaxLuminance <= 0.1) loaded.AlbumArtMaxLuminance = 0.68;
                        if (loaded.AlbumArtThemeMatch < 0) loaded.AlbumArtThemeMatch = 0.58;
                        if (loaded.AlbumArtDim < 0) loaded.AlbumArtDim = 0.35;
                        if (loaded.VisualizerBarWidth <= 0.1) loaded.VisualizerBarWidth = 0.60;
                        if (string.IsNullOrEmpty(loaded.FontFamilyName)) loaded.FontFamilyName = "Segoe UI";
                        if (string.IsNullOrEmpty(loaded.BackgroundStyleName)) loaded.BackgroundStyleName = "SoftVignette";
                        if (string.IsNullOrEmpty(loaded.CustomAccentHex)) loaded.CustomAccentHex = "#C49B63";
                        return loaded;
                    }
                }
            }
            catch { }
            return new AppSettings();
        }

        public static void Save(AppSettings settings)
        {
            try
            {
                if (!Directory.Exists(SettingsDir))
                    Directory.CreateDirectory(SettingsDir);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 4 * 1024 * 1024;
                string json = ser.Serialize(settings);
                File.WriteAllText(SettingsPath, json);
            }
            catch { }
        }
    }
}
