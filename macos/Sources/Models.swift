import AppKit
import Foundation

enum WidgetKind: String, CaseIterable, Codable {
    case Clock, Music, Visualizer, Calendar, Pomodoro, Stopwatch, Weather, SystemStats
}

enum ClockStyle: String, CaseIterable, Codable {
    case Flip, Stacked, Analog, Minimal, World
}

enum VisualizerStyle: String, CaseIterable, Codable {
    case Bars, MirroredWave, RadialRing, HorizonLine, SoftDots, Ribbon
    case DoubleHalo, TwinScope, LedSegments, Constellation, CircularWave, MinimalLine
}

enum VisualizerColorMode: String, CaseIterable, Codable {
    case Accent, SoftText, SubtleGradient, AlbumTint
}

enum BackgroundStyle: String, CaseIterable, Codable {
    case PureDark, SoftVignette, AmbientWash, SubtleDots
}

struct ThemePalette {
    let id: String
    let name: String
    let background: NSColor
    let surface: NSColor
    let surfaceHover: NSColor
    let border: NSColor
    let textPrimary: NSColor
    let textMuted: NSColor
    let accent: NSColor
    let accentDim: NSColor
    let flipCard: NSColor
    let flipCardEdge: NSColor

    static func fromHex(_ hex: String) -> NSColor {
        var clean = hex.trimmingCharacters(in: .whitespacesAndNewlines)
        if clean.hasPrefix("#") { clean.removeFirst() }
        guard clean.count == 6, let val = UInt32(clean, radix: 16) else {
            return NSColor(srgbRed: 0.77, green: 0.61, blue: 0.39, alpha: 1.0)
        }
        let r = CGFloat((val >> 16) & 0xFF) / 255.0
        let g = CGFloat((val >> 8) & 0xFF) / 255.0
        let b = CGFloat(val & 0xFF) / 255.0
        return NSColor(srgbRed: r, green: g, blue: b, alpha: 1.0)
    }

    static let builtIn: [ThemePalette] = [
        ThemePalette(
            id: "obsidian-warm", name: "Obsidian Warm",
            background: fromHex("#080809"), surface: fromHex("#111113"), surfaceHover: fromHex("#19191C"),
            border: fromHex("#232220"), textPrimary: fromHex("#E2DCD2"), textMuted: fromHex("#8A847B"),
            accent: fromHex("#C49B63"), accentDim: fromHex("#3A2E1E"),
            flipCard: fromHex("#141312"), flipCardEdge: fromHex("#2A2622")
        ),
        ThemePalette(
            id: "night-red", name: "Night Red",
            background: fromHex("#060303"), surface: fromHex("#100808"), surfaceHover: fromHex("#190D0D"),
            border: fromHex("#261211"), textPrimary: fromHex("#BF554B"), textMuted: fromHex("#75332E"),
            accent: fromHex("#D46257"), accentDim: fromHex("#331412"),
            flipCard: fromHex("#120909"), flipCardEdge: fromHex("#2B1513")
        ),
        ThemePalette(
            id: "charcoal-slate", name: "Charcoal Slate",
            background: fromHex("#090B0E"), surface: fromHex("#11151B"), surfaceHover: fromHex("#181E26"),
            border: fromHex("#222A34"), textPrimary: fromHex("#D2D9E0"), textMuted: fromHex("#7A8794"),
            accent: fromHex("#7E9BB5"), accentDim: fromHex("#1E2833"),
            flipCard: fromHex("#13171D"), flipCardEdge: fromHex("#26303B")
        ),
        ThemePalette(
            id: "deep-sage", name: "Deep Sage",
            background: fromHex("#080B09"), surface: fromHex("#101512"), surfaceHover: fromHex("#161D19"),
            border: fromHex("#202923"), textPrimary: fromHex("#D2DBD4"), textMuted: fromHex("#7B8A7F"),
            accent: fromHex("#82A68E"), accentDim: fromHex("#1F2B23"),
            flipCard: fromHex("#121714"), flipCardEdge: fromHex("#242E28")
        ),
        ThemePalette(
            id: "mono-ink", name: "Mono Ink",
            background: fromHex("#000000"), surface: fromHex("#0D0D0D"), surfaceHover: fromHex("#161616"),
            border: fromHex("#212121"), textPrimary: fromHex("#C9C9C9"), textMuted: fromHex("#6E6E6E"),
            accent: fromHex("#A3A3A3"), accentDim: fromHex("#242424"),
            flipCard: fromHex("#121212"), flipCardEdge: fromHex("#252525")
        ),
        ThemePalette(
            id: "soft-sepia", name: "Warm Espresso",
            background: fromHex("#0D0907"), surface: fromHex("#17110E"), surfaceHover: fromHex("#201813"),
            border: fromHex("#2B211B"), textPrimary: fromHex("#DFD1C0"), textMuted: fromHex("#8C7A68"),
            accent: fromHex("#B88968"), accentDim: fromHex("#34251B"),
            flipCard: fromHex("#1A130F"), flipCardEdge: fromHex("#30251E")
        )
    ]

