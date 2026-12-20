import AppKit
import Foundation

class VesperWidgetView: NSView {
    var theme: ThemePalette = ThemePalette.builtIn[0]
    var settings: AppSettings = AppSettings()
    var fontScale: CGFloat = 1.0
    var kind: WidgetKind { return .Clock }
    var displayTitle: String { return "Widget" }
    override var isFlipped: Bool { return true }

    func configure(theme: ThemePalette, settings: AppSettings, fontScale: Double) {
        self.theme = theme
        self.settings = settings
        self.fontScale = CGFloat(max(0.4, fontScale))
        needsDisplay = true
    }

    func onFastTick() { }
    func onSecondTick() { }
    func onMediaUpdated(_ snap: MediaSnapshot) { }
    func onWeatherUpdated(_ data: WeatherData) { }
    func onStatsUpdated(_ stats: SystemStatsSnapshot) { }
    func handleClick(at point: NSPoint) -> Bool { return false }

    func activeFont(size: CGFloat, weight: NSFont.Weight) -> NSFont {
        let name = settings.fontFamilyName
        if name == "SF Pro Display" || name.isEmpty {
            return NSFont.systemFont(ofSize: size, weight: weight)
        }
        return NSFont(name: name, size: size) ?? NSFont.systemFont(ofSize: size, weight: weight)
    }

    func monoFont(size: CGFloat, weight: NSFont.Weight = .regular) -> NSFont {
        return NSFont.monospacedDigitSystemFont(ofSize: size, weight: weight)
    }

    func drawCentered(_ text: String, in rect: NSRect, font: NSFont, color: NSColor) {
        let ps = NSMutableParagraphStyle()
        ps.alignment = .center
        ps.lineBreakMode = .byTruncatingTail
        let attrs: [NSAttributedString.Key: Any] = [.font: font, .foregroundColor: color, .paragraphStyle: ps]
        let sz = (text as NSString).size(withAttributes: attrs)
        let r = NSRect(x: rect.minX, y: rect.minY + (rect.height - sz.height) / 2.0, width: rect.width, height: sz.height)
        (text as NSString).draw(in: r, withAttributes: attrs)
    }

    func drawText(_ text: String, in rect: NSRect, font: NSFont, color: NSColor, align: NSTextAlignment = .left) {
        let ps = NSMutableParagraphStyle()
        ps.alignment = align
        ps.lineBreakMode = .byTruncatingTail
        let attrs: [NSAttributedString.Key: Any] = [.font: font, .foregroundColor: color, .paragraphStyle: ps]
        (text as NSString).draw(in: rect, withAttributes: attrs)
    }
}

// MARK: - Clock Widget (Flip, Stacked, Analog, Minimal, World)
final class ClockWidgetView: VesperWidgetView {
    override var kind: WidgetKind { return .Clock }
    override var displayTitle: String { return "Clock" }

    override func onSecondTick() { needsDisplay = true }

    override func draw(_ dirtyRect: NSRect) {
        super.draw(dirtyRect)
        let w = bounds.width, h = bounds.height
        guard w > 40 && h > 40 else { return }

        let now = Date()
        let cal = Calendar.current
        let hour24 = cal.component(.hour, from: now)
        let minute = cal.component(.minute, from: now)
        let second = cal.component(.second, from: now)
        let hourDisp = settings.use24Hour ? hour24 : ((hour24 % 12 == 0) ? 12 : hour24 % 12)
        let hh = String(format: "%02d", hourDisp)
        let mm = String(format: "%02d", minute)
        let ss = String(format: "%02d", second)
        let ampm = settings.use24Hour ? "" : (hour24 >= 12 ? "PM" : "AM")

        let df = DateFormatter()
        df.dateFormat = "EEEE  ·  d MMMM"
        let dateStr = df.string(from: now).uppercased()

        switch settings.getClockStyle() {
        case .Flip:
            let gap = max(8, min(26, w * 0.032))
            let dateH: CGFloat = settings.showDate ? 34 : 10
            let maxCW = (w - gap - 28) / 2.0
            let maxCH = h - dateH - 18
            let cardH = max(50, min(maxCH, maxCW * 0.96))
            let cardW = max(50, min(maxCW, cardH * 1.04))
            let totalW = cardW * 2 + gap
            let sx = (w - totalW) / 2.0
            let sy = (h - dateH - cardH) / 2.0
            let rad = max(10, cardH * 0.11)

            drawFlipCard(hh, rect: NSRect(x: sx, y: sy, width: cardW, height: cardH), rad: rad, corner: ampm, isLeft: true)
            drawFlipCard(mm, rect: NSRect(x: sx + cardW + gap, y: sy, width: cardW, height: cardH), rad: rad, corner: settings.showSeconds ? ss : "", isLeft: false)

            if settings.showDate {
                let dFont = activeFont(size: max(11, min(20, h * 0.065)), weight: .semibold)
                drawCentered(dateStr, in: NSRect(x: 10, y: sy + cardH + 6, width: w - 20, height: 26), font: dFont, color: theme.textMuted)
            }

        case .Stacked:
            let fz = max(34, min(h * 0.42, w * 0.50) * min(1.25, fontScale))
            let fBold = activeFont(size: fz, weight: .bold)
            let fLight = activeFont(size: fz, weight: .light)
            if settings.showDate {
                let df2 = DateFormatter(); df2.dateFormat = "EEE d MMM"
                drawCentered(df2.string(from: now).uppercased(), in: NSRect(x: 0, y: h * 0.06, width: w, height: 22),
                             font: activeFont(size: max(11, min(18, h * 0.055)), weight: .semibold), color: theme.accent)
            }
            drawCentered(hh, in: NSRect(x: 0, y: h * 0.12, width: w, height: h * 0.36), font: fBold, color: theme.textPrimary)
            let barW = max(28, fz * 0.52)
            let bar = NSBezierPath(roundedRect: NSRect(x: (w - barW) / 2, y: h * 0.49, width: barW, height: max(4, fz * 0.055)), xRadius: 3, yRadius: 3)
            theme.accent.withAlphaComponent(0.72).setFill(); bar.fill()
            drawCentered(mm, in: NSRect(x: 0, y: h * 0.51, width: w, height: h * 0.36), font: fLight, color: theme.textPrimary.withAlphaComponent(0.86))

        case .Minimal:
            let str = hh + ":" + mm + (settings.showSeconds ? ":" + ss : "") + (ampm.isEmpty ? "" : " " + ampm)
            let fz = max(26, min(w * 0.21, h * 0.48) * min(1.25, fontScale))
            drawCentered(str, in: NSRect(x: 10, y: h * 0.22, width: w - 20, height: h * 0.48), font: activeFont(size: fz, weight: .light), color: theme.textPrimary)
            if settings.showDate {
                drawCentered(dateStr, in: NSRect(x: 10, y: h * 0.70, width: w - 20, height: 26),
                             font: activeFont(size: max(11, min(20, h * 0.095)), weight: .regular), color: theme.textMuted)
            }

        case .Analog:
            let dial = max(70, min(w - 20, h - (settings.showDate ? 36 : 16)))
            let cx = w / 2.0, cy = (h - (settings.showDate ? 24 : 0)) / 2.0, r = dial / 2.0 - 4
            let ring = NSBezierPath(ovalIn: NSRect(x: cx - r, y: cy - r, width: r * 2, height: r * 2))
            theme.flipCard.setFill(); ring.fill()
            theme.border.setStroke(); ring.lineWidth = 1.5; ring.stroke()
            for i in 0..<60 {
                let maj = i % 5 == 0
                let ang = CGFloat(i * 6 - 90) * .pi / 180.0
                let outR = r - 7, inR = maj ? outR - max(7, r * 0.11) : outR - max(3, r * 0.045)
                let p = NSBezierPath()
                p.move(to: NSPoint(x: cx + cos(ang) * inR, y: cy + sin(ang) * inR))
                p.line(to: NSPoint(x: cx + cos(ang) * outR, y: cy + sin(ang) * outR))
                (maj ? theme.textPrimary : theme.textMuted.withAlphaComponent(0.38)).setStroke()
                p.lineWidth = maj ? max(1.8, dial * 0.012) : 1.0
                p.lineCapStyle = .round; p.stroke()
            }
            let hAng = CGFloat((Double(hour24 % 12) + Double(minute) / 60.0) * 30 - 90) * .pi / 180.0
            let mAng = CGFloat((Double(minute) + Double(second) / 60.0) * 6 - 90) * .pi / 180.0
            let sAng = CGFloat(Double(second) * 6 - 90) * .pi / 180.0
            drawHand(cx: cx, cy: cy, angle: hAng, length: r * 0.50, width: max(3.0, dial * 0.025), color: theme.textPrimary)
            drawHand(cx: cx, cy: cy, angle: mAng, length: r * 0.72, width: max(2.0, dial * 0.017), color: theme.textPrimary.withAlphaComponent(0.9))
            if settings.showSeconds {
                drawHand(cx: cx, cy: cy, angle: sAng, length: r * 0.80, width: max(1.2, dial * 0.008), color: theme.accent)
            }
            let dotR = max(3.5, dial * 0.025)
            theme.accent.setFill(); NSBezierPath(ovalIn: NSRect(x: cx - dotR, y: cy - dotR, width: dotR * 2, height: dotR * 2)).fill()
            if settings.showDate {
                drawCentered(dateStr, in: NSRect(x: 10, y: h - 28, width: w - 20, height: 22),
                             font: activeFont(size: max(10.5, min(16, h * 0.06)), weight: .semibold), color: theme.textMuted)
            }

        case .World:
            let fz = max(24, min(w * 0.17, h * 0.34) * min(1.2, fontScale))
            drawCentered(hh + ":" + mm + (ampm.isEmpty ? "" : " " + ampm), in: NSRect(x: 8, y: h * 0.08, width: w - 16, height: h * 0.40), font: activeFont(size: fz, weight: .light), color: theme.textPrimary)
            drawCentered("LOCAL", in: NSRect(x: 8, y: h * 0.46, width: w - 16, height: 18), font: activeFont(size: 10, weight: .semibold), color: theme.accent)
            let div = NSBezierPath()
            div.move(to: NSPoint(x: 22, y: h * 0.56)); div.line(to: NSPoint(x: w - 22, y: h * 0.56))
            theme.border.setStroke(); div.lineWidth = 1; div.stroke()
            let subFz = max(13, min(26, min(w, h) * 0.10))
            drawCentered(settings.worldCity1Label.uppercased(), in: NSRect(x: 0, y: h * 0.61, width: w / 2, height: 18), font: activeFont(size: 9.5, weight: .semibold), color: theme.textMuted)
            drawCentered(zoneTime(settings.worldCity1TzId), in: NSRect(x: 0, y: h * 0.69, width: w / 2, height: 32), font: activeFont(size: subFz, weight: .regular), color: theme.textPrimary)
            drawCentered(settings.worldCity2Label.uppercased(), in: NSRect(x: w / 2, y: h * 0.61, width: w / 2, height: 18), font: activeFont(size: 9.5, weight: .semibold), color: theme.textMuted)
            drawCentered(zoneTime(settings.worldCity2TzId), in: NSRect(x: w / 2, y: h * 0.69, width: w / 2, height: 32), font: activeFont(size: subFz, weight: .regular), color: theme.textPrimary)
        }
    }

