using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace Vesper.Models
{
    public enum WidgetKind
    {
        Clock,
        Music,
        Visualizer,
        Calendar,
        Pomodoro,
        Stopwatch,
        Weather,
        SystemStats,
        Pet
    }

    public enum PetSpecies
    {
        Cat,
        Dog,
        Bird,
        GuineaPig,
        Rabbit
    }

    public enum PetCoat
    {
        Cream,
        AshGray,
        Cinnamon,
        Espresso,
        Charcoal,
        ThemeAccent
    }

    public enum ClockStyle
    {
        Flip,
        Stacked,
        Analog,
        Minimal,
        World
    }

    public enum VisualizerStyle
    {
        Bars,
        MirroredWave,
        RadialRing,
        HorizonLine,
        SoftDots,
        Ribbon,
        DoubleHalo,
        TwinScope,
        LedSegments,
        Constellation,
        CircularWave,
        MinimalLine
    }

    public enum BackgroundStyle
    {
        PureDark,
        SoftVignette,
        AmbientWash,
        SubtleDots
    }

    public enum VisualizerColorMode
    {
        Accent,
        SoftText,
        SubtleGradient,
        AlbumTint
    }

    public class ThemePalette
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public Color Background { get; set; }
        public Color Surface { get; set; }
        public Color SurfaceHover { get; set; }
        public Color Border { get; set; }
        public Color TextPrimary { get; set; }
        public Color TextMuted { get; set; }
        public Color Accent { get; set; }
        public Color AccentDim { get; set; }
        public Color FlipCard { get; set; }
        public Color FlipCardEdge { get; set; }

        public SolidColorBrush BgBrush { get { return MakeBrush(Background); } }
        public SolidColorBrush SurfaceBrush { get { return MakeBrush(Surface); } }
        public SolidColorBrush SurfaceHoverBrush { get { return MakeBrush(SurfaceHover); } }
        public SolidColorBrush BorderBrush { get { return MakeBrush(Border); } }
        public SolidColorBrush TextPrimaryBrush { get { return MakeBrush(TextPrimary); } }
        public SolidColorBrush TextMutedBrush { get { return MakeBrush(TextMuted); } }
        public SolidColorBrush AccentBrush { get { return MakeBrush(Accent); } }
        public SolidColorBrush AccentDimBrush { get { return MakeBrush(AccentDim); } }
        public SolidColorBrush FlipCardBrush { get { return MakeBrush(FlipCard); } }
        public SolidColorBrush FlipCardEdgeBrush { get { return MakeBrush(FlipCardEdge); } }

        private static SolidColorBrush MakeBrush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static Color FromHex(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }

        public static List<ThemePalette> GetBuiltInThemes()
        {
            List<ThemePalette> list = new List<ThemePalette>();

            list.Add(new ThemePalette
            {
                Id = "obsidian-warm",
                Name = "Obsidian Warm",
                Background = FromHex("#080809"),
                Surface = FromHex("#111113"),
                SurfaceHover = FromHex("#19191C"),
                Border = FromHex("#232220"),
                TextPrimary = FromHex("#E2DCD2"),
                TextMuted = FromHex("#8A847B"),
                Accent = FromHex("#C49B63"),
                AccentDim = FromHex("#3A2E1E"),
                FlipCard = FromHex("#141312"),
                FlipCardEdge = FromHex("#2A2622")
            });

            list.Add(new ThemePalette
            {
                Id = "night-red",
                Name = "Night Red",
                Background = FromHex("#060303"),
                Surface = FromHex("#100808"),
                SurfaceHover = FromHex("#190D0D"),
                Border = FromHex("#261211"),
                TextPrimary = FromHex("#BF554B"),
                TextMuted = FromHex("#75332E"),
                Accent = FromHex("#D46257"),
                AccentDim = FromHex("#331412"),
                FlipCard = FromHex("#120909"),
                FlipCardEdge = FromHex("#2B1513")
            });

            list.Add(new ThemePalette
            {
                Id = "charcoal-slate",
                Name = "Charcoal Slate",
                Background = FromHex("#090B0E"),
                Surface = FromHex("#11151B"),
                SurfaceHover = FromHex("#181E26"),
                Border = FromHex("#222A34"),
                TextPrimary = FromHex("#D2D9E0"),
                TextMuted = FromHex("#7A8794"),
                Accent = FromHex("#7E9BB5"),
                AccentDim = FromHex("#1E2833"),
                FlipCard = FromHex("#13171D"),
                FlipCardEdge = FromHex("#26303B")
            });

            list.Add(new ThemePalette
            {
                Id = "deep-sage",
                Name = "Deep Sage",
                Background = FromHex("#080B09"),
                Surface = FromHex("#101512"),
                SurfaceHover = FromHex("#161D19"),
                Border = FromHex("#202923"),
                TextPrimary = FromHex("#D2DBD4"),
                TextMuted = FromHex("#7B8A7F"),
                Accent = FromHex("#82A68E"),
                AccentDim = FromHex("#1F2B23"),
                FlipCard = FromHex("#121714"),
                FlipCardEdge = FromHex("#242E28")
            });

            list.Add(new ThemePalette
            {
                Id = "mono-ink",
                Name = "Mono Ink",
                Background = FromHex("#000000"),
                Surface = FromHex("#0D0D0D"),
                SurfaceHover = FromHex("#161616"),
                Border = FromHex("#212121"),
                TextPrimary = FromHex("#C9C9C9"),
                TextMuted = FromHex("#6E6E6E"),
                Accent = FromHex("#A3A3A3"),
                AccentDim = FromHex("#242424"),
                FlipCard = FromHex("#121212"),
                FlipCardEdge = FromHex("#252525")
            });

            list.Add(new ThemePalette
            {
                Id = "soft-sepia",
                Name = "Warm Espresso",
                Background = FromHex("#0D0907"),
                Surface = FromHex("#17110E"),
                SurfaceHover = FromHex("#201813"),
                Border = FromHex("#2B211B"),
                TextPrimary = FromHex("#DFD1C0"),
                TextMuted = FromHex("#8C7A68"),
                Accent = FromHex("#B88968"),
                AccentDim = FromHex("#34251B"),
                FlipCard = FromHex("#1A130F"),
                FlipCardEdge = FromHex("#30251E")
            });

            return list;
        }

        public static ThemePalette GetById(string id)
        {
            List<ThemePalette> themes = GetBuiltInThemes();
            for (int i = 0; i < themes.Count; i++)
            {
                if (string.Equals(themes[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return themes[i];
            }
            return themes[0];
        }
    }

    public class LyricLine
    {
        public TimeSpan Time { get; set; }
        public string Text { get; set; }
    }

    public class MediaSnapshot
    {
        public bool HasSession { get; set; }
        public bool IsPlaying { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
        public string Album { get; set; }
        public string SourceApp { get; set; }
        public TimeSpan Position { get; set; }
        public TimeSpan Duration { get; set; }
        public DateTime PositionUpdatedUtc { get; set; }
        public ImageSource Thumbnail { get; set; }
        public Color DominantColor { get; set; }
        public bool HasDominantColor { get; set; }
        public string TrackKey { get; set; }
        public List<LyricLine> SyncedLyrics { get; set; }
        public bool LyricsLoading { get; set; }
        public string LyricsStatus { get; set; }

        public MediaSnapshot()
        {
            Title = "";
            Artist = "";
            Album = "";
            SourceApp = "";
            TrackKey = "";
            LyricsStatus = "";
            PositionUpdatedUtc = DateTime.UtcNow;
        }

        public TimeSpan GetLivePosition()
        {
            if (!IsPlaying) return Position;
            TimeSpan elapsed = DateTime.UtcNow - PositionUpdatedUtc;
            if (elapsed.TotalSeconds < 0) elapsed = TimeSpan.Zero;
            TimeSpan live = Position + elapsed;
            if (Duration > TimeSpan.Zero && live > Duration) return Duration;
            return live;
        }
    }

    public class HourlyForecastItem
    {
        public string HourLabel { get; set; }
        public double TempC { get; set; }
        public int WeatherCode { get; set; }
    }

    public class WeatherData
    {
        public bool HasData { get; set; }
        public string CityName { get; set; }
        public double TempC { get; set; }
        public double FeelsLikeC { get; set; }
        public double HighC { get; set; }
        public double LowC { get; set; }
        public int Humidity { get; set; }
        public double WindKmh { get; set; }
        public int WeatherCode { get; set; }
        public bool IsDay { get; set; }
        public string Condition { get; set; }
        public string StatusMessage { get; set; }
        public DateTime LastUpdatedLocal { get; set; }
        public List<HourlyForecastItem> Hourly { get; set; }

        public WeatherData()
        {
            CityName = "";
            Condition = "";
            StatusMessage = "Loading weather...";
            IsDay = true;
            Hourly = new List<HourlyForecastItem>();
        }
    }

    public class CitySearchResult
    {
        public string Name { get; set; }
        public string Region { get; set; }
        public string Country { get; set; }
        public string Postcode { get; set; }
        public string Source { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }

        public string Subtitle
        {
            get
            {
                List<string> parts = new List<string>();
                if (!string.IsNullOrEmpty(Region)) parts.Add(Region);
                if (!string.IsNullOrEmpty(Country)) parts.Add(Country);
                if (!string.IsNullOrEmpty(Postcode)) parts.Add(Postcode);
                return string.Join(" · ", parts.ToArray());
            }
        }

        public string DisplayName
        {
            get
            {
                string s = Name ?? "";
                if (!string.IsNullOrEmpty(Region)) s += ", " + Region;
                if (!string.IsNullOrEmpty(Country)) s += ", " + Country;
                if (!string.IsNullOrEmpty(Postcode)) s += " (" + Postcode + ")";
                return s;
            }
        }
    }

    public class SystemStatsSnapshot
    {
        public float CpuPercent { get; set; }
        public float RamPercent { get; set; }
        public double RamUsedGb { get; set; }
        public double RamTotalGb { get; set; }
        public float DiskPercent { get; set; }
        public double DiskFreeGb { get; set; }
        public double NetDownKbps { get; set; }
        public double NetUpKbps { get; set; }
        public bool HasBattery { get; set; }
        public int BatteryPercent { get; set; }
        public bool IsCharging { get; set; }
        public TimeSpan Uptime { get; set; }
        public float[] CpuHistory { get; set; }
    }

    public class PetState
    {
        public string Name { get; set; }
        public string SpeciesName { get; set; }
        public string CoatName { get; set; }
        public double Hunger { get; set; }
        public double Thirst { get; set; }
        public double Happiness { get; set; }
        public double Energy { get; set; }
        public double Sunlight { get; set; }
        public double PlantGrowth { get; set; }
        public double FoodBowlLevel { get; set; }
        public double WaterBowlLevel { get; set; }
        public bool BowlLevelsInitialized { get; set; }
        public bool CurtainOpen { get; set; }
        public bool GateOpen { get; set; }
        public bool LampOn { get; set; }
        public string AdoptedUtc { get; set; }
        public string LastUpdatedUtc { get; set; }
        public int TotalFeeds { get; set; }
        public int TotalPlays { get; set; }
        public int TotalPets { get; set; }

        public PetState()
        {
            ResetDefaults("Mochi", PetSpecies.Cat, PetCoat.Cream);
        }

        public void ResetDefaults(string name, PetSpecies species, PetCoat coat)
        {
            Name = string.IsNullOrWhiteSpace(name) ? "Mochi" : name.Trim();
            SpeciesName = species.ToString();
            CoatName = coat.ToString();
            Hunger = 84;
            Thirst = 86;
            Happiness = 88;
            Energy = 82;
            Sunlight = 74;
            PlantGrowth = 32;
            FoodBowlLevel = 82;
            WaterBowlLevel = 84;
            BowlLevelsInitialized = true;
            CurtainOpen = true;
            GateOpen = false;
            LampOn = false;
            string nowIso = DateTime.UtcNow.ToString("o");
            AdoptedUtc = nowIso;
            LastUpdatedUtc = nowIso;
            TotalFeeds = 0;
            TotalPlays = 0;
            TotalPets = 0;
        }

        public PetSpecies GetSpecies()
        {
            if (string.Equals(SpeciesName, "Chihuahua", StringComparison.OrdinalIgnoreCase))
                return PetSpecies.Dog;
            PetSpecies sp;
            if (Enum.TryParse<PetSpecies>(SpeciesName, true, out sp)) return sp;
            return PetSpecies.Cat;
        }

        public PetCoat GetCoat()
        {
            PetCoat ct;
            if (Enum.TryParse<PetCoat>(CoatName, true, out ct)) return ct;
            return PetCoat.Cream;
        }

        public static string FormatSpeciesName(PetSpecies sp)
        {
            if (sp == PetSpecies.GuineaPig) return "Guinea Pig";
            return sp.ToString();
        }

        public static string FormatCoatName(PetCoat coat)
        {
            if (coat == PetCoat.AshGray) return "Ash Gray";
            if (coat == PetCoat.ThemeAccent) return "Theme Accent";
            return coat.ToString();
        }

        public int GetDaysTogether()
        {
            DateTime adopted;
            if (!DateTime.TryParse(AdoptedUtc, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out adopted))
                return 1;
            double days = (DateTime.UtcNow - adopted.ToUniversalTime()).TotalDays;
            return Math.Max(1, (int)Math.Floor(days) + 1);
        }

        public Color ResolveCoatColor(ThemePalette theme)
        {
            PetCoat coat = GetCoat();
            if (coat == PetCoat.AshGray) return Color.FromRgb(166, 168, 170);
            if (coat == PetCoat.Cinnamon) return Color.FromRgb(178, 126, 88);
            if (coat == PetCoat.Espresso) return Color.FromRgb(108, 78, 60);
            if (coat == PetCoat.Charcoal) return Color.FromRgb(74, 72, 74);
            if (coat == PetCoat.ThemeAccent && theme != null) return theme.Accent;
            return Color.FromRgb(216, 206, 188); // Cream (calm, low-glare)
        }
    }
}