    static func byId(_ id: String) -> ThemePalette {
        return builtIn.first(where: { $0.id.lowercased() == id.lowercased() }) ?? builtIn[0]
    }
}

struct LyricLine {
    let time: TimeInterval
    let text: String
}

struct MediaSnapshot {
    var hasSession = false
    var isPlaying = false
    var title = ""
    var artist = ""
    var album = ""
    var sourceApp = ""
    var position: TimeInterval = 0
    var duration: TimeInterval = 0
    var positionUpdated: Date = Date()
    var artwork: NSImage?
    var dominantColor: NSColor?
    var trackKey = ""
    var syncedLyrics: [LyricLine] = []
    var lyricsStatus = ""

    func livePosition() -> TimeInterval {
        guard isPlaying else { return position }
        let elapsed = max(0, Date().timeIntervalSince(positionUpdated))
        let live = position + elapsed
        return duration > 0 ? min(duration, live) : live
    }
}

struct HourlyForecastItem {
    let hourLabel: String
    let tempC: Double
    let weatherCode: Int
}

struct WeatherData {
    var hasData = false
    var cityName = ""
    var tempC: Double = 0
    var highC: Double = 0
    var lowC: Double = 0
    var humidity: Int = 0
    var windKmh: Double = 0
    var weatherCode: Int = 3
    var isDay = true
    var condition = ""
    var statusMessage = "Loading weather..."
    var hourly: [HourlyForecastItem] = []
}

struct CitySearchResult {
    var name: String
    var region: String
    var country: String
    var postcode: String
    var source: String
    var latitude: Double
    var longitude: Double

    var subtitle: String {
        var parts: [String] = []
        if !region.isEmpty { parts.append(region) }
        if !country.isEmpty { parts.append(country) }
        if !postcode.isEmpty { parts.append(postcode) }
        return parts.joined(separator: " · ")
    }

    var displayName: String {
        var s = name
        if !region.isEmpty { s += ", " + region }
        if !country.isEmpty { s += ", " + country }
        if !postcode.isEmpty { s += " (" + postcode + ")" }
        return s
    }
}

struct SystemStatsSnapshot {
    var cpuPercent: Double = 0
    var ramPercent: Double = 0
    var ramUsedGb: Double = 0
    var ramTotalGb: Double = 0
    var diskPercent: Double = 0
    var diskFreeGb: Double = 0
    var hasBattery = false
    var batteryPercent: Int = 0
    var isCharging = false
    var uptime: TimeInterval = 0
    var cpuHistory: [Double] = Array(repeating: 0, count: 40)
}

final class WidgetLayoutItem: Codable {
    var id: String
    var kind: String
    var enabled: Bool
    var x: Double
    var y: Double
    var w: Double
    var h: Double
    var fontScale: Double
    var showCard: Bool

    init(id: String = UUID().uuidString.prefix(8).lowercased(),
         kind: WidgetKind = .Clock, enabled: Bool = true,
         x: Double = 0.04, y: Double = 0.08, w: Double = 0.44, h: Double = 0.54,
         fontScale: Double = 1.0, showCard: Bool = true) {
        self.id = String(id)
        self.kind = kind.rawValue
        self.enabled = enabled
        self.x = x; self.y = y; self.w = w; self.h = h
        self.fontScale = fontScale
        self.showCard = showCard
    }

    func getKind() -> WidgetKind {
        return WidgetKind(rawValue: kind) ?? .Clock
    }
}

final class AppSettings: Codable {
    var themeId = "obsidian-warm"
    var useCustomAccent = false
    var customAccentHex = "#C49B63"
    var autoNightRed = false
    var nightStartHour = 22
    var nightEndHour = 7
    var dimOpacity = 0.0
    var oledPixelShift = true
    var cardCornerRadius = 24.0
    var cardOpacity = 0.96
    var widgetSpacing = 0.0
    var fontFamilyName = "SF Pro Display"
    var backgroundStyleName = "SoftVignette"
    var showSubtleBorders = true

    var exitOnMouseMove = false
    var snapToGrid = true

    var clockStyleName = "Flip"
    var use24Hour = false
    var showSeconds = false
    var showDate = true
    var worldCity1Label = "LONDON"
    var worldCity1TzId = "Europe/London"
    var worldCity2Label = "TOKYO"
    var worldCity2TzId = "Asia/Tokyo"

    var showLyrics = true
    var showAlbumArt = true
    var albumArtDim = 0.35
    var albumArtThemeMatch = 0.58
    var albumArtMaxLuminance = 0.68
    var subtleAlbumGlow = true
    var fetchSyncedLyrics = true

