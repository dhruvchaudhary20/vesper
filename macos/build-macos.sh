#!/usr/bin/env bash
set -euo pipefail

VERSION="${1:-1.0.0}"
ROOT_DIR="$(cd "$(dirname "$0")" && pwd)"
REPO_DIR="$(cd "$ROOT_DIR/.." && pwd)"
BUILD_DIR="$ROOT_DIR/build"
PKG_NAME="Vesper-v${VERSION}-macOS-universal"
PKG_DIR="$BUILD_DIR/$PKG_NAME"
ZIP_PATH="$BUILD_DIR/${PKG_NAME}.zip"

rm -rf "$BUILD_DIR"
mkdir -p "$BUILD_DIR" "$PKG_DIR"

COMMON_SOURCES=(
  "$ROOT_DIR/Sources/Models.swift"
  "$ROOT_DIR/Sources/Services.swift"
  "$ROOT_DIR/Sources/Widgets.swift"
  "$ROOT_DIR/Sources/VesperCanvasView.swift"
  "$ROOT_DIR/Sources/SettingsWindow.swift"
)

FRAMEWORKS=(
  -framework AppKit
  -framework Foundation
  -framework CoreLocation
  -framework AVFoundation
  -framework IOKit
)

echo "Building Vesper.saver (universal arm64 + x86_64)..."
swiftc -O -target arm64-apple-macos12.0 -emit-library -Xlinker -bundle \
  "${FRAMEWORKS[@]}" -framework ScreenSaver \
  "${COMMON_SOURCES[@]}" "$ROOT_DIR/Sources/SaverEntry.swift" \
  -o "$BUILD_DIR/Vesper-saver-arm64"

swiftc -O -target x86_64-apple-macos12.0 -emit-library -Xlinker -bundle \
  "${FRAMEWORKS[@]}" -framework ScreenSaver \
  "${COMMON_SOURCES[@]}" "$ROOT_DIR/Sources/SaverEntry.swift" \
  -o "$BUILD_DIR/Vesper-saver-x86_64"

SAVER_BUNDLE="$PKG_DIR/Vesper.saver"
mkdir -p "$SAVER_BUNDLE/Contents/MacOS" "$SAVER_BUNDLE/Contents/Resources"
lipo -create "$BUILD_DIR/Vesper-saver-arm64" "$BUILD_DIR/Vesper-saver-x86_64" \
  -output "$SAVER_BUNDLE/Contents/MacOS/Vesper"
cp "$ROOT_DIR/Info-Saver.plist" "$SAVER_BUNDLE/Contents/Info.plist"
codesign --force --deep --sign - "$SAVER_BUNDLE"

echo "Building Vesper.app (universal arm64 + x86_64)..."
swiftc -O -target arm64-apple-macos12.0 \
  "${FRAMEWORKS[@]}" \
  "${COMMON_SOURCES[@]}" "$ROOT_DIR/Sources/main.swift" \
  -o "$BUILD_DIR/Vesper-app-arm64"

swiftc -O -target x86_64-apple-macos12.0 \
  "${FRAMEWORKS[@]}" \
  "${COMMON_SOURCES[@]}" "$ROOT_DIR/Sources/main.swift" \
  -o "$BUILD_DIR/Vesper-app-x86_64"

APP_BUNDLE="$PKG_DIR/Vesper.app"
mkdir -p "$APP_BUNDLE/Contents/MacOS" "$APP_BUNDLE/Contents/Resources"
lipo -create "$BUILD_DIR/Vesper-app-arm64" "$BUILD_DIR/Vesper-app-x86_64" \
  -output "$APP_BUNDLE/Contents/MacOS/Vesper"
cp "$ROOT_DIR/Info-App.plist" "$APP_BUNDLE/Contents/Info.plist"
codesign --force --deep --sign - "$APP_BUNDLE"

cp "$ROOT_DIR/Install-macOS.command" "$PKG_DIR/"
cp "$ROOT_DIR/Uninstall-macOS.command" "$PKG_DIR/"
cp "$ROOT_DIR/README-macOS.txt" "$PKG_DIR/"
[ -f "$REPO_DIR/LICENSE" ] && cp "$REPO_DIR/LICENSE" "$PKG_DIR/"
chmod +x "$PKG_DIR/Install-macOS.command" "$PKG_DIR/Uninstall-macOS.command"

(cd "$BUILD_DIR" && zip -r -q "$ZIP_PATH" "$PKG_NAME")
echo "Created $ZIP_PATH"
ls -lh "$ZIP_PATH"
