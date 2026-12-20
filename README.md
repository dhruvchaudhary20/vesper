# Vesper for Windows & macOS

A minimal, low-glare **StandBy Mode** desk display and native **screensaver** inspired by iPhone StandBy and Fliqlo — native **`.scr`** on Windows (~240 KB) and native universal **`.saver` + `.app`** on macOS.

## Features

- **Screensaver + Manual Mode on both OSes:**
  - **Windows:** `Vesper.scr` (replaces Fliqlo; `/s` fullscreen, `/c` settings, `/p` live preview) + `Vesper.exe`
  - **macOS:** `Vesper.saver` (System Settings → Screen Saver) + `Vesper.app` (universal `arm64` + `x86_64`)
  - Exits with **`Esc` or double-click** (optional toggle for exit-on-mouse-move)
- **Fully Customizable Layout:**
  - Press **`E`** (or hover → **Customize**) to toggle widgets, drag to move with snap grid, resize from the corner, and scale text (Windows scroll wheel)
  - 6 presets: *Vesper Dual*, *Fliqlo Solo*, *Clock & Music*, *Focus Desk*, *Audio Studio*, *Full Dashboard*
- **8 Widgets:**
  - **Clock** — *Flip*, *Stacked*, *Analog*, *Minimal*, *World* (dual custom timezones)
  - **Music** — Windows SMTC (Spotify, YouTube/browser, VLC) / macOS Spotify & Apple Music, **theme-matched & luminance-capped album art** (never blasts white light), plus optional **online synced lyrics** from LRCLIB (RAM only, zero disk bloat)
  - **Audio Visualizer** — 12 minimal styles (*Bars*, *MirroredWave*, *RadialRing*, *HorizonLine*, *SoftDots*, *Ribbon*, *DoubleHalo*, *TwinScope*, *LedSegments*, *Constellation*, *CircularWave*, *MinimalLine*) with auto-gain and idle breathing
  - **Weather** — Open-Meteo forecasts with hyper-local search (OpenStreetMap Nominatim + Photon + Open-Meteo) covering villages, towns, neighborhoods, campuses, postal/PIN codes, raw `lat, lon`, and device GPS/Wi-Fi location
  - **Calendar**, **Pomodoro** (with soft chime), **Stopwatch** (with laps), **System Stats** (CPU + sparkline, RAM, disk, battery)
- **Calm, Eye-Friendly Themes:**
  - 6 low-glare palettes (*Obsidian Warm*, *Night Red*, *Charcoal Slate*, *Deep Sage*, *Mono Ink*, *Warm Espresso*) + custom accent color
  - Auto Night Red schedule, dimming scrim, card opacity/radius/spacing sliders, background styles, subtle OLED pixel shift

## Download & Install

### Windows 10 / 11 (x64)
1. Download and extract **`Vesper-v1.0.0-win-x64.zip`**.
2. **Manual mode:** double-click `Vesper.exe`.
3. **Screensaver (replaces Fliqlo):** run **`Install-Screensaver.bat`** (no admin required) or use `Vesper.exe --settings` → **Screensaver**.
4. To uninstall the screensaver, run **`Uninstall-Screensaver.bat`**.

> **Windows SmartScreen:** Unsigned builds may show *"Windows protected your PC"* — click **More info → Run anyway** (or check `SHA256SUMS.txt` / build from source).

### macOS 12+ (Apple Silicon & Intel Universal)
1. Download and extract **`Vesper-v1.0.0-macOS-universal.zip`**.
2. Right-click **`Install-macOS.command`** → **Open** (copies `Vesper.saver` to `~/Library/Screen Savers/` and `Vesper.app` to `/Applications/` and strips quarantine).
3. Select **Vesper** in **System Settings → Screen Saver** (click **Options…** to customize).
4. To uninstall, run **`Uninstall-macOS.command`**.

> **macOS note:** The visualizer uses `AVAudioEngine` audio input (loopback drivers like BlackHole or microphone when permitted; gently breathes when silent/unpermitted). Music controls interact with Spotify and Apple Music only when already running.

## Keyboard Shortcuts (inside Vesper)

| Key | Action |
|---|---|
| `Esc` or Double-Click | Exit Vesper |
| `E` | Toggle Customize mode (drag & resize widgets) |
| `T` | Cycle color themes |
| `S` | Open Settings |
| `Space` | Play / Pause media |

## Privacy

No accounts, no telemetry, no ads. Settings stay local:
- **Windows:** `%APPDATA%\Vesper\settings.json`
- **macOS:** `~/Library/Application Support/Vesper/settings.json`

Optional outbound requests are only for weather/location (`open-meteo.com`, `nominatim.openstreetmap.org`, `photon.komoot.io`, `ipwho.is` fallback) and optional synced lyrics (`lrclib.net`, kept in RAM only).

## Build from Source

- **Windows:**
  ```powershell
  & 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe' Vesper.csproj /p:Configuration=Release /p:Platform=x64
  ```
- **macOS:**
  ```bash
  chmod +x macos/build-macos.sh
  ./macos/build-macos.sh 1.0.0
  ```
- **Both automatically:** Push a version tag (`git tag v1.0.0 && git push origin v1.0.0`) to trigger [`.github/workflows/release.yml`](.github/workflows/release.yml), which builds and publishes both zips + `SHA256SUMS.txt` as a GitHub Release.

## License

MIT — see [LICENSE](LICENSE).
