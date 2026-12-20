import AppKit
import Foundation

final class VesperCanvasView: NSView {
    var onExitRequested: (() -> Void)?
    var onOpenSettings: (() -> Void)?
    override var isFlipped: Bool { return true }
    override var acceptsFirstResponder: Bool { return true }

    private var settings: AppSettings
    private var theme: ThemePalette
    private let audio = AudioVisualizerService()
    private let media = MediaService()
    private let weather: WeatherService
    private let stats = SystemStatsService()

    private var hosts: [(item: WidgetLayoutItem, view: VesperWidgetView, frame: NSRect)] = []
    private var fastTimer: Timer?
    private var secondTimer: Timer?
    private var editMode = false
    private var hudVisible = false
    private var lastMouseMove = Date()
    private var shiftOffset = NSPoint.zero
    private var shiftTick = 0
    private var toastText = "Press Esc or double-click to exit  ·  Press E to Customize"
    private var toastAlpha: CGFloat = 1.0

    // Drag/Resize
    private var activeIndex: Int?
    private var resizing = false
    private var dragStart = NSPoint.zero
    private var origItemRect = NSRect.zero

    private var btnEdit = NSRect.zero
    private var btnTheme = NSRect.zero
    private var btnSettings = NSRect.zero
    private var btnExit = NSRect.zero

    init(frame: NSRect, settings: AppSettings) {
        self.settings = settings
        self.theme = settings.effectiveTheme()
        self.weather = WeatherService(settings: settings)
        super.init(frame: frame)

        media.fetchLyricsEnabled = settings.fetchSyncedLyrics
        media.onUpdate = { [weak self] snap in
            self?.hosts.forEach { $0.view.onMediaUpdated(snap) }
        }
        weather.onUpdate = { [weak self] data in
            self?.hosts.forEach { $0.view.onWeatherUpdated(data) }
        }
        stats.onUpdate = { [weak self] st in
            self?.hosts.forEach { $0.view.onStatsUpdated(st) }
        }

        rebuildWidgets()
        DispatchQueue.main.asyncAfter(deadline: .now() + 3.2) { [weak self] in
            self?.toastAlpha = 0
            self?.needsDisplay = true
        }
    }

    required init?(coder: NSCoder) { fatalError() }

    func applySettings(_ updated: AppSettings) {
        settings = updated
        theme = settings.effectiveTheme()
        media.fetchLyricsEnabled = settings.fetchSyncedLyrics
        weather.updateSettings(settings)
        rebuildWidgets()
        needsDisplay = true
    }

    func startServices() {
        audio.start()
        media.start()
        weather.start()
        stats.start()

        fastTimer = Timer.scheduledTimer(withTimeInterval: 1.0 / 30.0, repeats: true) { [weak self] _ in
            guard let self = self else { return }
            self.hosts.forEach { $0.view.onFastTick() }
            if !self.editMode && self.hudVisible && Date().timeIntervalSince(self.lastMouseMove) > 2.6 {
                self.hudVisible = false
                self.needsDisplay = true
            }
        }
        secondTimer = Timer.scheduledTimer(withTimeInterval: 1.0, repeats: true) { [weak self] _ in
            guard let self = self else { return }
            self.hosts.forEach { $0.view.onSecondTick() }
            let eff = self.settings.effectiveTheme()
            if eff.id != self.theme.id { self.theme = eff; self.rebuildWidgets() }
            self.shiftTick += 1
            if self.settings.oledPixelShift && !self.editMode && self.shiftTick % 45 == 0 {
                let ang = Double(self.shiftTick) * 0.17
                self.shiftOffset = NSPoint(x: sin(ang) * 5.0, y: cos(ang * 0.7) * 4.0)
                self.layoutHosts()
            }
        }
    }

    func stopServices() {
        fastTimer?.invalidate(); fastTimer = nil
        secondTimer?.invalidate(); secondTimer = nil
        audio.stop(); media.stop(); weather.stop(); stats.stop()
    }

