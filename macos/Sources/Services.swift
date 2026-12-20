import AppKit
import AVFoundation
import CoreLocation
import Darwin
import Foundation
import IOKit.ps

// MARK: - Audio Visualizer Service (AVAudioEngine input + Cooley-Tukey FFT + calm idle breathing)
final class AudioVisualizerService {
    private let fftSize = 512
    private var ring = [Float](repeating: 0, count: 512)
    private var ringPos = 0
    private let lock = NSLock()
    private var window: [Float] = []
    private var smoothed = [Float](repeating: 0, count: 44)
    private var peaks = [Float](repeating: 0, count: 44)
    private var runningPeak: Float = 0.04
    private var level: Float = 0
    private var sampleRate: Double = 48000
    private var engine: AVAudioEngine?
    private var idlePhase: Double = 0

    init() {
        window = (0..<fftSize).map { i in
            0.5 * (1.0 - cos(2.0 * Float.pi * Float(i) / Float(fftSize - 1)))
        }
    }

    func start() {
        guard engine == nil else { return }
        let status = AVCaptureDevice.authorizationStatus(for: .audio)
        guard status == .authorized else {
            // Do not block or crash screensaver when microphone/loopback permission is absent
            return
        }
        let eng = AVAudioEngine()
        let input = eng.inputNode
        let fmt = input.outputFormat(forBus: 0)
        guard fmt.sampleRate > 8000, fmt.channelCount > 0 else { return }
        sampleRate = fmt.sampleRate
        input.installTap(onBus: 0, bufferSize: 512, format: fmt) { [weak self] buf, _ in
            guard let self = self, let data = buf.floatChannelData else { return }
            let frames = Int(buf.frameLength)
            let ptr = data[0]
            self.lock.lock()
            for i in 0..<frames {
                self.ring[self.ringPos] = ptr[i]
                self.ringPos = (self.ringPos + 1) % self.fftSize
            }
            self.lock.unlock()
        }
        do {
            try eng.start()
            engine = eng
        } catch {
            engine = nil
        }
    }

    func stop() {
        if let eng = engine {
            eng.inputNode.removeTap(onBus: 0)
            eng.stop()
            engine = nil
        }
    }

    func sample(count: Int, sensitivity: Double, smoothing: Double, autoGain: Bool, idleBreathe: Bool) -> (bands: [Float], peaks: [Float], level: Float) {
        let n = max(8, count)
        if smoothed.count != n {
            smoothed = [Float](repeating: 0, count: n)
            peaks = [Float](repeating: 0, count: n)
        }

        var real = [Float](repeating: 0, count: fftSize)
        var imag = [Float](repeating: 0, count: fftSize)
        lock.lock()
        let rp = ringPos
        let sr = sampleRate
        for i in 0..<fftSize {
            real[i] = ring[(rp + i) % fftSize] * window[i]
        }
        lock.unlock()

        fft(&real, &imag, fftSize)

        let half = fftSize / 2
        var raw = [Float](repeating: 0, count: half)
        var frameMax: Float = 0
        var sumSq: Float = 0
        for i in 0..<half {
            let m = sqrt(real[i] * real[i] + imag[i] * imag[i]) / (Float(fftSize) * 0.14)
            raw[i] = m
            if m > frameMax { frameMax = m }
            if i >= 1 && i < 80 { sumSq += m * m }
        }

        if frameMax > runningPeak {
            runningPeak = runningPeak * 0.5 + frameMax * 0.5
        } else {
            runningPeak = max(0.014, runningPeak * 0.985)
        }

        let logMin = log(32.0)
        let logMax = log(min(16000.0, sr * 0.45))
        let sm = Float(max(0.10, min(0.95, smoothing)))
        let sens = Float(max(0.4, min(6.0, sensitivity)))
        let denom = autoGain ? max(0.045, runningPeak * 0.62) : 0.35
        idlePhase += 0.035
        let silent = frameMax < 0.0025

        var avgBand: Float = 0
        for b in 0..<n {
            var val: Float
            if silent && idleBreathe {
                val = 0.045 + 0.032 * Float(sin(idlePhase + Double(b) * 0.32) * 0.5 + 0.5)
            } else {
                let f0 = exp(logMin + (logMax - logMin) * Double(b) / Double(n))
                let f1 = exp(logMin + (logMax - logMin) * Double(b + 1) / Double(n))
                let i0 = max(1, min(half - 1, Int(f0 * Double(fftSize) / sr)))
                let i1 = max(i0 + 1, min(half, Int(ceil(f1 * Double(fftSize) / sr))))
                var pk: Float = 0
                var avg: Float = 0
                for k in i0..<i1 {
                    if raw[k] > pk { pk = raw[k] }
                    avg += raw[k]
                }
                avg /= Float(i1 - i0)
                val = pk * 0.72 + avg * 0.28
                let tilt = 1.0 + Float(b) / Float(n) * 1.65
                val = (val * tilt * sens) / denom
                val = pow(max(0, val), 0.66)
                val = min(1.0, val / (1.0 + val * 0.32))
            }
            let prev = smoothed[b]
            let next = val > prev ? prev + (val - prev) * (1.0 - sm * 0.38) : prev * sm + val * (1.0 - sm)
            smoothed[b] = next
            peaks[b] = next >= peaks[b] ? next : max(next, peaks[b] - 0.016)
            avgBand += next
        }

        let rms = min(1.0, sqrt(sumSq / 79.0) * sens * 2.2 / max(0.15, denom * 2.0))
        level = rms > level ? (level * 0.3 + rms * 0.7) : (level * 0.85 + rms * 0.15)
        return (smoothed, peaks, max(level, avgBand / Float(n) * 0.9))
    }