    private func drawFlipCard(_ text: String, rect: NSRect, rad: CGFloat, corner: String, isLeft: Bool) {
        let p = NSBezierPath(roundedRect: rect, xRadius: rad, yRadius: rad)
        theme.flipCard.setFill(); p.fill()

        NSGraphicsContext.saveGraphicsState()
        p.addClip()
        if let grad = NSGradient(starting: theme.textPrimary.withAlphaComponent(0.06), ending: NSColor.clear) {
            grad.draw(in: NSRect(x: rect.minX, y: rect.minY, width: rect.width, height: rect.height / 2.0), angle: 90)
        }
        let fz = max(22, min(rect.height * 0.72, rect.width * 0.56) * min(1.25, fontScale))
        drawCentered(text, in: rect, font: activeFont(size: fz, weight: .bold), color: theme.textPrimary)

        let crease = NSBezierPath()
        crease.move(to: NSPoint(x: rect.minX, y: rect.midY))
        crease.line(to: NSPoint(x: rect.maxX, y: rect.midY))
        theme.background.withAlphaComponent(0.84).setStroke(); crease.lineWidth = 2.0; crease.stroke()

        if !corner.isEmpty {
            let cf = activeFont(size: max(10, rect.height * 0.095), weight: .semibold)
            let cr = NSRect(x: rect.minX + 12, y: rect.maxY - max(20, rect.height * 0.16), width: rect.width - 24, height: 20)
            drawText(corner, in: cr, font: cf, color: isLeft ? theme.accent : theme.textMuted, align: isLeft ? .left : .right)
        }
        NSGraphicsContext.restoreGraphicsState()

        theme.flipCardEdge.setStroke(); p.lineWidth = 1.0; p.stroke()
    }

    private func drawHand(cx: CGFloat, cy: CGFloat, angle: CGFloat, length: CGFloat, width: CGFloat, color: NSColor) {
        let p = NSBezierPath()
        p.move(to: NSPoint(x: cx, y: cy))
        p.line(to: NSPoint(x: cx + cos(angle) * length, y: cy + sin(angle) * length))
        color.setStroke(); p.lineWidth = width; p.lineCapStyle = .round; p.stroke()
    }

    private func zoneTime(_ id: String) -> String {
        guard let tz = TimeZone(identifier: id) else { return "--:--" }
        let df = DateFormatter()
        df.timeZone = tz
        df.dateFormat = settings.use24Hour ? "HH:mm" : "hh:mm a"
        return df.string(from: Date())
    }
}

// MARK: - Music Widget (Theme-matched dimmed artwork + controls + optional synced lyrics)
final class MusicWidgetView: VesperWidgetView {
    override var kind: WidgetKind { return .Music }
    override var displayTitle: String { return "Music" }
    private let media: MediaService
    private let onSaveSettings: () -> Void
    private var snap = MediaSnapshot()
    private var processedCacheKey = ""
    private var processedArt: NSImage?
    private var btnPrev = NSRect.zero, btnPlay = NSRect.zero, btnNext = NSRect.zero, btnLyrics = NSRect.zero

