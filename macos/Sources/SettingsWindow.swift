import AppKit
import Foundation

final class SettingsWindowController: NSWindowController {
    private let settings: AppSettings
    private let onApply: (AppSettings) -> Void
    private let weather: WeatherService
    private let tabView = NSTabView()
    private var cityLabel = NSTextField(labelWithString: "")
    private var cityQuery = NSTextField()
    private var cityDisplay = NSTextField()
    private var cityPopup = NSPopUpButton()
    private var lastResults: [CitySearchResult] = []

    init(settings: AppSettings, onApply: @escaping (AppSettings) -> Void) {
        self.settings = settings
        self.onApply = onApply
        self.weather = WeatherService(settings: settings)
        let win = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 640, height: 520),
                           styleMask: [.titled, .closable],
                           backing: .buffered, defer: false)
        win.title = "Vesper Settings"
        win.center()
        win.appearance = NSAppearance(named: .darkAqua)
        super.init(window: win)
        buildUI(in: win)
    }

    required init?(coder: NSCoder) { fatalError() }

    private func buildUI(in win: NSWindow) {
        let root = NSView(frame: NSRect(x: 0, y: 0, width: 640, height: 520))
        tabView.frame = NSRect(x: 16, y: 54, width: 608, height: 452)
        root.addSubview(tabView)

        tabView.addTabViewItem(makeTab("Layout", buildLayoutTab()))
        tabView.addTabViewItem(makeTab("Themes", buildThemesTab()))
        tabView.addTabViewItem(makeTab("Clock & Media", buildClockMediaTab()))
        tabView.addTabViewItem(makeTab("Weather", buildWeatherTab()))

        let saveBtn = NSButton(title: "Save & Apply", target: self, action: #selector(saveTapped))
        saveBtn.bezelStyle = .rounded
        saveBtn.frame = NSRect(x: 500, y: 14, width: 124, height: 28)
        saveBtn.keyEquivalent = "\r"
        root.addSubview(saveBtn)

        let cancelBtn = NSButton(title: "Close", target: self, action: #selector(closeTapped))
        cancelBtn.bezelStyle = .rounded
        cancelBtn.frame = NSRect(x: 408, y: 14, width: 84, height: 28)
        root.addSubview(cancelBtn)

        win.contentView = root
    }

    private func makeTab(_ title: String, _ view: NSView) -> NSTabViewItem {
        let item = NSTabViewItem(identifier: title)
        item.label = title
        item.view = view
        return item
    }

    private func buildLayoutTab() -> NSView {
        let stack = NSStackView()
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = 10
        stack.edgeInsets = NSEdgeInsets(top: 16, left: 16, bottom: 16, right: 16)

        stack.addArrangedSubview(NSTextField(labelWithString: "Preset Layout:"))
        let presetPop = NSPopUpButton()
        presetPop.addItems(withTitles: AppSettings.presetNames)
        presetPop.selectItem(withTitle: settings.activePreset)
        presetPop.target = self
        presetPop.action = #selector(presetChanged(_:))
        stack.addArrangedSubview(presetPop)

        stack.addArrangedSubview(NSTextField(labelWithString: "Press E inside Vesper to drag widgets, resize from bottom-right corner, or switch themes with T."))

        for kind in WidgetKind.allCases {
            let sw = NSSwitch()
            let existing = settings.widgets.first(where: { $0.getKind() == kind })
            sw.state = (existing?.enabled ?? false) ? .on : .off
            sw.identifier = NSUserInterfaceItemIdentifier(kind.rawValue)
            sw.target = self
            sw.action = #selector(widgetToggled(_:))
            let row = NSStackView(views: [sw, NSTextField(labelWithString: kind.rawValue)])
            row.orientation = .horizontal
            row.spacing = 10
            stack.addArrangedSubview(row)
        }
        return stack
    }

    private func buildThemesTab() -> NSView {
        let stack = NSStackView()
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = 12
        stack.edgeInsets = NSEdgeInsets(top: 16, left: 16, bottom: 16, right: 16)

        stack.addArrangedSubview(NSTextField(labelWithString: "Calm Minimal Theme:"))
        let tPop = NSPopUpButton()
        for t in ThemePalette.builtIn { tPop.addItem(withTitle: t.name) }
        tPop.selectItem(withTitle: ThemePalette.byId(settings.themeId).name)
        tPop.target = self; tPop.action = #selector(themeChanged(_:))
        stack.addArrangedSubview(tPop)

        let bgPop = NSPopUpButton()
        bgPop.addItems(withTitles: BackgroundStyle.allCases.map { $0.rawValue })
        bgPop.selectItem(withTitle: settings.backgroundStyleName)
        bgPop.target = self; bgPop.action = #selector(bgChanged(_:))
        stack.addArrangedSubview(labelRow("Background:", bgPop))

        let opSld = NSSlider(value: settings.cardOpacity, minValue: 0, maxValue: 1, target: self, action: #selector(opacityChanged(_:)))
        opSld.frame.size.width = 220
        stack.addArrangedSubview(labelRow("Card Opacity:", opSld))

        let radSld = NSSlider(value: settings.cardCornerRadius, minValue: 0, maxValue: 38, target: self, action: #selector(radiusChanged(_:)))
        stack.addArrangedSubview(labelRow("Corner Radius:", radSld))

        let dimSld = NSSlider(value: settings.dimOpacity, minValue: 0, maxValue: 0.72, target: self, action: #selector(dimChanged(_:)))
        stack.addArrangedSubview(labelRow("Screen Dimming:", dimSld))

        let nightSw = NSSwitch(); nightSw.state = settings.autoNightRed ? .on : .off
        nightSw.target = self; nightSw.action = #selector(nightToggled(_:))
        stack.addArrangedSubview(labelRow("Auto Night Red (22:00–07:00):", nightSw))

        let exitSw = NSSwitch(); exitSw.state = settings.exitOnMouseMove ? .on : .off
        exitSw.target = self; exitSw.action = #selector(exitMouseToggled(_:))
        stack.addArrangedSubview(labelRow("Exit on mouse move (off = Esc / double-click):", exitSw))

        return stack
    }

    private func buildClockMediaTab() -> NSView {
        let stack = NSStackView()
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = 10
        stack.edgeInsets = NSEdgeInsets(top: 16, left: 16, bottom: 16, right: 16)

        let cPop = NSPopUpButton()
        cPop.addItems(withTitles: ClockStyle.allCases.map { $0.rawValue })
        cPop.selectItem(withTitle: settings.clockStyleName)
        cPop.target = self; cPop.action = #selector(clockStyleChanged(_:))
        stack.addArrangedSubview(labelRow("Clock Style:", cPop))

        let h24 = NSSwitch(); h24.state = settings.use24Hour ? .on : .off
        h24.target = self; h24.action = #selector(h24Toggled(_:))
        stack.addArrangedSubview(labelRow("24-Hour Clock:", h24))

        let artDim = NSSlider(value: settings.albumArtDim, minValue: 0, maxValue: 0.8, target: self, action: #selector(artDimChanged(_:)))
        stack.addArrangedSubview(labelRow("Album Art Darkness:", artDim))

        let artMatch = NSSlider(value: settings.albumArtThemeMatch, minValue: 0, maxValue: 1.0, target: self, action: #selector(artMatchChanged(_:)))
        stack.addArrangedSubview(labelRow("Album Art Theme Match:", artMatch))

        let vPop = NSPopUpButton()
        vPop.addItems(withTitles: VisualizerStyle.allCases.map { $0.rawValue })
        vPop.selectItem(withTitle: settings.visualizerStyleName)
        vPop.target = self; vPop.action = #selector(visStyleChanged(_:))
        stack.addArrangedSubview(labelRow("Visualizer Style:", vPop))

        let vSens = NSSlider(value: settings.visualizerSensitivity, minValue: 0.5, maxValue: 6.0, target: self, action: #selector(visSensChanged(_:)))
        stack.addArrangedSubview(labelRow("Visualizer Sensitivity:", vSens))

        let lyrSw = NSSwitch(); lyrSw.state = settings.showLyrics ? .on : .off
        lyrSw.target = self; lyrSw.action = #selector(lyricsToggled(_:))
        stack.addArrangedSubview(labelRow("Synced Lyrics (LRCLIB, RAM only):", lyrSw))

        return stack
    }

    private func buildWeatherTab() -> NSView {
        let stack = NSStackView()
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = 10
        stack.edgeInsets = NSEdgeInsets(top: 16, left: 16, bottom: 16, right: 16)

        cityLabel.stringValue = settings.weatherHasCoords ? "Selected: \(settings.weatherCity)" : "Current: Auto-detect (GPS / Wi-Fi, fallback IP)"
        stack.addArrangedSubview(cityLabel)

        stack.addArrangedSubview(NSTextField(labelWithString: "Search village, town, neighborhood, postal code, or paste lat, lon:"))
        cityQuery.placeholderString = "e.g. village, postal code, or 28.6139, 77.2090"
        cityQuery.widthAnchor.constraint(equalToConstant: 420).isActive = true
        let searchBtn = NSButton(title: "Search", target: self, action: #selector(searchLocation))
        let row = NSStackView(views: [cityQuery, searchBtn])
        row.orientation = .horizontal; row.spacing = 8
        stack.addArrangedSubview(row)

        cityPopup.widthAnchor.constraint(equalToConstant: 490).isActive = true
        cityPopup.target = self; cityPopup.action = #selector(cityPicked(_:))
        stack.addArrangedSubview(cityPopup)

        cityDisplay.placeholderString = "Optional custom display name"
        cityDisplay.stringValue = settings.weatherCity
        cityDisplay.widthAnchor.constraint(equalToConstant: 260).isActive = true
        stack.addArrangedSubview(labelRow("Display Label:", cityDisplay))

        let gpsBtn = NSButton(title: "Use Device Location (CoreLocation)", target: self, action: #selector(detectGps))
        stack.addArrangedSubview(gpsBtn)

        let fSw = NSSwitch(); fSw.state = settings.weatherUseFahrenheit ? .on : .off
        fSw.target = self; fSw.action = #selector(fahrToggled(_:))
        stack.addArrangedSubview(labelRow("Use Fahrenheit (°F):", fSw))
        return stack
    }

    private func labelRow(_ title: String, _ control: NSView) -> NSStackView {
        let lbl = NSTextField(labelWithString: title)
        lbl.widthAnchor.constraint(equalToConstant: 250).isActive = true
        let r = NSStackView(views: [lbl, control])
        r.orientation = .horizontal; r.spacing = 12
        return r
    }

    @objc private func presetChanged(_ s: NSPopUpButton) {
        guard let title = s.titleOfSelectedItem else { return }
        settings.activePreset = title
        settings.widgets = AppSettings.createPreset(title)
    }
    @objc private func widgetToggled(_ s: NSSwitch) {
        guard let raw = s.identifier?.rawValue, let k = WidgetKind(rawValue: raw) else { return }
        if let ex = settings.widgets.first(where: { $0.getKind() == k }) { ex.enabled = (s.state == .on) }
        else { settings.widgets.append(WidgetLayoutItem(kind: k, enabled: s.state == .on, x: 0.25, y: 0.25, w: 0.30, h: 0.30)) }
    }
    @objc private func themeChanged(_ s: NSPopUpButton) {
        if let t = ThemePalette.builtIn.first(where: { $0.name == s.titleOfSelectedItem }) { settings.themeId = t.id }
    }
    @objc private func bgChanged(_ s: NSPopUpButton) { if let v = s.titleOfSelectedItem { settings.backgroundStyleName = v } }
    @objc private func opacityChanged(_ s: NSSlider) { settings.cardOpacity = s.doubleValue }
    @objc private func radiusChanged(_ s: NSSlider) { settings.cardCornerRadius = s.doubleValue }
    @objc private func dimChanged(_ s: NSSlider) { settings.dimOpacity = s.doubleValue }
    @objc private func nightToggled(_ s: NSSwitch) { settings.autoNightRed = (s.state == .on) }
    @objc private func exitMouseToggled(_ s: NSSwitch) { settings.exitOnMouseMove = (s.state == .on) }
    @objc private func clockStyleChanged(_ s: NSPopUpButton) { if let v = s.titleOfSelectedItem { settings.clockStyleName = v } }
    @objc private func h24Toggled(_ s: NSSwitch) { settings.use24Hour = (s.state == .on) }
    @objc private func artDimChanged(_ s: NSSlider) { settings.albumArtDim = s.doubleValue }
    @objc private func artMatchChanged(_ s: NSSlider) { settings.albumArtThemeMatch = s.doubleValue }
    @objc private func visStyleChanged(_ s: NSPopUpButton) { if let v = s.titleOfSelectedItem { settings.visualizerStyleName = v } }
    @objc private func visSensChanged(_ s: NSSlider) { settings.visualizerSensitivity = s.doubleValue }
    @objc private func lyricsToggled(_ s: NSSwitch) { settings.showLyrics = (s.state == .on) }
    @objc private func fahrToggled(_ s: NSSwitch) { settings.weatherUseFahrenheit = (s.state == .on) }

    @objc private func searchLocation() {
        cityLabel.stringValue = "Searching..."
        weather.searchLocations(cityQuery.stringValue) { [weak self] results in
            guard let self = self else { return }
            self.lastResults = results
            self.cityPopup.removeAllItems()
            for r in results { self.cityPopup.addItem(withTitle: "\(r.displayName) [\(r.source)]") }
            if let first = results.first {
                self.settings.weatherCity = first.name
                self.settings.weatherLat = first.latitude
                self.settings.weatherLon = first.longitude
                self.settings.weatherHasCoords = true
                self.cityDisplay.stringValue = first.name
                self.cityLabel.stringValue = "Found \(results.count) match(es). Selected: \(first.displayName)"
            } else {
                self.cityLabel.stringValue = "No matches found — try adding state/district or lat, lon."
            }
        }
    }

    @objc private func cityPicked(_ s: NSPopUpButton) {
        let idx = s.indexOfSelectedItem
        guard idx >= 0 && idx < lastResults.count else { return }
        let r = lastResults[idx]
        settings.weatherCity = r.name
        settings.weatherLat = r.latitude
        settings.weatherLon = r.longitude
        settings.weatherHasCoords = true
        cityDisplay.stringValue = r.name
        cityLabel.stringValue = "Selected: \(r.displayName)"
    }

    @objc private func detectGps() {
        cityLabel.stringValue = "Detecting via CoreLocation..."
        weather.detectDeviceLocation { [weak self] res in
            guard let self = self else { return }
            if let r = res {
                self.settings.weatherCity = r.name
                self.settings.weatherLat = r.latitude
                self.settings.weatherLon = r.longitude
                self.settings.weatherHasCoords = true
                self.cityDisplay.stringValue = r.name
                self.cityLabel.stringValue = "Detected: \(r.displayName)"
            } else {
                self.cityLabel.stringValue = "Location unavailable — enable Location Services or search above."
            }
        }
    }

    @objc private func saveTapped() {
        if settings.weatherHasCoords && !cityDisplay.stringValue.trimmingCharacters(in: .whitespaces).isEmpty {
            settings.weatherCity = cityDisplay.stringValue.trimmingCharacters(in: .whitespaces)
        }
        SettingsStore.save(settings)
        onApply(settings)
    }

    @objc private func closeTapped() {
        window?.close()
    }
}