    private func fft(_ real: inout [Float], _ imag: inout [Float], _ n: Int) {
        var j = 0
        for i in 0..<n {
            if i < j {
                real.swapAt(i, j)
                imag.swapAt(i, j)
            }
            var m = n >> 1
            while m >= 1 && j >= m {
                j -= m
                m >>= 1
            }
            j += m
        }
        var len = 2
        while len <= n {
            let ang = -2.0 * Double.pi / Double(len)
            let wlenR = Float(cos(ang))
            let wlenI = Float(sin(ang))
            let half = len >> 1
            var i = 0
            while i < n {
                var wr: Float = 1
                var wi: Float = 0
                for k in 0..<half {
                    let u = i + k
                    let v = u + half
                    let tr = real[v] * wr - imag[v] * wi
                    let ti = real[v] * wi + imag[v] * wr
                    real[v] = real[u] - tr
                    imag[v] = imag[u] - ti
                    real[u] += tr
                    imag[u] += ti
                    let nwr = wr * wlenR - wi * wlenI
                    wi = wr * wlenI + wi * wlenR
                    wr = nwr
                }
                i += len
            }
            len <<= 1
        }
    }
}

// MARK: - Media Service (Spotify & Apple Music bridges + LRCLIB in-memory synced lyrics)
final class MediaService {
    var onUpdate: ((MediaSnapshot) -> Void)?
    var fetchLyricsEnabled = true
    private(set) var current = MediaSnapshot()

    private var timer: Timer?
    private var lastTrackKey = ""
    private var cachedArtwork: NSImage?
    private var cachedDominant: NSColor?
    private var lyricsCache: [String: [LyricLine]] = [:]
    private var lyricsOrder: [String] = []
    private var lyricsInFlight: Set<String> = []
    private let queue = DispatchQueue(label: "vesper.media", qos: .utility)

    func start() {
        guard timer == nil else { return }
        poll()
        timer = Timer.scheduledTimer(withTimeInterval: 1.2, repeats: true) { [weak self] _ in
            self?.poll()
        }
    }

    func stop() {
        timer?.invalidate()
        timer = nil
    }

    private func isRunning(bundleId: String) -> Bool {
        return NSWorkspace.shared.runningApplications.contains(where: { $0.bundleIdentifier == bundleId })
    }

    private func runScript(_ source: String) -> String? {
        var err: NSDictionary?
        guard let sc = NSAppleScript(source: source) else { return nil }
        let res = sc.executeAndReturnError(&err)
        if err != nil { return nil }
        return res.stringValue
    }