    init(media: MediaService, onSaveSettings: @escaping () -> Void) {
        self.media = media
        self.onSaveSettings = onSaveSettings
        super.init(frame: .zero)
    }
    required init?(coder: NSCoder) { fatalError() }

    override func onMediaUpdated(_ snap: MediaSnapshot) {
        self.snap = snap
        needsDisplay = true
    }

    override func onFastTick() {
        if snap.hasSession && snap.isPlaying { needsDisplay = true }
    }

    override func handleClick(at p: NSPoint) -> Bool {
        if btnPrev.contains(p) { media.skipPrevious(); return true }
        if btnPlay.contains(p) { media.togglePlayPause(); return true }
        if btnNext.contains(p) { media.skipNext(); return true }
        if btnLyrics.contains(p) {
            settings.showLyrics.toggle()
            onSaveSettings()
            needsDisplay = true
            return true
        }
        return false
    }

    override func draw(_ dirtyRect: NSRect) {
        super.draw(dirtyRect)
        let w = bounds.width, h = bounds.height
        guard w > 80 && h > 80 else { return }

        // Soft ambient glow (skipped in Night Red)
        if settings.subtleAlbumGlow, let dom = snap.dominantColor, theme.id != "night-red", snap.hasSession {
            if let grad = NSGradient(starting: dom.withAlphaComponent(0.12), ending: NSColor.clear) {
                grad.draw(in: bounds, relativeCenterPosition: NSPoint(x: -0.5, y: 0.2))
            }
        }

        let pad: CGFloat = 18
        let showArt = settings.showAlbumArt && w > 240 && h > 120
        let artSize = showArt ? max(64, min(168, min(h * 0.54, w * 0.34))) : 0
        let controlsY = h - 50
        let progY = controlsY - 20
        let topH = max(50, progY - pad - 10)

        if showArt {
            let artRect = NSRect(x: pad, y: pad + (topH - artSize) / 2.0, width: artSize, height: artSize)
            let ap = NSBezierPath(roundedRect: artRect, xRadius: max(10, artSize * 0.12), yRadius: max(10, artSize * 0.12))
            theme.flipCard.setFill(); ap.fill()
            NSGraphicsContext.saveGraphicsState()
            ap.addClip()
            if let img = snap.artwork, let matched = themeMatchedArt(trackKey: snap.trackKey, raw: img) {
                matched.draw(in: artRect, from: .zero, operation: .sourceOver, fraction: 1.0, respectFlipped: true, hints: nil)
                theme.background.withAlphaComponent(CGFloat(max(0, min(0.82, settings.albumArtDim)))).setFill()
                artRect.fill()
            } else {
                drawCentered("♪", in: artRect, font: activeFont(size: artSize * 0.34, weight: .light), color: theme.textMuted.withAlphaComponent(0.5))
            }
            NSGraphicsContext.restoreGraphicsState()
            theme.border.setStroke(); ap.lineWidth = 1; ap.stroke()
        }

        let tx = showArt ? (pad + artSize + 16) : pad
        let tw = max(60, w - tx - pad)
        let titleFz = max(14, min(26, h * 0.088) * min(1.2, fontScale))
        let artistFz = max(11, min(17, h * 0.056) * min(1.2, fontScale))
        let srcText = snap.hasSession ? (snap.sourceApp.isEmpty ? "NOW PLAYING" : snap.sourceApp.uppercased()) : "MEDIA"
        let titleText = snap.hasSession ? (snap.title.isEmpty ? "Untitled" : snap.title) : "Nothing playing"
        let artistText = snap.hasSession ? (snap.artist.isEmpty ? snap.album : snap.artist) : "Spotify · Apple Music"

        let metaStartY = pad + max(0, (topH - (settings.showLyrics && snap.hasSession ? 116 : 66)) / 2.0)
        drawText(srcText, in: NSRect(x: tx, y: metaStartY, width: tw, height: 16), font: activeFont(size: 10, weight: .semibold), color: theme.accent)
        drawText(titleText, in: NSRect(x: tx, y: metaStartY + 15, width: tw, height: titleFz + 8), font: activeFont(size: titleFz, weight: .semibold), color: theme.textPrimary)
        drawText(artistText, in: NSRect(x: tx, y: metaStartY + 18 + titleFz + 4, width: tw, height: artistFz + 6), font: activeFont(size: artistFz, weight: .regular), color: theme.textMuted)

        if settings.showLyrics && settings.fetchSyncedLyrics && snap.hasSession {
            let ly = metaStartY + 26 + titleFz + artistFz + 6
            let lFz = max(11, min(15, h * 0.048))
            if !snap.syncedLyrics.isEmpty {
                let pos = snap.livePosition()
                var idx = -1
                for i in 0..<snap.syncedLyrics.count {
                    if snap.syncedLyrics[i].time <= pos { idx = i } else { break }
                }
                let prev = idx > 0 ? snap.syncedLyrics[idx - 1].text : ""
                let curr = idx >= 0 ? snap.syncedLyrics[idx].text : "· · ·"
                let next = (idx + 1 < snap.syncedLyrics.count) ? snap.syncedLyrics[idx + 1].text : ""
                drawText(prev, in: NSRect(x: tx, y: ly, width: tw, height: 18), font: activeFont(size: lFz * 0.85, weight: .regular), color: theme.textMuted.withAlphaComponent(0.48))
                drawText(curr, in: NSRect(x: tx, y: ly + 17, width: tw, height: 22), font: activeFont(size: lFz, weight: .semibold), color: theme.textPrimary)
                drawText(next, in: NSRect(x: tx, y: ly + 38, width: tw, height: 18), font: activeFont(size: lFz * 0.85, weight: .regular), color: theme.textMuted.withAlphaComponent(0.48))
            } else if !snap.lyricsStatus.isEmpty {
                drawText(snap.lyricsStatus, in: NSRect(x: tx, y: ly + 12, width: tw, height: 20), font: activeFont(size: lFz * 0.9, weight: .regular), color: theme.textMuted)
            }
        }

        // Progress bar
        let live = snap.livePosition()
        let frac = (snap.hasSession && snap.duration > 0) ? max(0, min(1, live / snap.duration)) : 0
        drawText(fmt(live), in: NSRect(x: pad, y: progY - 5, width: 38, height: 14), font: monoFont(size: 10), color: theme.textMuted)
        drawText(fmt(snap.duration), in: NSRect(x: w - pad - 38, y: progY - 5, width: 38, height: 14), font: monoFont(size: 10), color: theme.textMuted, align: .right)
        let tr = NSRect(x: pad + 44, y: progY, width: max(20, w - (pad + 44) * 2), height: 3.5)
        theme.textPrimary.withAlphaComponent(0.11).setFill(); NSBezierPath(roundedRect: tr, xRadius: 2, yRadius: 2).fill()
        if frac > 0.005 {
            let fr = NSRect(x: tr.minX, y: tr.minY, width: tr.width * CGFloat(frac), height: tr.height)
            theme.accent.setFill(); NSBezierPath(roundedRect: fr, xRadius: 2, yRadius: 2).fill()
        }

        // Controls
        let cx = w / 2.0
        btnPrev = NSRect(x: cx - 64, y: controlsY + 4, width: 32, height: 32)
        btnPlay = NSRect(x: cx - 20, y: controlsY, width: 40, height: 40)
        btnNext = NSRect(x: cx + 32, y: controlsY + 4, width: 32, height: 32)
        drawCircleBtn(btnPrev, glyph: "⟨⟨", primary: false)
        drawCircleBtn(btnPlay, glyph: snap.isPlaying ? "⏸" : "▶", primary: true)
        drawCircleBtn(btnNext, glyph: "⟩⟩", primary: false)

        btnLyrics = NSRect(x: w - pad - 60, y: controlsY + 9, width: 60, height: 22)
        let lp = NSBezierPath(roundedRect: btnLyrics, xRadius: 10, yRadius: 10)
        (settings.showLyrics ? theme.accentDim : theme.textPrimary.withAlphaComponent(0.06)).setFill(); lp.fill()
        (settings.showLyrics ? theme.accent.withAlphaComponent(0.6) : theme.border).setStroke(); lp.lineWidth = 1; lp.stroke()
        drawCentered("LYRICS", in: btnLyrics, font: activeFont(size: 9.5, weight: .semibold), color: settings.showLyrics ? theme.accent : theme.textMuted)
    }

