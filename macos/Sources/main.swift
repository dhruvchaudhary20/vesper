import AppKit
import Foundation

final class VesperAppDelegate: NSObject, NSApplicationDelegate {
    private var mainWindow: NSWindow?
    private var canvas: VesperCanvasView?
    private var settings = SettingsStore.load()
    private var settingsCtrl: SettingsWindowController?

    func applicationDidFinishLaunching(_ notification: Notification) {
        let args = CommandLine.arguments
        if args.contains("--settings") {
            openSettings(exitOnClose: true)
            return
        }
        launchVesper()
    }

    private func launchVesper() {
        let screen = NSScreen.main ?? NSScreen.screens.first!
        let win = NSWindow(contentRect: screen.frame,
                           styleMask: [.borderless],
                           backing: .buffered,
                           defer: false,
                           screen: screen)
        win.level = .screenSaver
        win.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        win.isOpaque = true
        win.backgroundColor = settings.effectiveTheme().background
        win.acceptsMouseMovedEvents = true

        let cv = VesperCanvasView(frame: NSRect(origin: .zero, size: screen.frame.size), settings: settings)
        cv.autoresizingMask = [.width, .height]
        cv.onExitRequested = { NSApplication.shared.terminate(nil) }
        cv.onOpenSettings = { [weak self] in self?.openSettings(exitOnClose: false) }
        win.contentView = cv
        win.makeKeyAndOrderFront(nil)
        win.makeFirstResponder(cv)
        NSApplication.shared.activate(ignoringOtherApps: true)

        cv.startServices()
        mainWindow = win
        canvas = cv
    }

    private func openSettings(exitOnClose: Bool) {
        let ctrl = SettingsWindowController(settings: settings) { [weak self] updated in
            self?.settings = updated
            self?.canvas?.applySettings(updated)
        }
        if exitOnClose {
            NotificationCenter.default.addObserver(forName: NSWindow.willCloseNotification, object: ctrl.window, queue: .main) { _ in
                NSApplication.shared.terminate(nil)
            }
        }
        settingsCtrl = ctrl
        ctrl.showWindow(nil)
        NSApplication.shared.activate(ignoringOtherApps: true)
    }

    func applicationWillTerminate(_ notification: Notification) {
        canvas?.stopServices()
    }
}

let app = NSApplication.shared
let delegate = VesperAppDelegate()
app.setActivationPolicy(.regular)
app.delegate = delegate
app.run()
