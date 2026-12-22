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
        public int Page { get; set; }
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
            Page = 0;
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
                Page = Page,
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

        // Virtual Pet & Cozy Room
        public PetState Pet { get; set; }
        public bool PetAutoCare { get; set; }
        public bool PetSyncWeather { get; set; }
        public bool PetReactToMusic { get; set; }
        public bool PetShowControlsAlways { get; set; }
        public bool PetShowStatsMini { get; set; }
        public bool PetFreeRoam { get; set; }
        public bool PetInteractClock { get; set; }
        public bool PetInteractMusic { get; set; }
        public bool PetInteractPomodoro { get; set; }
        public bool PetInteractVisualizer { get; set; }
        public bool PetInteractCalendar { get; set; }
        public bool PetInteractWeather { get; set; }
        public bool PetInteractStopwatch { get; set; }
        public bool PetInteractStats { get; set; }
        public bool PetInteractionsInitialized { get; set; }

        // Multi-page layout, active preset & items
        public int PageCount { get; set; }
        public int ActivePage { get; set; }
        public List<string> PageNames { get; set; }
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
            Pet = new PetState();
            PetAutoCare = false;
            PetSyncWeather = true;
            PetReactToMusic = true;
            PetShowControlsAlways = false;
            PetShowStatsMini = true;
            PetFreeRoam = false;
            PetInteractClock = true;
            PetInteractMusic = true;
            PetInteractPomodoro = true;
            PetInteractVisualizer = true;
            PetInteractCalendar = true;
            PetInteractWeather = true;
            PetInteractStopwatch = true;
            PetInteractStats = true;
            PetInteractionsInitialized = true;

            PageCount = 1;
            ActivePage = 0;
            PageNames = new List<string> { "Page 1" };
            ActivePreset = "Vesper Dual";
            Widgets = CreatePreset("Vesper Dual", 0);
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
                "Cozy Studio",
                "Cozy Room",
                "Vesper Dual",
                "Fliqlo Solo",
                "Clock & Music",
                "Focus Desk",
                "Audio Studio",
                "Full Dashboard"
            };
        }

        public void EnsurePages()
        {
            if (Widgets == null) Widgets = new List<WidgetLayoutItem>();
            int maxItemPage = 0;
            for (int i = 0; i < Widgets.Count; i++)
            {
                if (Widgets[i].Page < 0) Widgets[i].Page = 0;
                if (Widgets[i].Page > maxItemPage) maxItemPage = Widgets[i].Page;
            }
            if (PageCount < 1) PageCount = Math.Max(1, maxItemPage + 1);
            if (maxItemPage >= PageCount) PageCount = maxItemPage + 1;
            if (PageNames == null) PageNames = new List<string>();
            while (PageNames.Count < PageCount)
                PageNames.Add("Page " + (PageNames.Count + 1));
            if (PageNames.Count > PageCount)
                PageNames.RemoveRange(PageCount, PageNames.Count - PageCount);
            if (ActivePage < 0) ActivePage = 0;
            if (ActivePage >= PageCount) ActivePage = PageCount - 1;
        }

        public string GetPageName(int page)
        {
            EnsurePages();
            if (page >= 0 && page < PageNames.Count && !string.IsNullOrWhiteSpace(PageNames[page]))
                return PageNames[page];
            return "Page " + (page + 1);
        }

        public void SetPresetForPage(int page, string presetName)
        {
            EnsurePages();
            page = Math.Max(0, Math.Min(PageCount - 1, page));
            for (int i = Widgets.Count - 1; i >= 0; i--)
            {
                if (Widgets[i].Page == page)
                    Widgets.RemoveAt(i);
            }
            Widgets.AddRange(CreatePreset(presetName, page));
            if (page == ActivePage) ActivePreset = presetName;
        }

        public int AddPage()
        {
            EnsurePages();
            int idx = PageCount;
            PageCount++;
            PageNames.Add("Page " + (idx + 1));
            return idx;
        }

        public bool RemovePage(int page)
        {
            EnsurePages();
            if (PageCount <= 1 || page < 0 || page >= PageCount) return false;
            for (int i = Widgets.Count - 1; i >= 0; i--)
            {
                if (Widgets[i].Page == page) Widgets.RemoveAt(i);
                else if (Widgets[i].Page > page) Widgets[i].Page--;
            }
            PageNames.RemoveAt(page);
            PageCount--;
            if (ActivePage >= PageCount) ActivePage = PageCount - 1;
            return true;
        }

        public static List<WidgetLayoutItem> CreatePreset(string name)
        {
            return CreatePreset(name, 0);
        }

        public static List<WidgetLayoutItem> CreatePreset(string name, int page)
        {
            List<WidgetLayoutItem> list = new List<WidgetLayoutItem>();
            string pfx = (page == 0) ? "" : ("p" + page + "_");

            if (name == "Cozy Studio")
            {
                list.Add(Make(pfx + "music", WidgetKind.Music, page, 0.020, 0.026, 0.298, 0.474, 0.92, true));
                list.Add(Make(pfx + "clock", WidgetKind.Clock, page, 0.340, 0.045, 0.292, 0.455, 0.95, false));
                list.Add(Make(pfx + "weather", WidgetKind.Weather, page, 0.656, 0.026, 0.146, 0.288, 0.88, true));
                list.Add(Make(pfx + "pomo", WidgetKind.Pomodoro, page, 0.818, 0.026, 0.162, 0.288, 0.90, true));
                list.Add(Make(pfx + "cal", WidgetKind.Calendar, page, 0.656, 0.342, 0.324, 0.262, 0.88, true));
                list.Add(Make(pfx + "pet", WidgetKind.Pet, page, 0.020, 0.525, 0.598, 0.435, 1.00, true));
                list.Add(Make(pfx + "vis", WidgetKind.Visualizer, page, 0.638, 0.625, 0.342, 0.335, 0.95, true));
                return list;
            }

            if (name == "Cozy Room")
            {
                list.Add(Make(pfx + "pet", WidgetKind.Pet, page, 0.03, 0.05, 0.72, 0.90, 1.0, true));
                list.Add(Make(pfx + "clock", WidgetKind.Clock, page, 0.77, 0.05, 0.20, 0.26, 0.82, true));
                list.Add(Make(pfx + "weather", WidgetKind.Weather, page, 0.77, 0.34, 0.20, 0.26, 0.88, true));
                list.Add(Make(pfx + "music", WidgetKind.Music, page, 0.77, 0.63, 0.20, 0.32, 0.82, true));
                return list;
            }

            if (name == "Fliqlo Solo")
            {
                list.Add(Make(pfx + "clock", WidgetKind.Clock, page, 0.08, 0.14, 0.84, 0.72, 1.3, false));
                return list;
            }

            if (name == "Clock & Music")
            {
                list.Add(Make(pfx + "clock", WidgetKind.Clock, page, 0.04, 0.07, 0.46, 0.56, 1.0, false));
                list.Add(Make(pfx + "music", WidgetKind.Music, page, 0.52, 0.07, 0.44, 0.56, 1.0, true));
                list.Add(Make(pfx + "vis", WidgetKind.Visualizer, page, 0.04, 0.67, 0.92, 0.25, 1.0, true));
                return list;
            }

            if (name == "Focus Desk")
            {
                list.Add(Make(pfx + "clock", WidgetKind.Clock, page, 0.04, 0.06, 0.44, 0.40, 0.95, true));
                list.Add(Make(pfx + "pomo", WidgetKind.Pomodoro, page, 0.04, 0.49, 0.44, 0.44, 1.0, true));
                list.Add(Make(pfx + "cal", WidgetKind.Calendar, page, 0.50, 0.06, 0.46, 0.48, 1.0, true));
                list.Add(Make(pfx + "stop", WidgetKind.Stopwatch, page, 0.50, 0.57, 0.225, 0.36, 0.95, true));
                list.Add(Make(pfx + "weather", WidgetKind.Weather, page, 0.74, 0.57, 0.22, 0.36, 0.9, true));
                return list;
            }

            if (name == "Audio Studio")
            {
                list.Add(Make(pfx + "music", WidgetKind.Music, page, 0.04, 0.06, 0.52, 0.52, 1.0, true));
                list.Add(Make(pfx + "clock", WidgetKind.Clock, page, 0.58, 0.06, 0.38, 0.28, 0.85, true));
                list.Add(Make(pfx + "stats", WidgetKind.SystemStats, page, 0.58, 0.37, 0.38, 0.21, 0.95, true));
                list.Add(Make(pfx + "vis", WidgetKind.Visualizer, page, 0.04, 0.61, 0.92, 0.33, 1.0, true));
                return list;
            }

            if (name == "Full Dashboard")
            {
                list.Add(Make(pfx + "clock", WidgetKind.Clock, page, 0.03, 0.05, 0.36, 0.36, 0.9, true));
                list.Add(Make(pfx + "music", WidgetKind.Music, page, 0.41, 0.05, 0.32, 0.52, 0.95, true));
                list.Add(Make(pfx + "cal", WidgetKind.Calendar, page, 0.75, 0.05, 0.22, 0.42, 0.9, true));
                list.Add(Make(pfx + "weather", WidgetKind.Weather, page, 0.03, 0.44, 0.18, 0.26, 0.9, true));
                list.Add(Make(pfx + "pomo", WidgetKind.Pomodoro, page, 0.225, 0.44, 0.165, 0.26, 0.85, true));
                list.Add(Make(pfx + "stats", WidgetKind.SystemStats, page, 0.75, 0.50, 0.22, 0.20, 0.9, true));
                list.Add(Make(pfx + "vis", WidgetKind.Visualizer, page, 0.03, 0.73, 0.69, 0.22, 1.0, true));
                list.Add(Make(pfx + "stop", WidgetKind.Stopwatch, page, 0.75, 0.73, 0.22, 0.22, 0.9, true));
                return list;
            }

            // Default: Vesper Dual
            list.Add(Make(pfx + "clock", WidgetKind.Clock, page, 0.04, 0.08, 0.44, 0.54, 1.05, true));
            list.Add(Make(pfx + "music", WidgetKind.Music, page, 0.50, 0.08, 0.46, 0.54, 1.0, true));
            list.Add(Make(pfx + "weather", WidgetKind.Weather, page, 0.04, 0.65, 0.22, 0.27, 0.95, true));
            list.Add(Make(pfx + "cal", WidgetKind.Calendar, page, 0.28, 0.65, 0.20, 0.27, 0.88, true));
            list.Add(Make(pfx + "vis", WidgetKind.Visualizer, page, 0.50, 0.65, 0.29, 0.27, 0.95, true));
            list.Add(Make(pfx + "pomo", WidgetKind.Pomodoro, page, 0.81, 0.65, 0.15, 0.27, 0.85, true));
            return list;
        }

        private static WidgetLayoutItem Make(string id, WidgetKind kind, int page, double x, double y, double w, double h, double fontScale, bool showCard)
        {
            return new WidgetLayoutItem
            {
                Id = id,
                Kind = kind.ToString(),
                Page = page,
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
                        if (loaded.Pet == null) loaded.Pet = new PetState();
                        if (!loaded.Pet.BowlLevelsInitialized)
                        {
                            loaded.Pet.FoodBowlLevel = 82;
                            loaded.Pet.WaterBowlLevel = 84;
                            loaded.Pet.BowlLevelsInitialized = true;
                        }
                        if (!loaded.PetInteractionsInitialized)
                        {
                            loaded.PetInteractClock = true;
                            loaded.PetInteractMusic = true;
                            loaded.PetInteractPomodoro = true;
                            loaded.PetInteractVisualizer = true;
                            loaded.PetInteractCalendar = true;
                            loaded.PetInteractWeather = true;
                            loaded.PetInteractStopwatch = true;
                            loaded.PetInteractStats = true;
                            loaded.PetInteractionsInitialized = true;
                        }
                        if (string.Equals(loaded.Pet.SpeciesName, "Chihuahua", StringComparison.OrdinalIgnoreCase))
                            loaded.Pet.SpeciesName = PetSpecies.Dog.ToString();
                        loaded.EnsurePages();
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
