#!/usr/bin/env bash
set -euo pipefail

SRC_DIR="$(cd "$(dirname "$0")" && pwd)"
SAVER_DEST="$HOME/Library/Screen Savers/Vesper.saver"
APP_DEST="/Applications/Vesper.app"

echo ""
echo "  Installing Vesper for macOS..."
echo ""

mkdir -p "$HOME/Library/Screen Savers"
rm -rf "$SAVER_DEST"
cp -R "$SRC_DIR/Vesper.saver" "$SAVER_DEST"
xattr -dr com.apple.quarantine "$SAVER_DEST" 2>/dev/null || true
echo "  Installed Screen Saver: $SAVER_DEST"

if [ -w "/Applications" ]; then
  rm -rf "$APP_DEST"
  cp -R "$SRC_DIR/Vesper.app" "$APP_DEST"
  xattr -dr com.apple.quarantine "$APP_DEST" 2>/dev/null || true
  echo "  Installed App:          $APP_DEST"
else
  mkdir -p "$HOME/Applications"
  rm -rf "$HOME/Applications/Vesper.app"
  cp -R "$SRC_DIR/Vesper.app" "$HOME/Applications/Vesper.app"
  xattr -dr com.apple.quarantine "$HOME/Applications/Vesper.app" 2>/dev/null || true
  echo "  Installed App:          $HOME/Applications/Vesper.app"
fi

echo ""
echo "  Opening Screen Saver Settings..."
open "x-apple.systempreferences:com.apple.Screen-Saver-Settings.extension" 2>/dev/null || open -b com.apple.systempreferences /System/Library/PreferencePanes/DesktopScreenEffectsPref.prefPane 2>/dev/null || true
echo "  Done!"