    private func drawCircleBtn(_ rect: NSRect, glyph: String, primary: Bool) {
        let p = NSBezierPath(ovalIn: rect)
        (primary ? theme.accentDim : theme.textPrimary.withAlphaComponent(0.06)).setFill(); p.fill()
        (primary ? theme.accent.withAlphaComponent(0.6) : theme.border).setStroke(); p.lineWidth = 1; p.stroke()
        drawCentered(glyph, in: rect, font: activeFont(size: primary ? 13 : 10, weight: .semibold), color: primary ? theme.accent : theme.textPrimary)
    }

    private func themeMatchedArt(trackKey: String, raw: NSImage) -> NSImage? {
        let match = max(0, min(1, theme.id == "night-red" ? max(settings.albumArtThemeMatch, 0.92) : settings.albumArtThemeMatch))
        let fg = theme.textPrimary.usingColorSpace(.sRGB) ?? theme.textPrimary
        let bg = theme.surface.usingColorSpace(.sRGB) ?? theme.surface
        let ac = theme.accent.usingColorSpace(.sRGB) ?? theme.accent
        let themeTextLuma = 0.299 * Double(fg.redComponent) + 0.587 * Double(fg.greenComponent) + 0.114 * Double(fg.blueComponent)
        let maxLuma = max(0.22, min(0.88, min(settings.albumArtMaxLuminance, themeTextLuma * 0.92)))

        let key = "\(trackKey)|\(theme.id)|\(String(format: "%.2f", match))|\(String(format: "%.2f", maxLuma))"
        if key == processedCacheKey, let cached = processedArt { return cached }

        guard let cg = raw.cgImage(forProposedRect: nil, context: nil, hints: nil) else { return raw }
        let w = min(220, cg.width), h = min(220, cg.height)
        guard w > 0, h > 0 else { return raw }
        var px = [UInt8](repeating: 0, count: w * h * 4)
        guard let ctx = CGContext(data: &px, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w * 4,
                                  space: CGColorSpaceCreateDeviceRGB(),
                                  bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return raw }
        ctx.draw(cg, in: CGRect(x: 0, y: 0, width: w, height: h))

        let targetR = Double(fg.redComponent) * 0.72 + Double(ac.redComponent) * 0.28
        let targetG = Double(fg.greenComponent) * 0.72 + Double(ac.greenComponent) * 0.28
        let targetB = Double(fg.blueComponent) * 0.72 + Double(ac.blueComponent) * 0.28
        let bgR = Double(bg.redComponent), bgG = Double(bg.greenComponent), bgB = Double(bg.blueComponent)

        for i in stride(from: 0, to: px.count, by: 4) {
            let r = Double(px[i]) / 255.0, g = Double(px[i + 1]) / 255.0, b = Double(px[i + 2]) / 255.0
            let luma = 0.299 * r + 0.587 * g + 0.114 * b
            let clamped = pow(luma, 1.12) * maxLuma
            let t = clamped / max(0.1, maxLuma)
            let tr = bgR + (targetR - bgR) * t
            let tg = bgG + (targetG - bgG) * t
            let tb = bgB + (targetB - bgB) * t

            let scale = luma > 0.001 ? (clamped / luma) : 0
            var or = min(maxLuma * 1.1, r * scale), og = min(maxLuma * 1.1, g * scale), ob = min(maxLuma * 1.1, b * scale)
            let om = (or + og + ob) / 3.0
            or = or * 0.72 + om * 0.28; og = og * 0.72 + om * 0.28; ob = ob * 0.72 + om * 0.28

            px[i] = UInt8(max(0, min(255, (or * (1 - match) + tr * match) * 255)))
            px[i + 1] = UInt8(max(0, min(255, (og * (1 - match) + tg * match) * 255)))
            px[i + 2] = UInt8(max(0, min(255, (ob * (1 - match) + tb * match) * 255)))
        }

        if let outCg = ctx.makeImage() {
            let outImg = NSImage(cgImage: outCg, size: NSSize(width: w, height: h))
            processedCacheKey = key
            processedArt = outImg
            return outImg
        }
        return raw
    }

    private func fmt(_ t: TimeInterval) -> String {
        let s = max(0, Int(t))
        return String(format: "%d:%02d", s / 60, s % 60)
    }
}

// MARK: - Visualizer Widget (12 styles matching Windows)
final class VisualizerWidgetView: VesperWidgetView {
    override var kind: WidgetKind { return .Visualizer }
    override var displayTitle: String { return "Visualizer" }
    private let audio: AudioVisualizerService
    private let onSaveSettings: () -> Void
    private var bands: [Float] = Array(repeating: 0.05, count: 44)
    private var peaks: [Float] = Array(repeating: 0.05, count: 44)
    private var level: Float = 0
    private var phase: Double = 0
    private var albumColor: NSColor?
    private var pillRect = NSRect.zero

    init(audio: AudioVisualizerService, onSaveSettings: @escaping () -> Void) {
        self.audio = audio
        self.onSaveSettings = onSaveSettings
        super.init(frame: .zero)
    }
    required init?(coder: NSCoder) { fatalError() }

    override func onMediaUpdated(_ snap: MediaSnapshot) { albumColor = snap.dominantColor }

    override func onFastTick() {
        let res = audio.sample(count: max(12, min(96, settings.visualizerBarCount)),
                               sensitivity: settings.visualizerSensitivity,
                               smoothing: settings.visualizerSmoothing,
                               autoGain: settings.visualizerAutoGain,
                               idleBreathe: settings.visualizerIdleBreathe)
        bands = res.bands; peaks = res.peaks; level = res.level
        phase += 0.035 + Double(level) * 0.065
        needsDisplay = true
    }

    override func handleClick(at p: NSPoint) -> Bool {
        if pillRect.contains(p) {
            let all = VisualizerStyle.allCases
            let cur = settings.getVisualizerStyle()
            let idx = all.firstIndex(of: cur) ?? 0
            settings.visualizerStyleName = all[(idx + 1) % all.count].rawValue
            onSaveSettings()
            needsDisplay = true
            return true
        }
        return false
    }