    var visualizerStyleName = "Bars"
    var visualizerColorModeName = "Accent"
    var visualizerBarCount = 44
    var visualizerSensitivity = 2.4
    var visualizerSmoothing = 0.64
    var visualizerBarWidth = 0.60
    var visualizerGlow = 0.35
    var visualizerAutoGain = true
    var visualizerIdleBreathe = true
    var visualizerMirror = false

    var pomodoroFocusMin = 25
    var pomodoroShortBreakMin = 5
    var pomodoroLongBreakMin = 15
    var pomodoroPlayChime = true

    var weatherCity = ""
    var weatherLat = 0.0
    var weatherLon = 0.0
    var weatherHasCoords = false
    var weatherUseFahrenheit = false

    var statsShowCpu = true
    var statsShowRam = true
    var statsShowDisk = true
    var statsShowBattery = true

    var calendarNotes: [String: String] = [:]
    var activePreset = "Vesper Dual"
    var widgets: [WidgetLayoutItem] = AppSettings.createPreset("Vesper Dual")

    func getClockStyle() -> ClockStyle { return ClockStyle(rawValue: clockStyleName) ?? .Flip }
    func getVisualizerStyle() -> VisualizerStyle { return VisualizerStyle(rawValue: visualizerStyleName) ?? .Bars }
    func getVisualizerColorMode() -> VisualizerColorMode { return VisualizerColorMode(rawValue: visualizerColorModeName) ?? .Accent }
    func getBackgroundStyle() -> BackgroundStyle { return BackgroundStyle(rawValue: backgroundStyleName) ?? .SoftVignette }

    func effectiveTheme() -> ThemePalette {
        var base = ThemePalette.byId(themeId)
        var forcedNight = false
        if autoNightRed {
            let h = Calendar.current.component(.hour, from: Date())
            let isNight = nightStartHour > nightEndHour
                ? (h >= nightStartHour || h < nightEndHour)
                : (h >= nightStartHour && h < nightEndHour)
            if isNight {
                base = ThemePalette.byId("night-red")
                forcedNight = true
            }
        }
        if !forcedNight && useCustomAccent && !customAccentHex.trimmingCharacters(in: .whitespaces).isEmpty {
            let ac = ThemePalette.fromHex(customAccentHex)
            let bg = base.background.usingColorSpace(.sRGB) ?? base.background
            let acc = ac.usingColorSpace(.sRGB) ?? ac
            let dim = NSColor(srgbRed: bg.redComponent + (acc.redComponent - bg.redComponent) * 0.25,
                              green: bg.greenComponent + (acc.greenComponent - bg.greenComponent) * 0.25,
                              blue: bg.blueComponent + (acc.blueComponent - bg.blueComponent) * 0.25,
                              alpha: 1.0)
            return ThemePalette(
                id: base.id, name: base.name,
                background: base.background, surface: base.surface, surfaceHover: base.surfaceHover,
                border: base.border, textPrimary: base.textPrimary, textMuted: base.textMuted,
                accent: ac, accentDim: dim, flipCard: base.flipCard, flipCardEdge: base.flipCardEdge
            )
        }
        return base
    }

    static let presetNames = ["Vesper Dual", "Fliqlo Solo", "Clock & Music", "Focus Desk", "Audio Studio", "Full Dashboard"]