    private func rebuildWidgets() {
        hosts.forEach { $0.view.removeFromSuperview() }
        hosts.removeAll()
        for item in settings.widgets where item.enabled {
            let v: VesperWidgetView
            switch item.getKind() {
            case .Clock: v = ClockWidgetView()
            case .Music: v = MusicWidgetView(media: media, onSaveSettings: { SettingsStore.save(self.settings) })
            case .Visualizer: v = VisualizerWidgetView(audio: audio, onSaveSettings: { SettingsStore.save(self.settings) })
            case .Calendar: v = CalendarWidgetView()
            case .Pomodoro: v = PomodoroWidgetView()
            case .Stopwatch: v = StopwatchWidgetView()
            case .Weather: v = WeatherWidgetView(service: weather)
            case .SystemStats: v = SystemStatsWidgetView()
            }
            v.configure(theme: theme, settings: settings, fontScale: item.fontScale)
            v.onMediaUpdated(media.current)
            v.onWeatherUpdated(weather.current)
            v.onStatsUpdated(stats.current)
            addSubview(v)
            hosts.append((item, v, .zero))
        }
        layoutHosts()
    }

    override func resizeSubviews(withOldSize oldSize: NSSize) {
        super.resizeSubviews(withOldSize: oldSize)
        layoutHosts()
    }

    private func layoutHosts() {
        let cw = bounds.width, ch = bounds.height
        let pad = CGFloat(max(0, min(18, settings.widgetSpacing)))
        let ox = editMode ? 0 : shiftOffset.x
        let oy = editMode ? 0 : shiftOffset.y
        for i in 0..<hosts.count {
            let it = hosts[i].item
            let r = NSRect(x: CGFloat(it.x) * cw + pad + ox,
                           y: CGFloat(it.y) * ch + pad + oy,
                           width: max(90, CGFloat(it.w) * cw - pad * 2),
                           height: max(70, CGFloat(it.h) * ch - pad * 2))
            hosts[i].frame = r
            hosts[i].view.frame = r
        }
        needsDisplay = true
    }

