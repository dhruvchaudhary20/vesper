#!/usr/bin/env bash
set -euo pipefail

echo ""
echo "  Removing Vesper for macOS..."
rm -rf "$HOME/Library/Screen Savers/Vesper.saver"
rm -rf "/Applications/Vesper.app" "$HOME/Applications/Vesper.app"
echo "  Removed Vesper.saver and Vesper.app."
echo "  (Settings in ~/Library/Application Support/Vesper were kept.)"
echo ""