    static func createPreset(_ name: String) -> [WidgetLayoutItem] {
        switch name {
        case "Fliqlo Solo":
            return [WidgetLayoutItem(id: "clock", kind: .Clock, x: 0.08, y: 0.14, w: 0.84, h: 0.72, fontScale: 1.3, showCard: false)]
        case "Clock & Music":
            return [
                WidgetLayoutItem(id: "clock", kind: .Clock, x: 0.04, y: 0.07, w: 0.46, h: 0.56, fontScale: 1.0, showCard: false),
                WidgetLayoutItem(id: "music", kind: .Music, x: 0.52, y: 0.07, w: 0.44, h: 0.56, fontScale: 1.0, showCard: true),
                WidgetLayoutItem(id: "vis", kind: .Visualizer, x: 0.04, y: 0.67, w: 0.92, h: 0.25, fontScale: 1.0, showCard: true)
            ]
        case "Focus Desk":
            return [
                WidgetLayoutItem(id: "clock", kind: .Clock, x: 0.04, y: 0.06, w: 0.44, h: 0.40, fontScale: 0.95, showCard: true),
                WidgetLayoutItem(id: "pomo", kind: .Pomodoro, x: 0.04, y: 0.49, w: 0.44, h: 0.44, fontScale: 1.0, showCard: true),
                WidgetLayoutItem(id: "cal", kind: .Calendar, x: 0.50, y: 0.06, w: 0.46, h: 0.48, fontScale: 1.0, showCard: true),
                WidgetLayoutItem(id: "stop", kind: .Stopwatch, x: 0.50, y: 0.57, w: 0.225, h: 0.36, fontScale: 0.95, showCard: true),
                WidgetLayoutItem(id: "weather", kind: .Weather, x: 0.74, y: 0.57, w: 0.22, h: 0.36, fontScale: 0.9, showCard: true)
            ]
        case "Audio Studio":
            return [
                WidgetLayoutItem(id: "music", kind: .Music, x: 0.04, y: 0.06, w: 0.52, h: 0.52, fontScale: 1.0, showCard: true),
                WidgetLayoutItem(id: "clock", kind: .Clock, x: 0.58, y: 0.06, w: 0.38, h: 0.28, fontScale: 0.85, showCard: true),
                WidgetLayoutItem(id: "stats", kind: .SystemStats, x: 0.58, y: 0.37, w: 0.38, h: 0.21, fontScale: 0.95, showCard: true),
                WidgetLayoutItem(id: "vis", kind: .Visualizer, x: 0.04, y: 0.61, w: 0.92, h: 0.33, fontScale: 1.0, showCard: true)
            ]
        case "Full Dashboard":
            return [
                WidgetLayoutItem(id: "clock", kind: .Clock, x: 0.03, y: 0.05, w: 0.36, h: 0.36, fontScale: 0.9, showCard: true),
                WidgetLayoutItem(id: "music", kind: .Music, x: 0.41, y: 0.05, w: 0.32, h: 0.52, fontScale: 0.95, showCard: true),
                WidgetLayoutItem(id: "cal", kind: .Calendar, x: 0.75, y: 0.05, w: 0.22, h: 0.42, fontScale: 0.9, showCard: true),
                WidgetLayoutItem(id: "weather", kind: .Weather, x: 0.03, y: 0.44, w: 0.18, h: 0.26, fontScale: 0.9, showCard: true),
                WidgetLayoutItem(id: "pomo", kind: .Pomodoro, x: 0.225, y: 0.44, w: 0.165, h: 0.26, fontScale: 0.85, showCard: true),
                WidgetLayoutItem(id: "stats", kind: .SystemStats, x: 0.75, y: 0.50, w: 0.22, h: 0.20, fontScale: 0.9, showCard: true),
                WidgetLayoutItem(id: "vis", kind: .Visualizer, x: 0.03, y: 0.73, w: 0.69, h: 0.22, fontScale: 1.0, showCard: true),
                WidgetLayoutItem(id: "stop", kind: .Stopwatch, x: 0.75, y: 0.73, w: 0.22, h: 0.22, fontScale: 0.9, showCard: true)
            ]
        default:
            return [
                WidgetLayoutItem(id: "clock", kind: .Clock, x: 0.04, y: 0.08, w: 0.44, h: 0.54, fontScale: 1.05, showCard: true),
                WidgetLayoutItem(id: "music", kind: .Music, x: 0.50, y: 0.08, w: 0.46, h: 0.54, fontScale: 1.0, showCard: true),
                WidgetLayoutItem(id: "weather", kind: .Weather, x: 0.04, y: 0.65, w: 0.22, h: 0.27, fontScale: 0.95, showCard: true),
                WidgetLayoutItem(id: "cal", kind: .Calendar, x: 0.28, y: 0.65, w: 0.20, h: 0.27, fontScale: 0.88, showCard: true),
                WidgetLayoutItem(id: "vis", kind: .Visualizer, x: 0.50, y: 0.65, w: 0.29, h: 0.27, fontScale: 0.95, showCard: true),
                WidgetLayoutItem(id: "pomo", kind: .Pomodoro, x: 0.81, y: 0.65, w: 0.15, h: 0.27, fontScale: 0.85, showCard: true)
            ]
        }
    }
}

enum SettingsStore {
    static var settingsURL: URL {
        let appSupport = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first!
        return appSupport.appendingPathComponent("Vesper", isDirectory: true).appendingPathComponent("settings.json")
    }

    static func load() -> AppSettings {
        do {
            let data = try Data(contentsOf: settingsURL)
            let s = try JSONDecoder().decode(AppSettings.self, from: data)
            if s.widgets.isEmpty { s.widgets = AppSettings.createPreset("Vesper Dual") }
            return s
        } catch {
            return AppSettings()
        }
    }

    static func save(_ settings: AppSettings) {
        do {
            let dir = settingsURL.deletingLastPathComponent()
            try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
            let enc = JSONEncoder()
            enc.outputFormatting = [.prettyPrinted]
            let data = try enc.encode(settings)
            try data.write(to: settingsURL, options: .atomic)
        } catch { }
    }
}