    override func draw(_ dirtyRect: NSRect) {
        theme.background.setFill()
        bounds.fill()

        // Background styles
        switch settings.getBackgroundStyle() {
        case .SoftVignette:
            if let g = NSGradient(starting: theme.surface.withAlphaComponent(0.5), ending: theme.background) {
                g.draw(in: bounds, relativeCenterPosition: NSPoint(x: 0, y: 0.15))
            }
        case .AmbientWash:
            if let g = NSGradient(starting: theme.accent.withAlphaComponent(0.11), ending: NSColor.clear) {
                g.draw(in: bounds, relativeCenterPosition: NSPoint(x: -0.5, y: 0.4))
            }
        case .SubtleDots:
            theme.textMuted.withAlphaComponent(0.10).setFill()
            var x: CGFloat = 17
            while x < bounds.width {
                var y: CGFloat = 17
                while y < bounds.height {
                    NSBezierPath(ovalIn: NSRect(x: x, y: y, width: 1.8, height: 1.8)).fill()
                    y += 34
                }
                x += 34
            }
        case .PureDark:
            break
        }

        if editMode {
            theme.textMuted.withAlphaComponent(0.22).setFill()
            for gx in 1..<20 {
                let x = bounds.width * CGFloat(gx) / 20.0
                for gy in 1..<12 {
                    let y = bounds.height * CGFloat(gy) / 12.0
                    NSBezierPath(ovalIn: NSRect(x: x - 1.2, y: y - 1.2, width: 2.4, height: 2.4)).fill()
                }
            }
        }

        // Card backgrounds underneath widgets
        let rad = CGFloat(settings.cardCornerRadius)
        let cardAlpha = CGFloat(max(0, min(1, settings.cardOpacity)))
        for h in hosts {
            if h.item.showCard || editMode {
                let p = NSBezierPath(roundedRect: h.frame, xRadius: rad, yRadius: rad)
                theme.surface.withAlphaComponent(h.item.showCard ? cardAlpha : 0.16).setFill(); p.fill()
                if editMode {
                    theme.accent.withAlphaComponent(0.7).setStroke(); p.lineWidth = 1.4; p.stroke()
                    let grip = NSRect(x: h.frame.maxX - 18, y: h.frame.maxY - 18, width: 16, height: 16)
                    ("◢" as NSString).draw(in: grip, withAttributes: [.font: NSFont.systemFont(ofSize: 12), .foregroundColor: theme.accent])
                } else if settings.showSubtleBorders {
                    theme.border.setStroke(); p.lineWidth = 1.0; p.stroke()
                }
            }
        }

        // Dimming scrim
        if settings.dimOpacity > 0.01 {
            NSColor.black.withAlphaComponent(CGFloat(min(0.78, settings.dimOpacity))).setFill()
            bounds.fill()
        }

        // Top-right HUD bar
        if hudVisible || editMode {
            let hudR = NSRect(x: bounds.width - 332, y: 18, width: 310, height: 34)
            let hp = NSBezierPath(roundedRect: hudR, xRadius: 17, yRadius: 17)
            theme.surface.withAlphaComponent(0.86).setFill(); hp.fill()
            theme.border.setStroke(); hp.lineWidth = 1; hp.stroke()
            btnEdit = NSRect(x: hudR.minX + 6, y: hudR.minY + 4, width: 82, height: 26)
            btnTheme = NSRect(x: hudR.minX + 92, y: hudR.minY + 4, width: 70, height: 26)
            btnSettings = NSRect(x: hudR.minX + 166, y: hudR.minY + 4, width: 70, height: 26)
            btnExit = NSRect(x: hudR.minX + 240, y: hudR.minY + 4, width: 64, height: 26)
            drawHudBtn(btnEdit, title: editMode ? "Done E" : "Customize", active: editMode)
            drawHudBtn(btnTheme, title: "Theme", active: false)
            drawHudBtn(btnSettings, title: "Settings", active: false)
            drawHudBtn(btnExit, title: "Exit", active: false)
        }

        if toastAlpha > 0.01 {
            let tr = NSRect(x: 24, y: bounds.height - 48, width: 370, height: 28)
            let tp = NSBezierPath(roundedRect: tr, xRadius: 12, yRadius: 12)
            theme.surface.withAlphaComponent(0.85 * toastAlpha).setFill(); tp.fill()
            theme.border.withAlphaComponent(toastAlpha).setStroke(); tp.lineWidth = 1; tp.stroke()
            let ps = NSMutableParagraphStyle(); ps.alignment = .center
            (toastText as NSString).draw(in: NSRect(x: tr.minX, y: tr.minY + 6, width: tr.width, height: 18),
                                         withAttributes: [.font: NSFont.systemFont(ofSize: 11, weight: .semibold),
                                                          .foregroundColor: theme.textPrimary.withAlphaComponent(toastAlpha),
                                                          .paragraphStyle: ps])
        }
    }

