#!/usr/bin/env bash
# Builds TidyPC.app for one Mac chip type and zips it.
# Usage: build/package-mac.sh <version> <runtime id, e.g. osx-arm64> <zip-name>
set -euo pipefail
VERSION="${1:?version}"
RID="${2:?runtime id}"
ZIP="${3:?zip name}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
WORK="$ROOT/out/$RID"

rm -rf "$WORK"
mkdir -p "$WORK"
dotnet publish "$ROOT/src/TidyPC.Desktop/TidyPC.Desktop.csproj" -c Release -r "$RID" --self-contained true \
  -p:Version="$VERSION" -p:SourceRevisionId="$(git -C "$ROOT" rev-parse HEAD)" -p:UseAppHost=true -o "$WORK/publish"

APP="$WORK/TidyPC.app"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp -R "$WORK/publish/." "$APP/Contents/MacOS/"
sed "s/__VERSION__/$VERSION/g" "$ROOT/build/Info.plist" > "$APP/Contents/Info.plist"
cp "$ROOT/build/icon/tidypc.icns" "$APP/Contents/Resources/TidyPC.icns"
chmod +x "$APP/Contents/MacOS/TidyPC"

# Ad-hoc signature: required for Apple-chip Macs to run it at all. (Not a paid Apple Developer signature.)
codesign --force --deep --sign - "$APP"
codesign --verify --deep "$APP"

ditto -c -k --keepParent "$APP" "$ROOT/out/$ZIP"
echo "Built $ROOT/out/$ZIP"