    private func resolveColor(_ t: Double) -> NSColor {
        switch settings.getVisualizerColorMode() {
        case .SoftText: return theme.textPrimary
        case .AlbumTint:
            if let ac = albumColor, theme.id != "night-red" { return ac }
            return theme.accent
        case .SubtleGradient:
            let a = theme.accent.usingColorSpace(.sRGB) ?? theme.accent
            let b = theme.textPrimary.usingColorSpace(.sRGB) ?? theme.textPrimary
            let k = CGFloat(t * 0.65)
            return NSColor(srgbRed: a.redComponent + (b.redComponent - a.redComponent) * k,
                           green: a.greenComponent + (b.greenComponent - a.greenComponent) * k,
                           blue: a.blueComponent + (b.blueComponent - a.blueComponent) * k, alpha: 1.0)
        case .Accent: return theme.accent
        }
    }

    override func draw(_ dirtyRect: NSRect) {
        super.draw(dirtyRect)
        let w = bounds.width, h = bounds.height
        guard w > 30 && h > 30 else { return }

        let padX: CGFloat = 20, padY: CGFloat = 22
        let drawW = max(10, w - padX * 2), drawH = max(10, h - padY * 2)
        let n = bands.count
        let barRatio = CGFloat(max(0.22, min(0.90, settings.visualizerBarWidth)))
        let style = settings.getVisualizerStyle()

        switch style {
        case .Bars, .MirroredWave:
            let step = drawW / CGFloat(n)
            let barW = max(2, step * barRatio)
            let midY = h / 2.0
            let isMir = (style == .MirroredWave) || settings.visualizerMirror
            for i in 0..<n {
                let bi = style == .MirroredWave ? min(n - 1, Int(abs(Double(i) - Double(n) / 2.0) / max(1, Double(n) / 2.0) * Double(n - 1))) : i
                let v = CGFloat(max(0.03, bands[bi]))
                let bh = v * (isMir ? drawH * 0.48 : drawH)
                let x = padX + CGFloat(i) * step + (step - barW) / 2
                let c = resolveColor(Double(i) / Double(max(1, n - 1)))
                c.withAlphaComponent(0.45 + v * 0.52).setFill()
                let rect = isMir ? NSRect(x: x, y: midY - bh, width: barW, height: bh * 2) : NSRect(x: x, y: h - padY - bh, width: barW, height: bh)
                NSBezierPath(roundedRect: rect, xRadius: min(barW / 2, 4), yRadius: min(barW / 2, 4)).fill()
            }

        case .RadialRing, .DoubleHalo:
            let cx = w / 2, cy = h / 2, minD = min(drawW, drawH)
            let baseR = minD * (style == .DoubleHalo ? 0.32 : 0.25) + CGFloat(level) * minD * 0.035
            let maxBar = minD * (style == .DoubleHalo ? 0.12 : 0.22)
            for i in 0..<n {
                let a = CGFloat(Double(i) * 2 * .pi / Double(n) + phase * 0.09)
                let v = CGFloat(max(0.04, bands[i]))
                let c = resolveColor(Double(i) / Double(n))
                let p = NSBezierPath()
                p.move(to: NSPoint(x: cx + cos(a) * baseR, y: cy + sin(a) * baseR))
                p.line(to: NSPoint(x: cx + cos(a) * (baseR + v * maxBar), y: cy + sin(a) * (baseR + v * maxBar)))
                c.withAlphaComponent(0.42 + v * 0.55).setStroke()
                p.lineWidth = 2.0; p.lineCapStyle = .round; p.stroke()
            }
            if style == .DoubleHalo {
                let innerR = minD * 0.17 + CGFloat(level) * minD * 0.035
                resolveColor(0.2).withAlphaComponent(0.16 + CGFloat(level) * 0.2).setFill()
                NSBezierPath(ovalIn: NSRect(x: cx - innerR * 0.72, y: cy - innerR * 0.72, width: innerR * 1.44, height: innerR * 1.44)).fill()
            }

        case .HorizonLine, .MinimalLine:
            let midY = h / 2.0
            let c = resolveColor(0.3)
            if style == .HorizonLine {
                let p = NSBezierPath()
                for i in 0..<n {
                    let x = padX + drawW * CGFloat(i) / CGFloat(max(1, n - 1))
                    let env = sin(Double.pi * Double(i) / Double(max(1, n - 1)))
                    let off = CGFloat(Double(bands[i]) * Double(drawH) * 0.45 * env * sin(Double(i) * 0.85 + phase * 1.9))
                    let pt = NSPoint(x: x, y: midY - off)
                    if i == 0 { p.move(to: pt) } else { p.line(to: pt) }
                }
                c.withAlphaComponent(0.88).setStroke(); p.lineWidth = 2.2; p.lineCapStyle = .round; p.stroke()
            } else {
                let step = drawW / CGFloat(n)
                for i in 0..<n {
                    let v = CGFloat(max(0.02, bands[i]))
                    let x = padX + CGFloat(i) * step + step / 2
                    let hh = v * drawH * 0.44
                    let p = NSBezierPath()
                    p.move(to: NSPoint(x: x, y: midY - hh)); p.line(to: NSPoint(x: x, y: midY + hh))
                    c.withAlphaComponent(0.4 + v * 0.55).setStroke(); p.lineWidth = 1.6; p.lineCapStyle = .round; p.stroke()
                }
            }

        case .SoftDots, .LedSegments:
            let step = drawW / CGFloat(n)
            let rows = max(4, min(12, Int(drawH / (style == .LedSegments ? 10 : 14))))
            let rowStep = drawH / CGFloat(rows)
            for i in 0..<n {
                let lit = Int(round(Double(bands[i]) * Double(rows)))
                let c = resolveColor(Double(i) / Double(max(1, n - 1)))
                for r in 0..<rows {
                    let y = h - padY - CGFloat(r + 1) * rowStep + 2
                    let active = r < lit
                    c.withAlphaComponent(active ? (0.45 + CGFloat(r) / CGFloat(rows) * 0.48) : 0.08).setFill()
                    if style == .SoftDots {
                        let dr = max(1.8, min(4.5, min(step, rowStep) * 0.28))
                        NSBezierPath(ovalIn: NSRect(x: padX + CGFloat(i) * step + step / 2 - dr, y: y + rowStep / 2 - dr, width: dr * 2, height: dr * 2)).fill()
                    } else {
                        let bw = max(3, step * barRatio * 0.85)
                        NSBezierPath(roundedRect: NSRect(x: padX + CGFloat(i) * step + (step - bw) / 2, y: y, width: bw, height: max(2.5, rowStep * 0.6)), xRadius: 1.5, yRadius: 1.5).fill()
                    }
                }
            }

        case .Ribbon, .TwinScope:
            let p = NSBezierPath()
            let baseY = style == .TwinScope ? (h / 2) : (h - padY)
            p.move(to: NSPoint(x: padX, y: baseY))
            for i in 0..<n {
                let x = padX + drawW * CGFloat(i) / CGFloat(max(1, n - 1))
                let off = CGFloat(bands[i]) * drawH * (style == .TwinScope ? 0.44 : 0.85)
                p.line(to: NSPoint(x: x, y: baseY - off))
            }
            p.line(to: NSPoint(x: padX + drawW, y: baseY)); p.close()
            let c = resolveColor(0.3)
            c.withAlphaComponent(0.28).setFill(); p.fill()
            c.withAlphaComponent(0.8).setStroke(); p.lineWidth = 1.6; p.stroke()

        case .CircularWave:
            let cx = w / 2, cy = h / 2, minD = min(drawW, drawH), baseR = minD * 0.27, amp = minD * 0.18
            let p = NSBezierPath()
            for i in 0...n {
                let bi = i % n
                let sym = min(n - 1, bi < n / 2 ? bi * 2 : (n - bi) * 2)
                let a = CGFloat(Double(i) * 2 * .pi / Double(n) + phase * 0.22)
                let r = baseR + CGFloat(bands[sym]) * amp
                let pt = NSPoint(x: cx + cos(a) * r, y: cy + sin(a) * r)
                if i == 0 { p.move(to: pt) } else { p.line(to: pt) }
            }
            p.close()
            let c = resolveColor(0.25)
            c.withAlphaComponent(0.14).setFill(); p.fill()
            c.withAlphaComponent(0.85).setStroke(); p.lineWidth = 2.0; p.stroke()

        case .Constellation:
            let cnt = max(10, min(26, n))
            var pts: [NSPoint] = []
            for i in 0..<cnt {
                let v = Double(bands[i % n])
                let x = padX + drawW * CGFloat(i) / CGFloat(max(1, cnt - 1))
                let drift = sin(Double(i) * 1.47 + phase * 0.65) * 0.35 + 0.5
                let y = padY + drawH * CGFloat(1.0 - max(0.08, min(0.95, drift * 0.55 + v * 0.45)))
                pts.append(NSPoint(x: x, y: y))
            }
            let c = resolveColor(0.35)
            for i in 0..<cnt {
                for j in (i + 1)..<min(cnt, i + 4) {
                    let dx = pts[i].x - pts[j].x, dy = pts[i].y - pts[j].y
                    let d = sqrt(dx * dx + dy * dy)
                    if d < drawW * 0.24 {
                        let lp = NSBezierPath(); lp.move(to: pts[i]); lp.line(to: pts[j])
                        c.withAlphaComponent(0.35 * (1 - d / (drawW * 0.24))).setStroke(); lp.lineWidth = 1; lp.stroke()
                    }
                }
            }
            for i in 0..<cnt {
                let r = CGFloat(2.2 + bands[i % n] * 5.0)
                c.withAlphaComponent(0.85).setFill()
                NSBezierPath(ovalIn: NSRect(x: pts[i].x - r, y: pts[i].y - r, width: r * 2, height: r * 2)).fill()
            }
        }

        // Style cycle badge
        let label = settings.getVisualizerStyle().rawValue.uppercased() + " ↻"
        let pillW = max(72, CGFloat(label.count) * 6.5 + 16)
        pillRect = NSRect(x: w - pillW - 12, y: 10, width: pillW, height: 20)
        let bp = NSBezierPath(roundedRect: pillRect, xRadius: 9, yRadius: 9)
        theme.background.withAlphaComponent(0.6).setFill(); bp.fill()
        theme.border.setStroke(); bp.lineWidth = 1; bp.stroke()
        drawCentered(label, in: pillRect, font: activeFont(size: 9, weight: .semibold), color: theme.textMuted)
    }
}