    private func drawHudBtn(_ r: NSRect, title: String, active: Bool) {
        if active {
            theme.accentDim.setFill()
            NSBezierPath(roundedRect: r, xRadius: 13, yRadius: 13).fill()
        }
        let ps = NSMutableParagraphStyle(); ps.alignment = .center
        (title as NSString).draw(in: NSRect(x: r.minX, y: r.minY + 5, width: r.width, height: 18),
                                 withAttributes: [.font: NSFont.systemFont(ofSize: 11, weight: .semibold),
                                                  .foregroundColor: active ? theme.accent : theme.textPrimary,
                                                  .paragraphStyle: ps])
    }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        trackingAreas.forEach { removeTrackingArea($0) }
        addTrackingArea(NSTrackingArea(rect: bounds, options: [.mouseMoved, .activeAlways, .inVisibleRect], owner: self, userInfo: nil))
    }

    override func mouseMoved(with event: NSEvent) {
        if settings.exitOnMouseMove && !editMode {
            onExitRequested?()
            return
        }
        lastMouseMove = Date()
        if !hudVisible { hudVisible = true; needsDisplay = true }
    }

    override func mouseDown(with event: NSEvent) {
        let p = convert(event.locationInWindow, from: nil)
        if hudVisible || editMode {
            if btnEdit.contains(p) { editMode.toggle(); if !editMode { SettingsStore.save(settings) }; layoutHosts(); return }
            if btnTheme.contains(p) { cycleTheme(); return }
            if btnSettings.contains(p) { onOpenSettings?(); return }
            if btnExit.contains(p) { onExitRequested?(); return }
        }

        if editMode {
            for (i, h) in hosts.enumerated().reversed() {
                if h.frame.contains(p) {
                    activeIndex = i
                    resizing = (p.x >= h.frame.maxX - 24 && p.y >= h.frame.maxY - 24)
                    dragStart = p
                    origItemRect = NSRect(x: h.item.x, y: h.item.y, width: h.item.w, height: h.item.h)
                    return
                }
            }
        }

        // Let interactive widgets handle single-clicks cleanly
        for h in hosts.reversed() {
            if h.frame.contains(p) {
                let local = NSPoint(x: p.x - h.frame.minX, y: p.y - h.frame.minY)
                if h.view.handleClick(at: local) { return }
            }
        }

        if event.clickCount >= 2 {
            if editMode { editMode = false; SettingsStore.save(settings); layoutHosts() }
            else { onExitRequested?() }
        }
    }

    override func mouseDragged(with event: NSEvent) {
        guard editMode, let idx = activeIndex else { return }
        let p = convert(event.locationInWindow, from: nil)
        let dx = Double((p.x - dragStart.x) / max(100, bounds.width))
        let dy = Double((p.y - dragStart.y) / max(100, bounds.height))
        let it = hosts[idx].item
        if resizing {
            var nw = max(0.11, min(1.0 - origItemRect.minX, Double(origItemRect.width) + dx))
            var nh = max(0.11, min(1.0 - origItemRect.minY, Double(origItemRect.height) + dy))
            if settings.snapToGrid { nw = (nw * 50).rounded() / 50; nh = (nh * 40).rounded() / 40 }
            it.w = nw; it.h = nh
        } else {
            var nx = max(0, min(1.0 - it.w, Double(origItemRect.minX) + dx))
            var ny = max(0, min(1.0 - it.h, Double(origItemRect.minY) + dy))
            if settings.snapToGrid { nx = (nx * 50).rounded() / 50; ny = (ny * 40).rounded() / 40 }
            it.x = nx; it.y = ny
        }
        layoutHosts()
    }

    override func mouseUp(with event: NSEvent) {
        if activeIndex != nil {
            activeIndex = nil
            SettingsStore.save(settings)
        }
    }

    override func keyDown(with event: NSEvent) {
        if event.keyCode == 53 { // Escape
            if editMode { editMode = false; SettingsStore.save(settings); layoutHosts() }
            else { onExitRequested?() }
            return
        }
        let ch = event.charactersIgnoringModifiers?.lowercased() ?? ""
        if ch == "e" { editMode.toggle(); if !editMode { SettingsStore.save(settings) }; layoutHosts() }
        else if ch == "t" { cycleTheme() }
        else if ch == "s" { onOpenSettings?() }
        else if ch == " " && !editMode { media.togglePlayPause() }
    }

    private func cycleTheme() {
        let all = ThemePalette.builtIn
        let idx = all.firstIndex(where: { $0.id == settings.themeId }) ?? 0
        let next = all[(idx + 1) % all.count]
        settings.themeId = next.id
        settings.autoNightRed = false
        SettingsStore.save(settings)
        theme = settings.effectiveTheme()
        rebuildWidgets()
        toastText = "Theme: " + next.name
        toastAlpha = 1.0
        needsDisplay = true
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.6) { [weak self] in
            self?.toastAlpha = 0; self?.needsDisplay = true
        }
    }
}