    private func poll() {
        queue.async { [weak self] in
            guard let self = self else { return }
            var snap = MediaSnapshot()
            var artURL = ""

            if self.isRunning(bundleId: "com.spotify.client") {
                let script = """
                tell application "Spotify"
                    if player state is stopped then return ""
                    set st to (player state as string)
                    set tr to name of current track
                    set ar to artist of current track
                    set al to album of current track
                    set du to (duration of current track) / 1000.0
                    set po to player position
                    set au to artwork url of current track
                    return st & "|||" & tr & "|||" & ar & "|||" & al & "|||" & (du as string) & "|||" & (po as string) & "|||" & au
                end tell
                """
                if let out = self.runScript(script), !out.isEmpty {
                    let parts = out.components(separatedBy: "|||")
                    if parts.count >= 6 {
                        snap.hasSession = true
                        snap.sourceApp = "Spotify"
                        snap.isPlaying = parts[0].lowercased() == "playing"
                        snap.title = parts[1]
                        snap.artist = parts[2]
                        snap.album = parts[3]
                        snap.duration = Double(parts[4]) ?? 0
                        snap.position = Double(parts[5]) ?? 0
                        if parts.count >= 7 { artURL = parts[6] }
                    }
                }
            }

            if !snap.hasSession && self.isRunning(bundleId: "com.apple.Music") {
                let script = """
                tell application "Music"
                    if player state is stopped then return ""
                    set st to (player state as string)
                    set tr to name of current track
                    set ar to artist of current track
                    set al to album of current track
                    set du to duration of current track
                    set po to player position
                    return st & "|||" & tr & "|||" & ar & "|||" & al & "|||" & (du as string) & "|||" & (po as string)
                end tell
                """
                if let out = self.runScript(script), !out.isEmpty {
                    let parts = out.components(separatedBy: "|||")
                    if parts.count >= 6 {
                        snap.hasSession = true
                        snap.sourceApp = "Apple Music"
                        snap.isPlaying = parts[0].lowercased() == "playing"
                        snap.title = parts[1]
                        snap.artist = parts[2]
                        snap.album = parts[3]
                        snap.duration = Double(parts[4]) ?? 0
                        snap.position = Double(parts[5]) ?? 0
                    }
                }
            }

            if snap.hasSession {
                snap.positionUpdated = Date()
                snap.trackKey = (snap.title + "|" + snap.artist).lowercased()

                if snap.trackKey != self.lastTrackKey {
                    self.lastTrackKey = snap.trackKey
                    self.cachedArtwork = nil
                    self.cachedDominant = nil
                    if let u = URL(string: artURL), !artURL.isEmpty, let data = try? Data(contentsOf: u), let img = NSImage(data: data) {
                        self.cachedArtwork = img
                        self.cachedDominant = MediaService.extractDominantColor(img)
                    }
                }
                snap.artwork = self.cachedArtwork
                snap.dominantColor = self.cachedDominant

                if self.fetchLyricsEnabled && !snap.title.isEmpty {
                    if let cached = self.lyricsCache[snap.trackKey] {
                        snap.syncedLyrics = cached
                        snap.lyricsStatus = cached.isEmpty ? "No synced lyrics found" : ""
                    } else if self.lyricsInFlight.contains(snap.trackKey) {
                        snap.lyricsStatus = "Fetching synced lyrics..."
                    } else {
                        self.lyricsInFlight.insert(snap.trackKey)
                        snap.lyricsStatus = "Fetching synced lyrics..."
                        self.fetchLyrics(trackKey: snap.trackKey, title: snap.title, artist: snap.artist, duration: snap.duration)
                    }
                }
            }

            DispatchQueue.main.async {
                self.current = snap
                self.onUpdate?(snap)
            }
        }
    }

    func togglePlayPause() {
        let app = current.sourceApp
        queue.async { [weak self] in
            if app == "Spotify" { _ = self?.runScript("tell application \"Spotify\" to playpause") }
            else if app == "Apple Music" { _ = self?.runScript("tell application \"Music\" to playpause") }
        }
    }

    func skipNext() {
        let app = current.sourceApp
        queue.async { [weak self] in
            if app == "Spotify" { _ = self?.runScript("tell application \"Spotify\" to next track") }
            else if app == "Apple Music" { _ = self?.runScript("tell application \"Music\" to next track") }
        }
    }

    func skipPrevious() {
        let app = current.sourceApp
        queue.async { [weak self] in
            if app == "Spotify" { _ = self?.runScript("tell application \"Spotify\" to previous track") }
            else if app == "Apple Music" { _ = self?.runScript("tell application \"Music\" to previous track") }
        }
    }

    private func fetchLyrics(trackKey: String, title: String, artist: String, duration: TimeInterval) {
        let cleanTitle = title.replacingOccurrences(
            of: "\\s*[\\(\\[]\\s*(official|lyric|audio|video|hd|4k|mv|remaster(ed)?|visualizer)[^\\)\\]]*[\\)\\]]",
            with: "", options: [.regularExpression, .caseInsensitive]
        ).trimmingCharacters(in: .whitespacesAndNewlines)

        var comps = URLComponents(string: "https://lrclib.net/api/get")!
        var items = [
            URLQueryItem(name: "track_name", value: cleanTitle),
            URLQueryItem(name: "artist_name", value: artist)
        ]
        if duration > 10 && duration < 1800 {
            items.append(URLQueryItem(name: "duration", value: String(Int(round(duration)))))
        }
        comps.queryItems = items

        var req = URLRequest(url: comps.url!, timeoutInterval: 8)
        req.setValue("Vesper-macOS/1.0", forHTTPHeaderField: "User-Agent")

        URLSession.shared.dataTask(with: req) { [weak self] data, _, _ in
            var parsed: [LyricLine] = []
            if let data = data,
               let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
               let lrc = obj["syncedLyrics"] as? String {
                parsed = MediaService.parseLrc(lrc)
            }
            self?.queue.async {
                guard let self = self else { return }
                self.lyricsInFlight.remove(trackKey)
                if self.lyricsOrder.count >= 30 {
                    let old = self.lyricsOrder.removeFirst()
                    self.lyricsCache.removeValue(forKey: old)
                }
                self.lyricsCache[trackKey] = parsed
                self.lyricsOrder.removeAll(where: { $0 == trackKey })
                self.lyricsOrder.append(trackKey)
            }
        }.resume()
    }

