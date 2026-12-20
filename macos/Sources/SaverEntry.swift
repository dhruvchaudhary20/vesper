import AppKit
import ScreenSaver

@objc(VesperSaverView)
final class VesperSaverView: ScreenSaverView {
    private var canvas: VesperCanvasView?
    private var settings = SettingsStore.load()
    private var configController: SettingsWindowController?

    override init?(frame: NSRect, isPreview: Bool) {
        super.init(frame: frame, isPreview: isPreview)
        animationTimeInterval = 1.0
        if !isPreview {
            let cv = VesperCanvasView(frame: bounds, settings: settings)
            cv.autoresizingMask = [.width, .height]
            cv.onExitRequested = {
                // In macOS ScreenSaverEngine, pressing Esc or clicking terminates gracefully
                NSApplication.shared.terminate(nil)
            }
            cv.onOpenSettings = { [weak self] in
                guard let self = self else { return }
                let ctrl = SettingsWindowController(settings: self.settings) { updated in
                    self.settings = updated
                    self.canvas?.applySettings(updated)
                }
                self.configController = ctrl
                ctrl.showWindow(nil)
            }
            addSubview(cv)
            canvas = cv
        }
    }

    required init?(coder: NSCoder) {
        super.init(coder: coder)
    }

    override func startAnimation() {
        super.startAnimation()
        canvas?.startServices()
    }

    override func stopAnimation() {
        canvas?.stopServices()
        super.stopAnimation()
    }

    override func draw(_ rect: NSRect) {
        if isPreview {
            let theme = settings.effectiveTheme()
            theme.background.setFill()
            bounds.fill()
            let cw = (bounds.width - 24) / 2.0
            let ch = bounds.height - 32
            let left = NSRect(x: 8, y: 8, width: cw, height: ch)
            let right = NSRect(x: 16 + cw, y: 8, width: cw, height: ch)
            theme.flipCard.setFill()
            NSBezierPath(roundedRect: left, xRadius: 6, yRadius: 6).fill()
            NSBezierPath(roundedRect: right, xRadius: 6, yRadius: 6).fill()
            let cal = Calendar.current
            let now = Date()
            let h = settings.use24Hour ? cal.component(.hour, from: now) : ((cal.component(.hour, from: now) % 12 == 0) ? 12 : cal.component(.hour, from: now) % 12)
            let m = cal.component(.minute, from: now)
            let ps = NSMutableParagraphStyle(); ps.alignment = .center
            let attrs: [NSAttributedString.Key: Any] = [
                .font: NSFont.systemFont(ofSize: max(12, ch * 0.42), weight: .bold),
                .foregroundColor: theme.textPrimary,
                .paragraphStyle: ps
            ]
            (String(format: "%02d", h) as NSString).draw(in: NSRect(x: left.minX, y: left.midY - ch * 0.25, width: left.width, height: ch * 0.5), withAttributes: attrs)
            (String(format: "%02d", m) as NSString).draw(in: NSRect(x: right.minX, y: right.midY - ch * 0.25, width: right.width, height: ch * 0.5), withAttributes: attrs)
            let lAttrs: [NSAttributedString.Key: Any] = [
                .font: NSFont.systemFont(ofSize: 8, weight: .semibold),
                .foregroundColor: theme.accent,
                .paragraphStyle: ps
            ]
            ("VESPER" as NSString).draw(in: NSRect(x: 0, y: 4, width: bounds.width, height: 14), withAttributes: lAttrs)
        } else {
            super.draw(rect)
        }
    }

    override var hasConfigureSheet: Bool { return true }

    override var configureSheet: NSWindow? {
        let ctrl = SettingsWindowController(settings: settings) { [weak self] updated in
            self?.settings = updated
            self?.canvas?.applySettings(updated)
        }
        configController = ctrl
        return ctrl.window
    }
}
