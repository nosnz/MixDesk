#!/usr/bin/env bash
# Packs a linux-x64 publish folder into dist/MixDesk-<version>-linux-x64.tar.gz and dist/MixDesk-<version>-x86_64.AppImage.
# Usage: packaging/linux/package.sh <version> <publish dir> [appimagetool]
set -euo pipefail
VERSION="$1"
PUB="$(cd "$2" && pwd)"
TOOL="${3:-appimagetool}"
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
HERE="$ROOT/packaging/linux"
ICON="$ROOT/src/MixDesk.Avalonia/Assets/mixdesk.png"
OUT="$ROOT/dist"
STAGE="$(mktemp -d)"
mkdir -p "$OUT"

# --- tar.gz: unpack anywhere, run ./MixDesk, optionally ./install.sh for the menu entry ---
mkdir -p "$STAGE/MixDesk"
cp -a "$PUB"/. "$STAGE/MixDesk/"
cp "$HERE/install.sh" "$HERE/mixdesk.desktop" "$ICON" "$STAGE/MixDesk/"
chmod +x "$STAGE/MixDesk/MixDesk" "$STAGE/MixDesk/install.sh"
tar -C "$STAGE" -czf "$OUT/MixDesk-$VERSION-linux-x64.tar.gz" MixDesk

# --- AppImage: one file, chmod +x and start ---
APPDIR="$STAGE/AppDir"
mkdir -p "$APPDIR/usr/bin" "$APPDIR/usr/share/applications" "$APPDIR/usr/share/icons/hicolor/256x256/apps"
cp -a "$PUB"/. "$APPDIR/usr/bin/"
chmod +x "$APPDIR/usr/bin/MixDesk"
cp "$HERE/mixdesk.desktop" "$APPDIR/mixdesk.desktop"
cp "$HERE/mixdesk.desktop" "$APPDIR/usr/share/applications/mixdesk.desktop"
cp "$ICON" "$APPDIR/mixdesk.png"
cp "$ICON" "$APPDIR/usr/share/icons/hicolor/256x256/apps/mixdesk.png"
ln -s mixdesk.png "$APPDIR/.DirIcon"
cat > "$APPDIR/AppRun" <<'EOF'
#!/bin/sh
HERE="$(dirname "$(readlink -f "$0")")"
exec "$HERE/usr/bin/MixDesk" "$@"
EOF
chmod +x "$APPDIR/AppRun"
ARCH=x86_64 APPIMAGE_EXTRACT_AND_RUN=1 "$TOOL" "$APPDIR" "$OUT/MixDesk-$VERSION-x86_64.AppImage"

rm -rf "$STAGE"
ls -la "$OUT"
