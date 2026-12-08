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
  -p:Version="$VERSION" -p:SourceRevisionId="$(git -C "$ROOT" rev-parse HEAD)" -o "$WORK/publish"

mkdir -p "$PKG/DEBIAN" "$PKG/opt/tidypc" "$PKG/usr/bin" "$PKG/usr/share/applications"
cp -R "$WORK/publish/." "$PKG/opt/tidypc/"
chmod 755 "$PKG/opt/tidypc/TidyPC"
ln -s /opt/tidypc/TidyPC "$PKG/usr/bin/tidypc"
cp "$ROOT/build/tidypc.desktop" "$PKG/usr/share/applications/tidypc.desktop"
for size in 16 24 32 48 64 128 256 512; do
  mkdir -p "$PKG/usr/share/icons/hicolor/${size}x${size}/apps"
  cp "$ROOT/build/icon/png-$size.png" "$PKG/usr/share/icons/hicolor/${size}x${size}/apps/tidypc.png"
done
mkdir -p "$PKG/usr/share/icons/hicolor/scalable/apps"
cp "$ROOT/build/icon/tidypc.svg" "$PKG/usr/share/icons/hicolor/scalable/apps/tidypc.svg"
find "$PKG/usr/share/icons" -type f -exec chmod 644 {} +
mkdir -p "$PKG/usr/share/metainfo"
cp "$ROOT/build/tidypc.metainfo.xml" "$PKG/usr/share/metainfo/io.github.bitemegumby.tidypc.metainfo.xml"
chmod 644 "$PKG/usr/share/metainfo/io.github.bitemegumby.tidypc.metainfo.xml"
install -m 755 "$ROOT/build/debian-postinst" "$PKG/DEBIAN/postinst"
install -m 755 "$ROOT/build/debian-postrm" "$PKG/DEBIAN/postrm"
sed "s/__VERSION__/$VERSION/g" "$ROOT/build/debian-control" > "$PKG/DEBIAN/control"
find "$PKG" -type d -exec chmod 755 {} +

dpkg-deb --build --root-owner-group "$PKG" "$ROOT/out/$DEB"
dpkg-deb --info "$ROOT/out/$DEB"
dpkg-deb --contents "$ROOT/out/$DEB" | grep -E "icons|applications|metainfo"
echo "Built $ROOT/out/$DEB"
