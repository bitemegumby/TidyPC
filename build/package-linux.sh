#!/usr/bin/env bash
# Builds the Ubuntu installer (.deb).
# Usage: build/package-linux.sh <version> <deb-name>
set -euo pipefail
VERSION="${1:?version}"
DEB="${2:?deb name}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
WORK="$ROOT/out/linux-x64"
PKG="$WORK/pkg"

rm -rf "$WORK"
mkdir -p "$WORK"
dotnet publish "$ROOT/src/TidyPC.Desktop/TidyPC.Desktop.csproj" -c Release -r linux-x64 --self-contained true \
  -p:Version="$VERSION" -o "$WORK/publish"

mkdir -p "$PKG/DEBIAN" "$PKG/opt/tidypc" "$PKG/usr/bin" "$PKG/usr/share/applications"
cp -R "$WORK/publish/." "$PKG/opt/tidypc/"
chmod 755 "$PKG/opt/tidypc/TidyPC"
ln -s /opt/tidypc/TidyPC "$PKG/usr/bin/tidypc"
cp "$ROOT/build/tidypc.desktop" "$PKG/usr/share/applications/tidypc.desktop"
sed "s/__VERSION__/$VERSION/g" "$ROOT/build/debian-control" > "$PKG/DEBIAN/control"
find "$PKG" -type d -exec chmod 755 {} +

dpkg-deb --build --root-owner-group "$PKG" "$ROOT/out/$DEB"
dpkg-deb --info "$ROOT/out/$DEB"
echo "Built $ROOT/out/$DEB"