    private static func parseLrc(_ lrc: String) -> [LyricLine] {
        var out: [LyricLine] = []
        guard let rx = try? NSRegularExpression(pattern: "^\\[(\\d{1,2}):(\\d{2})(?:[\\.:](\\d{1,3}))?\\]\\s*(.*)$") else { return out }
        for rawLine in lrc.components(separatedBy: .newlines) {
            let line = rawLine.trimmingCharacters(in: .whitespaces)
            let ns = line as NSString
            guard let m = rx.firstMatch(in: line, range: NSRange(location: 0, length: ns.length)) else { continue }
            let minVal = Double(ns.substring(with: m.range(at: 1))) ?? 0
            let secVal = Double(ns.substring(with: m.range(at: 2))) ?? 0
            var frac: Double = 0
            if m.range(at: 3).location != NSNotFound {
                let fs = ns.substring(with: m.range(at: 3))
                if fs.count == 1 { frac = (Double(fs) ?? 0) / 10.0 }
                else if fs.count == 2 { frac = (Double(fs) ?? 0) / 100.0 }
                else { frac = (Double(String(fs.prefix(3))) ?? 0) / 1000.0 }
            }
            let text = ns.substring(with: m.range(at: 4)).trimmingCharacters(in: .whitespaces)
            out.append(LyricLine(time: minVal * 60 + secVal + frac, text: text.isEmpty ? "· · ·" : text))
        }
        return out.sorted(by: { $0.time < $1.time })
    }

    private static func extractDominantColor(_ image: NSImage) -> NSColor? {
        guard let cg = image.cgImage(forProposedRect: nil, context: nil, hints: nil) else { return nil }
        let w = 16, h = 16
        var buf = [UInt8](repeating: 0, count: w * h * 4)
        guard let ctx = CGContext(data: &buf, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w * 4,
                                  space: CGColorSpaceCreateDeviceRGB(),
                                  bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        ctx.draw(cg, in: CGRect(x: 0, y: 0, width: w, height: h))
        var sr: Double = 0, sg: Double = 0, sb: Double = 0, ws: Double = 0
        for i in stride(from: 0, to: buf.count, by: 4) {
            let r = Double(buf[i]), g = Double(buf[i + 1]), b = Double(buf[i + 2])
            let mx = max(r, max(g, b)), mn = min(r, min(g, b))
            let sat = mx > 0 ? (mx - mn) / mx : 0
            let wt = sat + 0.15
            sr += r * wt; sg += g * wt; sb += b * wt; ws += wt
        }
        guard ws > 0 else { return nil }
        return NSColor(srgbRed: CGFloat(sr / ws / 255.0), green: CGFloat(sg / ws / 255.0), blue: CGFloat(sb / ws / 255.0), alpha: 1.0)
    }
}

// MARK: - Weather Service (Open-Meteo + OSM Nominatim + Photon + CoreLocation)
final class WeatherService: NSObject, CLLocationManagerDelegate {
    var onUpdate: ((WeatherData) -> Void)?
    private(set) var current = WeatherData()
    private var settings: AppSettings
    private var timer: Timer?
    private var locManager: CLLocationManager?
    private var locCompletion: ((CitySearchResult?) -> Void)?

    init(settings: AppSettings) {
        self.settings = settings
    }

    func updateSettings(_ settings: AppSettings) {
        self.settings = settings
        refreshNow()
    }

    func start() {
        refreshNow()
        timer = Timer.scheduledTimer(withTimeInterval: 20 * 60, repeats: true) { [weak self] _ in
            self?.refreshNow()
        }
    }

    func stop() {
        timer?.invalidate()
        timer = nil
    }

    func refreshNow() {
        if settings.weatherHasCoords {
            fetchForecast(lat: settings.weatherLat, lon: settings.weatherLon, city: settings.weatherCity)
            return
        }
        detectDeviceLocation { [weak self] res in
            guard let self = self else { return }
            if let r = res {
                self.fetchForecast(lat: r.latitude, lon: r.longitude, city: r.name)
            } else {
                self.fallbackIpWeather()
            }
        }
    }

