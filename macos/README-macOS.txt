Vesper for macOS - v1.1.5 (Universal: Apple Silicon & Intel)
===============================================================

Requires macOS 12.0 or later.

QUICK START
-----------
1. Right-click Install-macOS.command -> Open (or run it in Terminal).
   It installs:
     - ~/Library/Screen Savers/Vesper.saver   (Screen Saver)
     - /Applications/Vesper.app               (Manual fullscreen mode)
2. Pick "Vesper" inside System Settings -> Screen Saver.
3. Click "Options..." to configure widgets, themes, music, visualizer, and weather.

SHORTCUTS INSIDE VESPER
------------------------
  Esc or Double-Click   Exit Vesper
  E                     Customize mode (drag & resize widgets)
  T                     Cycle color themes
  S                     Open Settings
  Space                 Play / Pause music

NOTES
-----
- This build is ad-hoc signed (not notarized with a paid Apple Developer ID),
  so macOS Gatekeeper may warn on first open. Install-macOS.command removes
  the quarantine flag automatically, or run:
    xattr -dr com.apple.quarantine Vesper.saver Vesper.app
- Music controls support Spotify and Apple Music (only when already running).
- Audio visualizer uses CoreAudio/AVAudioEngine input (works with loopback
  drivers like BlackHole or microphone if permission is granted; gently
  breathes when idle/ungranted).
- Settings are stored in ~/Library/Application Support/Vesper/settings.json.