// MARK: - Calendar Widget
final class CalendarWidgetView: VesperWidgetView {
    override var kind: WidgetKind { return .Calendar }
    override var displayTitle: String { return "Calendar" }
    private var viewMonth: Date = Calendar.current.date(from: Calendar.current.dateComponents([.year, .month], from: Date())) ?? Date()
    private var btnPrev = NSRect.zero, btnNext = NSRect.zero

    override func handleClick(at p: NSPoint) -> Bool {
        if btnPrev.contains(p) {
            if let d = Calendar.current.date(byAdding: .month, value: -1, to: viewMonth) { viewMonth = d; needsDisplay = true }
            return true
        }
        if btnNext.contains(p) {
            if let d = Calendar.current.date(byAdding: .month, value: 1, to: viewMonth) { viewMonth = d; needsDisplay = true }
            return true
        }
        return false
    }

    override func draw(_ dirtyRect: NSRect) {
        super.draw(dirtyRect)
        let w = bounds.width, h = bounds.height
        guard w > 60 && h > 60 else { return }
        let pad: CGFloat = 16
        let df = DateFormatter(); df.dateFormat = "MMMM yyyy"
        drawText(df.string(from: viewMonth).uppercased(), in: NSRect(x: pad, y: 14, width: w - pad * 2 - 48, height: 20),
                 font: activeFont(size: max(11, min(17, min(w, h) * 0.068)), weight: .semibold), color: theme.textPrimary)
        btnPrev = NSRect(x: w - pad - 44, y: 12, width: 20, height: 20)
        btnNext = NSRect(x: w - pad - 20, y: 12, width: 20, height: 20)
        drawCentered("‹", in: btnPrev, font: activeFont(size: 14, weight: .regular), color: theme.textMuted)
        drawCentered("›", in: btnNext, font: activeFont(size: 14, weight: .regular), color: theme.textMuted)

        let colW = (w - pad * 2) / 7.0
        let days = ["M", "T", "W", "T", "F", "S", "S"]
        for i in 0..<7 {
            drawCentered(days[i], in: NSRect(x: pad + CGFloat(i) * colW, y: 38, width: colW, height: 16),
                         font: activeFont(size: 9.5, weight: .semibold), color: theme.textMuted.withAlphaComponent(0.7))
        }

        let cal = Calendar.current
        let range = cal.range(of: .day, in: .month, for: viewMonth) ?? 1..<32
        let wd = cal.component(.weekday, from: viewMonth)
        let offset = (wd + 5) % 7 // Monday = 0
        let today = cal.dateComponents([.year, .month, .day], from: Date())
        let vm = cal.dateComponents([.year, .month], from: viewMonth)
        let cellH = max(14, (h - 68) / 6.0)
        let fz = max(9, min(14.5, min(w, h) * 0.052))

        for d in range {
            let slot = offset + d - 1
            let row = slot / 7, col = slot % 7
            let r = NSRect(x: pad + CGFloat(col) * colW + 2, y: 56 + CGFloat(row) * cellH + 1, width: colW - 4, height: cellH - 2)
            let isToday = (vm.year == today.year && vm.month == today.month && d == today.day)
            if isToday {
                let p = NSBezierPath(roundedRect: r, xRadius: max(5, fz * 0.6), yRadius: max(5, fz * 0.6))
                theme.accentDim.setFill(); p.fill()
                theme.accent.withAlphaComponent(0.72).setStroke(); p.lineWidth = 1; p.stroke()
            }
            drawCentered("\(d)", in: r, font: activeFont(size: fz, weight: isToday ? .semibold : .regular), color: isToday ? theme.accent : theme.textPrimary)
        }
    }
}

// MARK: - Pomodoro Widget
final class PomodoroWidgetView: VesperWidgetView {
    override var kind: WidgetKind { return .Pomodoro }
    override var displayTitle: String { return "Pomodoro" }
    private var phase = 0 // 0=focus,1=short,2=long
    private var remaining = 25 * 60
    private var total = 25 * 60
    private var completed = 0
    private var running = false
    private var btnReset = NSRect.zero, btnStart = NSRect.zero, btnSkip = NSRect.zero