    private func fallbackIpWeather() {
        guard let url = URL(string: "https://ipwho.is/") else { return }
        URLSession.shared.dataTask(with: url) { [weak self] data, _, _ in
            guard let self = self, let data = data,
                  let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
                  let lat = obj["latitude"] as? Double,
                  let lon = obj["longitude"] as? Double else {
                DispatchQueue.main.async {
                    var w = WeatherData()
                    w.statusMessage = "Set location in Settings"
                    self?.current = w
                    self?.onUpdate?(w)
                }
                return
            }
            let city = (obj["city"] as? String) ?? "Local"
            self.fetchForecast(lat: lat, lon: lon, city: city)
        }.resume()
    }

    func detectDeviceLocation(completion: @escaping (CitySearchResult?) -> Void) {
        DispatchQueue.main.async {
            let mgr = CLLocationManager()
            let st = mgr.authorizationStatus
            if st == .denied || st == .restricted {
                completion(nil)
                return
            }
            self.locManager = mgr
            self.locCompletion = completion
            mgr.delegate = self
            mgr.desiredAccuracy = kCLLocationAccuracyHundredMeters
            mgr.requestLocation()
            DispatchQueue.main.asyncAfter(deadline: .now() + 4.5) { [weak self] in
                if let cb = self?.locCompletion {
                    self?.locCompletion = nil
                    cb(nil)
                }
            }
        }
    }

    func locationManager(_ manager: CLLocationManager, didUpdateLocations locations: [CLLocation]) {
        guard let cb = locCompletion else { return }
        locCompletion = nil
        guard let loc = locations.first else { cb(nil); return }
        reverseGeocode(lat: loc.coordinate.latitude, lon: loc.coordinate.longitude) { res in
            cb(res ?? CitySearchResult(name: String(format: "%.3f, %.3f", loc.coordinate.latitude, loc.coordinate.longitude),
                                       region: "Device Location", country: "", postcode: "", source: "GPS",
                                       latitude: loc.coordinate.latitude, longitude: loc.coordinate.longitude))
        }
    }

    func locationManager(_ manager: CLLocationManager, didFailWithError error: Error) {
        guard let cb = locCompletion else { return }
        locCompletion = nil
        cb(nil)
    }

    private func fetchForecast(lat: Double, lon: Double, city: String) {
        let str = String(format: "https://api.open-meteo.com/v1/forecast?latitude=%.4f&longitude=%.4f&current=temperature_2m,relative_humidity_2m,apparent_temperature,weather_code,wind_speed_10m,is_day&hourly=temperature_2m,weather_code&daily=temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=2", lat, lon)
        guard let url = URL(string: str) else { return }
        URLSession.shared.dataTask(with: url) { [weak self] data, _, _ in
            guard let self = self, let data = data,
                  let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
                  let cur = root["current"] as? [String: Any] else { return }

            var wd = WeatherData()
            wd.hasData = true
            wd.cityName = city.isEmpty ? "Local" : city
            wd.tempC = (cur["temperature_2m"] as? Double) ?? 0
            wd.humidity = Int(round((cur["relative_humidity_2m"] as? Double) ?? 0))
            wd.windKmh = (cur["wind_speed_10m"] as? Double) ?? 0
            wd.weatherCode = Int(round((cur["weather_code"] as? Double) ?? 3))
            wd.isDay = ((cur["is_day"] as? Double) ?? 1) >= 0.5
            wd.condition = WeatherService.describe(code: wd.weatherCode, isDay: wd.isDay)

            if let daily = root["daily"] as? [String: Any] {
                if let mx = daily["temperature_2m_max"] as? [Double], let f = mx.first { wd.highC = f }
                if let mn = daily["temperature_2m_min"] as? [Double], let f = mn.first { wd.lowC = f }
            }
            if let hourly = root["hourly"] as? [String: Any],
               let times = hourly["time"] as? [String],
               let temps = hourly["temperature_2m"] as? [Double],
               let codes = hourly["weather_code"] as? [Double] {
                let df = DateFormatter()
                df.dateFormat = "yyyy-MM-dd'T'HH:mm"
                let outFmt = DateFormatter()
                outFmt.dateFormat = "HH:00"
                let cutoff = Date().addingTimeInterval(-900)
                var added = 0
                for i in 0..<min(times.count, min(temps.count, codes.count)) where added < 5 {
                    guard let dt = df.date(from: times[i]), dt >= cutoff else { continue }
                    wd.hourly.append(HourlyForecastItem(hourLabel: added == 0 ? "Now" : outFmt.string(from: dt),
                                                        tempC: temps[i], weatherCode: Int(round(codes[i]))))
                    added += 1
                }
            }

            DispatchQueue.main.async {
                self.current = wd
                self.onUpdate?(wd)
            }
        }.resume()
    }

