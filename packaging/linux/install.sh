#!/bin/sh
# Adds MixDesk to the application menu of the current user (no root needed).
# Run it from the unpacked folder: ./install.sh   — remove again with: ./install.sh --remove
set -e
HERE="$(cd "$(dirname "$0")" && pwd)"
APPS="${XDG_DATA_HOME:-$HOME/.local/share}/applications"
ICONS="${XDG_DATA_HOME:-$HOME/.local/share}/icons/hicolor/256x256/apps"

if [ "$1" = "--remove" ]; then
    rm -f "$APPS/mixdesk.desktop" "$ICONS/mixdesk.png"
    echo "MixDesk aus dem Anwendungsmenü entfernt."
    exit 0
fi

mkdir -p "$APPS" "$ICONS"
cp "$HERE/mixdesk.png" "$ICONS/mixdesk.png"
sed "s|^Exec=.*|Exec=\"$HERE/MixDesk\"|" "$HERE/mixdesk.desktop" > "$APPS/mixdesk.desktop"
chmod +x "$HERE/MixDesk"
command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database "$APPS" >/dev/null 2>&1 || true
echo "MixDesk ist jetzt im Anwendungsmenü (startet aus $HERE)."