    override func configure(theme: ThemePalette, settings: AppSettings, fontScale: Double) {
        if !running { resetPhaseDur() }
        super.configure(theme: theme, settings: settings, fontScale: fontScale)
    }

    private func resetPhaseDur() {
        let mins = phase == 0 ? max(1, settings.pomodoroFocusMin) : (phase == 1 ? max(1, settings.pomodoroShortBreakMin) : max(1, settings.pomodoroLongBreakMin))
        total = mins * 60; remaining = total
    }

    private func advance(_ finished: Bool) {
        if finished && phase == 0 { completed += 1 }
        phase = phase == 0 ? ((completed > 0 && completed % 4 == 0) ? 2 : 1) : 0
        running = false; resetPhaseDur()
        if finished && settings.pomodoroPlayChime { NSSound(named: "Glass")?.play() }
        needsDisplay = true
    }

    override func onSecondTick() {
        guard running else { return }
        remaining -= 1
        if remaining <= 0 { advance(true) } else { needsDisplay = true }
    }

    override func handleClick(at p: NSPoint) -> Bool {
        if btnReset.contains(p) { running = false; resetPhaseDur(); needsDisplay = true; return true }
        if btnStart.contains(p) { running.toggle(); needsDisplay = true; return true }
        if btnSkip.contains(p) { advance(false); return true }
        return false
    }

    override func draw(_ dirtyRect: NSRect) {
        super.draw(dirtyRect)
        let w = bounds.width, h = bounds.height
        guard w > 60 && h > 60 else { return }
        let dial = max(60, min(w - 28, h - 62))
        let cx = w / 2, cy = (h - 38) / 2
        let stroke = max(3.5, min(7, dial * 0.042))
        let r = (dial - stroke) / 2

        let track = NSBezierPath(ovalIn: NSRect(x: cx - r, y: cy - r, width: r * 2, height: r * 2))
        theme.textPrimary.withAlphaComponent(0.1).setStroke(); track.lineWidth = stroke; track.stroke()

        let frac = total > 0 ? CGFloat(max(0, min(1, Double(remaining) / Double(total)))) : 0
        if frac > 0.005 {
            let arc = NSBezierPath()
            arc.appendArc(withCenter: NSPoint(x: cx, y: cy), radius: r, startAngle: -90, endAngle: -90 + 360 * frac, clockwise: false)
            theme.accent.setStroke(); arc.lineWidth = stroke; arc.lineCapStyle = .round; arc.stroke()
        }

        let pName = phase == 0 ? "FOCUS" : (phase == 1 ? "SHORT BREAK" : "LONG BREAK")
        drawCentered(pName, in: NSRect(x: 8, y: cy - dial * 0.24, width: w - 16, height: 16), font: activeFont(size: max(8.5, min(11, dial * 0.075)), weight: .semibold), color: theme.accent)
        drawCentered(String(format: "%02d:%02d", remaining / 60, remaining % 60), in: NSRect(x: 8, y: cy - 18, width: w - 16, height: 34), font: monoFont(size: max(14, min(36, dial * 0.24)), weight: .bold), color: theme.textPrimary)

        let by = h - 38
        btnReset = NSRect(x: cx - 64, y: by, width: 28, height: 24)
        btnStart = NSRect(x: cx - 30, y: by, width: 60, height: 24)
        btnSkip = NSRect(x: cx + 36, y: by, width: 28, height: 24)
        drawPill(btnReset, text: "↻", primary: false)
        drawPill(btnStart, text: running ? "PAUSE" : "START", primary: true)
        drawPill(btnSkip, text: "→", primary: false)
    }

    private func drawPill(_ r: NSRect, text: String, primary: Bool) {
        let p = NSBezierPath(roundedRect: r, xRadius: 11, yRadius: 11)
        (primary ? theme.accentDim : theme.textPrimary.withAlphaComponent(0.06)).setFill(); p.fill()
        (primary ? theme.accent.withAlphaComponent(0.65) : theme.border).setStroke(); p.lineWidth = 1; p.stroke()
        drawCentered(text, in: r, font: activeFont(size: 9.5, weight: .semibold), color: primary ? theme.accent : theme.textPrimary)
    }
}

// MARK: - Stopwatch Widget
final class StopwatchWidgetView: VesperWidgetView {
    override var kind: WidgetKind { return .Stopwatch }
    override var displayTitle: String { return "Stopwatch" }
    private var running = false
    private var accumulated: TimeInterval = 0
    private var startedAt: Date?
    private var laps: [TimeInterval] = []
    private var btnReset = NSRect.zero, btnStart = NSRect.zero, btnLap = NSRect.zero

    private func elapsed() -> TimeInterval {
        return accumulated + (running && startedAt != nil ? Date().timeIntervalSince(startedAt!) : 0)
    }

    override func onFastTick() { if running { needsDisplay = true } }

    override func handleClick(at p: NSPoint) -> Bool {
        if btnReset.contains(p) { running = false; accumulated = 0; startedAt = nil; laps.removeAll(); needsDisplay = true; return true }
        if btnStart.contains(p) {
            if running { accumulated = elapsed(); startedAt = nil; running = false }
            else { startedAt = Date(); running = true }
            needsDisplay = true; return true
        }
        if btnLap.contains(p) {
            let e = elapsed()
            if e > 0 { laps.insert(e, at: 0); if laps.count > 6 { laps.removeLast() }; needsDisplay = true }
            return true
        }
        return false
    }

    override func draw(_ dirtyRect: NSRect) {
        super.draw(dirtyRect)
        let w = bounds.width, h = bounds.height
        drawCentered("STOPWATCH", in: NSRect(x: 8, y: 14, width: w - 16, height: 16), font: activeFont(size: 10, weight: .semibold), color: theme.accent)
        let e = elapsed()
        let str = String(format: "%02d:%02d.%02d", Int(e) / 60, Int(e) % 60, Int((e * 100).truncatingRemainder(dividingBy: 100)))
        drawCentered(str, in: NSRect(x: 8, y: 34, width: w - 16, height: 42), font: monoFont(size: max(18, min(36, w * 0.145)), weight: .bold), color: theme.textPrimary)

        for (i, lt) in laps.enumerated() {
            let y = 80 + CGFloat(i) * 16
            if y > h - 50 { break }
            drawText(String(format: "LAP %02d", laps.count - i), in: NSRect(x: 18, y: y, width: 60, height: 14), font: activeFont(size: 9.5, weight: .semibold), color: theme.textMuted)
            drawText(String(format: "%02d:%02d.%02d", Int(lt) / 60, Int(lt) % 60, Int((lt * 100).truncatingRemainder(dividingBy: 100))),
                     in: NSRect(x: w - 98, y: y, width: 80, height: 14), font: monoFont(size: 10), color: theme.textPrimary, align: .right)
        }

        let cx = w / 2, by = h - 38
        btnReset = NSRect(x: cx - 64, y: by, width: 28, height: 24)
        btnStart = NSRect(x: cx - 30, y: by, width: 60, height: 24)
        btnLap = NSRect(x: cx + 36, y: by, width: 38, height: 24)
        for (r, txt, pr) in [(btnReset, "↻", false), (btnStart, running ? "PAUSE" : "START", true), (btnLap, "LAP", false)] {
            let p = NSBezierPath(roundedRect: r, xRadius: 11, yRadius: 11)
            (pr ? theme.accentDim : theme.textPrimary.withAlphaComponent(0.06)).setFill(); p.fill()
            (pr ? theme.accent.withAlphaComponent(0.65) : theme.border).setStroke(); p.lineWidth = 1; p.stroke()
            drawCentered(txt, in: r, font: activeFont(size: 9.5, weight: .semibold), color: pr ? theme.accent : theme.textPrimary)
        }
    }
}