    func reverseGeocode(lat: Double, lon: Double, completion: @escaping (CitySearchResult?) -> Void) {
        let s = String(format: "https://nominatim.openstreetmap.org/reverse?lat=%.5f&lon=%.5f&format=jsonv2&addressdetails=1&zoom=16", lat, lon)
        guard let url = URL(string: s) else { completion(nil); return }
        var req = URLRequest(url: url, timeoutInterval: 8)
        req.setValue("Vesper-macOS/1.0 (personal-weather-widget)", forHTTPHeaderField: "User-Agent")
        URLSession.shared.dataTask(with: req) { data, _, _ in
            guard let data = data, let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else {
                completion(nil); return
            }
            let addr = obj["address"] as? [String: Any]
            let name = WeatherService.localName(addr, fallback: (obj["name"] as? String) ?? "Local Area")
            let region = WeatherService.regionString(addr, exclude: name)
            let country = (addr?["country"] as? String) ?? ""
            let pin = (addr?["postcode"] as? String) ?? ""
            completion(CitySearchResult(name: name, region: region, country: country, postcode: pin, source: "GPS", latitude: lat, longitude: lon))
        }.resume()
    }

    func searchLocations(_ query: String, completion: @escaping ([CitySearchResult]) -> Void) {
        let q = query.trimmingCharacters(in: .whitespacesAndNewlines)
        guard q.count >= 2 else { completion([]); return }

        if let (lat, lon) = parseCoords(q) {
            reverseGeocode(lat: lat, lon: lon) { res in
                if var r = res { r.source = "Coords"; completion([r]) }
                else {
                    completion([CitySearchResult(name: String(format: "%.4f, %.4f", lat, lon),
                                                 region: "Custom Coordinates", country: "", postcode: "", source: "Coords",
                                                 latitude: lat, longitude: lon)])
                }
            }
            return
        }

        let group = DispatchGroup()
        let lock = NSLock()
        var nom: [CitySearchResult] = []
        var pho: [CitySearchResult] = []
        var om: [CitySearchResult] = []

        if let enc = q.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed),
           let u = URL(string: "https://nominatim.openstreetmap.org/search?q=\(enc)&format=jsonv2&addressdetails=1&limit=10") {
            group.enter()
            var req = URLRequest(url: u, timeoutInterval: 8)
            req.setValue("Vesper-macOS/1.0 (personal-weather-widget)", forHTTPHeaderField: "User-Agent")
            URLSession.shared.dataTask(with: req) { data, _, _ in
                defer { group.leave() }
                guard let data = data, let arr = try? JSONSerialization.jsonObject(with: data) as? [[String: Any]] else { return }
                var out: [CitySearchResult] = []
                for o in arr {
                    let addr = o["address"] as? [String: Any]
                    let raw = (o["name"] as? String) ?? ""
                    let pin = (addr?["postcode"] as? String) ?? ""
                    let name = (!raw.isEmpty && raw.lowercased() != pin.lowercased()) ? raw : WeatherService.localName(addr, fallback: raw)
                    guard !name.isEmpty,
                          let lat = Double((o["lat"] as? String) ?? ""),
                          let lon = Double((o["lon"] as? String) ?? "") else { continue }
                    out.append(CitySearchResult(name: name, region: WeatherService.regionString(addr, exclude: name),
                                                country: (addr?["country"] as? String) ?? "", postcode: pin,
                                                source: "OSM", latitude: lat, longitude: lon))
                }
                lock.lock(); nom = out; lock.unlock()
            }.resume()
        }

        if let enc = q.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed),
           let u = URL(string: "https://photon.komoot.io/api/?q=\(enc)&limit=10") {
            group.enter()
            URLSession.shared.dataTask(with: u) { data, _, _ in
                defer { group.leave() }
                guard let data = data,
                      let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
                      let feats = root["features"] as? [[String: Any]] else { return }
                var out: [CitySearchResult] = []
                for f in feats {
                    guard let p = f["properties"] as? [String: Any],
                          let g = f["geometry"] as? [String: Any],
                          let c = g["coordinates"] as? [Double], c.count >= 2 else { continue }
                    let name = (p["name"] as? String) ?? (p["city"] as? String) ?? ""
                    guard !name.isEmpty else { continue }
                    let city = (p["city"] as? String) ?? ""
                    let county = (p["county"] as? String) ?? ""
                    let state = (p["state"] as? String) ?? ""
                    var rp: [String] = []
                    if !city.isEmpty && city.lowercased() != name.lowercased() { rp.append(city) }
                    if !county.isEmpty && county.lowercased() != name.lowercased() && county.lowercased() != city.lowercased() { rp.append(county) }
                    if !state.isEmpty && state.lowercased() != name.lowercased() { rp.append(state) }
                    out.append(CitySearchResult(name: name, region: rp.joined(separator: ", "),
                                                country: (p["country"] as? String) ?? "", postcode: (p["postcode"] as? String) ?? "",
                                                source: "Photon", latitude: c[1], longitude: c[0]))
                }
                lock.lock(); pho = out; lock.unlock()
            }.resume()
        }

        if let enc = q.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed),
           let u = URL(string: "https://geocoding-api.open-meteo.com/v1/search?name=\(enc)&count=8&language=en&format=json") {
            group.enter()
            URLSession.shared.dataTask(with: u) { data, _, _ in
                defer { group.leave() }
                guard let data = data,
                      let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
                      let arr = root["results"] as? [[String: Any]] else { return }
                var out: [CitySearchResult] = []
                for o in arr {
                    guard let name = o["name"] as? String,
                          let lat = o["latitude"] as? Double,
                          let lon = o["longitude"] as? Double else { continue }
                    var rp: [String] = []
                    if let a2 = o["admin2"] as? String, !a2.isEmpty, a2.lowercased() != name.lowercased() { rp.append(a2) }
                    if let a1 = o["admin1"] as? String, !a1.isEmpty, a1.lowercased() != name.lowercased() { rp.append(a1) }
                    out.append(CitySearchResult(name: name, region: rp.joined(separator: ", "),
                                                country: (o["country"] as? String) ?? "", postcode: "",
                                                source: "Open-Meteo", latitude: lat, longitude: lon))
                }
                lock.lock(); om = out; lock.unlock()
            }.resume()
        }

        group.notify(queue: .main) {
            var merged: [CitySearchResult] = []
            for item in nom + pho + om {
                let norm = WeatherService.normName(item.name)
                if let idx = merged.firstIndex(where: {
                    abs($0.latitude - item.latitude) < 0.045 &&
                    abs($0.longitude - item.longitude) < 0.045 &&
                    WeatherService.normName($0.name) == norm
                }) {
                    if merged[idx].postcode.isEmpty && !item.postcode.isEmpty { merged[idx].postcode = item.postcode }
                } else {
                    merged.append(item)
                }
            }
            completion(Array(merged.prefix(14)))
        }
    }

    private func parseCoords(_ q: String) -> (Double, Double)? {
        guard let rx = try? NSRegularExpression(pattern: "^\\s*(-?\\d+(?:\\.\\d+)?)\\s*[,;\\s]\\s*(-?\\d+(?:\\.\\d+)?)\\s*$") else { return nil }
        let ns = q as NSString
        guard let m = rx.firstMatch(in: q, range: NSRange(location: 0, length: ns.length)),
              let lat = Double(ns.substring(with: m.range(at: 1))),
              let lon = Double(ns.substring(with: m.range(at: 2))),
              lat >= -90 && lat <= 90 && lon >= -180 && lon <= 180 else { return nil }
        return (lat, lon)
    }

    private static func normName(_ s: String) -> String {
        return s.folding(options: .diacriticInsensitive, locale: .current).lowercased().filter { $0.isLetter || $0.isNumber }
    }

    private static func localName(_ addr: [String: Any]?, fallback: String) -> String {
        let keys = ["village", "hamlet", "neighbourhood", "suburb", "quarter", "city_district", "town", "municipality", "city", "county", "state_district"]
        if let a = addr {
            for k in keys {
                if let v = a[k] as? String, !v.isEmpty { return v }
            }
        }
        return fallback
    }

    private static func regionString(_ addr: [String: Any]?, exclude: String) -> String {
        guard let a = addr else { return "" }
        var parts: [String] = []
        for k in ["county", "state_district", "city", "state"] {
            guard let v = a[k] as? String, !v.isEmpty, v.lowercased() != exclude.lowercased() else { continue }
            if !parts.contains(where: { $0.lowercased() == v.lowercased() }) { parts.append(v) }
        }
        return parts.joined(separator: ", ")
    }

    static func describe(code: Int, isDay: Bool) -> String {
        switch code {
        case 0: return isDay ? "Clear" : "Clear Night"
        case 1: return "Mainly Clear"
        case 2: return "Partly Cloudy"
        case 3: return "Overcast"
        case 45, 48: return "Fog"
        case 51...57: return "Drizzle"
        case 61...65: return "Rain"
        case 66, 67: return "Freezing Rain"
        case 71...77: return "Snow"
        case 80...82: return "Showers"
        case 85, 86: return "Snow Showers"
        case 95...: return "Thunderstorm"
        default: return "Cloudy"
        }
    }

    static func formatTemp(_ c: Double, fahrenheit: Bool) -> String {
        return String(format: "%.0f°", fahrenheit ? (c * 9.0 / 5.0 + 32.0) : c)
    }
}