// MARK: - Weather Widget
final class WeatherWidgetView: VesperWidgetView {
    override var kind: WidgetKind { return .Weather }
    override var displayTitle: String { return "Weather" }
    private let service: WeatherService
    private var data = WeatherData()

    init(service: WeatherService) {
        self.service = service
        super.init(frame: .zero)
    }
    required init?(coder: NSCoder) { fatalError() }

    override func onWeatherUpdated(_ data: WeatherData) { self.data = data; needsDisplay = true }

    override func draw(_ dirtyRect: NSRect) {
        super.draw(dirtyRect)
        let w = bounds.width, h = bounds.height, pad: CGFloat = 16
        guard w > 60 && h > 60 else { return }
        drawText(data.hasData ? data.cityName.uppercased() : "WEATHER", in: NSRect(x: pad, y: 14, width: w - pad * 2, height: 16), font: activeFont(size: 10, weight: .semibold), color: theme.accent)
        let tempStr = data.hasData ? WeatherService.formatTemp(data.tempC, fahrenheit: settings.weatherUseFahrenheit) : "--°"
        let fz = max(24, min(52, h * 0.28) * min(1.2, fontScale))
        drawText(tempStr, in: NSRect(x: pad, y: h * 0.22, width: w - pad * 2, height: fz + 10), font: activeFont(size: fz, weight: .light), color: theme.textPrimary)
        let cond = data.hasData ? data.condition : data.statusMessage
        drawText(cond, in: NSRect(x: pad, y: h - (h > 180 ? 78 : 48), width: w - pad * 2, height: 18), font: activeFont(size: 12, weight: .semibold), color: theme.textPrimary)
        if data.hasData {
            let meta = "H \(WeatherService.formatTemp(data.highC, fahrenheit: settings.weatherUseFahrenheit))  L \(WeatherService.formatTemp(data.lowC, fahrenheit: settings.weatherUseFahrenheit))  ·  \(data.humidity)%"
            drawText(meta, in: NSRect(x: pad, y: h - (h > 180 ? 60 : 30), width: w - pad * 2, height: 16), font: activeFont(size: 10.5, weight: .regular), color: theme.textMuted)
            if h > 180 && w > 190 && !data.hourly.isEmpty {
                let cw = (w - pad * 2) / CGFloat(data.hourly.count)
                for (i, it) in data.hourly.enumerated() {
                    let x = pad + CGFloat(i) * cw
                    drawCentered(it.hourLabel, in: NSRect(x: x, y: h - 38, width: cw, height: 13), font: activeFont(size: 9, weight: .regular), color: theme.textMuted)
                    drawCentered(WeatherService.formatTemp(it.tempC, fahrenheit: settings.weatherUseFahrenheit), in: NSRect(x: x, y: h - 24, width: cw, height: 14), font: activeFont(size: 10.5, weight: .semibold), color: theme.textPrimary)
                }
            }
        }
    }
}

// MARK: - System Stats Widget
final class SystemStatsWidgetView: VesperWidgetView {
    override var kind: WidgetKind { return .SystemStats }
    override var displayTitle: String { return "System" }
    private var stats = SystemStatsSnapshot()

    override func onStatsUpdated(_ stats: SystemStatsSnapshot) { self.stats = stats; needsDisplay = true }

    override func draw(_ dirtyRect: NSRect) {
        super.draw(dirtyRect)
        let w = bounds.width, h = bounds.height, pad: CGFloat = 16
        guard w > 60 && h > 60 else { return }
        drawText("SYSTEM", in: NSRect(x: pad, y: 12, width: 70, height: 16), font: activeFont(size: 10, weight: .semibold), color: theme.accent)
        let hrs = Int(stats.uptime) / 3600, mins = (Int(stats.uptime) % 3600) / 60
        drawText(String(format: "UP %dh %02dm", hrs, mins), in: NSRect(x: w - 96, y: 12, width: 80, height: 16), font: monoFont(size: 9.5), color: theme.textMuted, align: .right)

        var y: CGFloat = 34
        if settings.statsShowCpu { drawBar("CPU", String(format: "%.0f%%", stats.cpuPercent), stats.cpuPercent / 100.0, y: &y, w: w, pad: pad) }
        if settings.statsShowRam { drawBar("RAM", String(format: "%.1fG", stats.ramUsedGb), stats.ramPercent / 100.0, y: &y, w: w, pad: pad) }
        if settings.statsShowDisk { drawBar("DISK", String(format: "%.0fG FREE", stats.diskFreeGb), stats.diskPercent / 100.0, y: &y, w: w, pad: pad) }
        if settings.statsShowBattery && stats.hasBattery {
            drawBar(stats.isCharging ? "CHG" : "BAT", "\(stats.batteryPercent)%", Double(stats.batteryPercent) / 100.0, y: &y, w: w, pad: pad)
        }

        if h > 140 && settings.statsShowCpu && stats.cpuHistory.count > 2 {
            let sy = h - 32, sh: CGFloat = 22
            let p = NSBezierPath()
            for i in 0..<stats.cpuHistory.count {
                let x = pad + (w - pad * 2) * CGFloat(i) / CGFloat(stats.cpuHistory.count - 1)
                let py = sy + sh - CGFloat(max(0.03, min(1.0, stats.cpuHistory[i] / 100.0))) * (sh - 2)
                if i == 0 { p.move(to: NSPoint(x: x, y: py)) } else { p.line(to: NSPoint(x: x, y: py)) }
            }
            theme.accent.withAlphaComponent(0.75).setStroke(); p.lineWidth = 1.4; p.stroke()
        }
    }

    private func drawBar(_ label: String, _ val: String, _ frac: Double, y: inout CGFloat, w: CGFloat, pad: CGFloat) {
        let f = CGFloat(max(0.02, min(1.0, frac)))
        drawText(label, in: NSRect(x: pad, y: y, width: 60, height: 13), font: activeFont(size: 9.5, weight: .semibold), color: theme.textMuted)
        drawText(val, in: NSRect(x: w - pad - 80, y: y, width: 80, height: 13), font: monoFont(size: 10), color: theme.textPrimary, align: .right)
        let tr = NSRect(x: pad, y: y + 14, width: w - pad * 2, height: 3.5)
        theme.textPrimary.withAlphaComponent(0.09).setFill(); NSBezierPath(roundedRect: tr, xRadius: 2, yRadius: 2).fill()
        theme.accent.setFill(); NSBezierPath(roundedRect: NSRect(x: tr.minX, y: tr.minY, width: tr.width * f, height: tr.height), xRadius: 2, yRadius: 2).fill()
        y += 24
    }
}