// MARK: - System Stats Service (Darwin host_statistics64 + IOKit battery)
final class SystemStatsService {
    var onUpdate: ((SystemStatsSnapshot) -> Void)?
    private(set) var current = SystemStatsSnapshot()
    private var timer: Timer?
    private var prevTicks: (UInt64, UInt64, UInt64, UInt64)?
    private var history: [Double] = Array(repeating: 0, count: 40)

    func start() {
        sample()
        timer = Timer.scheduledTimer(withTimeInterval: 1.5, repeats: true) { [weak self] _ in
            self?.sample()
        }
    }

    func stop() {
        timer?.invalidate()
        timer = nil
    }

    private func sample() {
        var snap = SystemStatsSnapshot()
        snap.uptime = ProcessInfo.processInfo.systemUptime

        // CPU via host_statistics
        var cpuInfo = host_cpu_load_info_data_t()
        var cpuCount = mach_msg_type_number_t(MemoryLayout<host_cpu_load_info_data_t>.stride / MemoryLayout<integer_t>.stride)
        let cpuRes = withUnsafeMutablePointer(to: &cpuInfo) {
            $0.withMemoryRebound(to: integer_t.self, capacity: Int(cpuCount)) {
                host_statistics(mach_host_self(), HOST_CPU_LOAD_INFO, $0, &cpuCount)
            }
        }
        if cpuRes == KERN_SUCCESS {
            let u = UInt64(cpuInfo.cpu_ticks.0), s = UInt64(cpuInfo.cpu_ticks.1)
            let idle = UInt64(cpuInfo.cpu_ticks.2), nice = UInt64(cpuInfo.cpu_ticks.3)
            if let p = prevTicks {
                let du = u &- p.0, ds = s &- p.1, di = idle &- p.2, dn = nice &- p.3
                let tot = du + ds + di + dn
                if tot > 0 { snap.cpuPercent = Double(tot - di) / Double(tot) * 100.0 }
            }
            prevTicks = (u, s, idle, nice)
        }

        // RAM via host_statistics64
        let totalBytes = Double(ProcessInfo.processInfo.physicalMemory)
        snap.ramTotalGb = totalBytes / (1024 * 1024 * 1024)
        var vm = vm_statistics64_data_t()
        var vmCount = mach_msg_type_number_t(MemoryLayout<vm_statistics64_data_t>.stride / MemoryLayout<integer_t>.stride)
        let vmRes = withUnsafeMutablePointer(to: &vm) {
            $0.withMemoryRebound(to: integer_t.self, capacity: Int(vmCount)) {
                host_statistics64(mach_host_self(), HOST_VM_INFO64, $0, &vmCount)
            }
        }
        if vmRes == KERN_SUCCESS && snap.ramTotalGb > 0 {
            let pageSize = Double(vm_kernel_page_size)
            let used = Double(vm.active_count + vm.wire_count + vm.compressor_page_count) * pageSize
            snap.ramUsedGb = min(snap.ramTotalGb, used / (1024 * 1024 * 1024))
            snap.ramPercent = snap.ramUsedGb / snap.ramTotalGb * 100.0
        }

        // Disk free space
        if let attrs = try? FileManager.default.attributesOfFileSystem(forPath: "/"),
           let total = (attrs[.systemSize] as? NSNumber)?.doubleValue,
           let free = (attrs[.systemFreeSize] as? NSNumber)?.doubleValue, total > 0 {
            snap.diskFreeGb = free / (1024 * 1024 * 1024)
            snap.diskPercent = (total - free) / total * 100.0
        }

        // Battery via IOKit
        if let blob = IOPSCopyPowerSourcesInfo()?.takeRetainedValue(),
           let list = IOPSCopyPowerSourcesList(blob)?.takeRetainedValue() as? [CFTypeRef],
           let first = list.first,
           let desc = IOPSGetPowerSourceDescription(blob, first)?.takeUnretainedValue() as? [String: Any],
           let curCap = desc[kIOPSCurrentCapacityKey] as? Int,
           let maxCap = desc[kIOPSMaxCapacityKey] as? Int, maxCap > 0 {
            snap.hasBattery = true
            snap.batteryPercent = Int(round(Double(curCap) / Double(maxCap) * 100.0))
            snap.isCharging = ((desc[kIOPSPowerSourceStateKey] as? String) == kIOPSACPowerValue)
        }

        history.removeFirst()
        history.append(snap.cpuPercent)
        snap.cpuHistory = history

        current = snap
        onUpdate?(snap)
    }
}
