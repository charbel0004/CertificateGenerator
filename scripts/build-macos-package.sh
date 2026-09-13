#!/bin/zsh
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "$0")/.." && pwd)"
APP_NAME="Certificate Generator"
BUNDLE_ID="com.charbelnasr.certificategenerator"
VERSION="1.0.0"
RUNTIME_ID="osx-arm64"

BUILD_DIR="$ROOT_DIR/build/macos"
PUBLISH_DIR="$BUILD_DIR/publish"
ICON_PNG="$BUILD_DIR/AppIcon-1024.png"
ICONSET_DIR="$BUILD_DIR/AppIcon.iconset"
ICON_ICNS="$BUILD_DIR/AppIcon.icns"
APP_DIR="$BUILD_DIR/$APP_NAME.app"
PKG_ROOT="$BUILD_DIR/pkgroot"
PKG_PATH="$BUILD_DIR/$APP_NAME-$VERSION.pkg"
SYSTEM_ICON_PRIMARY="/System/Library/CoreServices/Certificate Assistant.app/Contents/Resources/AppIcon.icns"
SYSTEM_ICON_FALLBACK="/System/Library/CoreServices/CoreTypes.bundle/Contents/Resources/GenericApplicationIcon.icns"

rm -rf "$BUILD_DIR"
mkdir -p "$BUILD_DIR"

python3 "$ROOT_DIR/scripts/generate_app_icon.py" "$ICON_PNG"

mkdir -p "$ICONSET_DIR"
cp "$ICON_PNG" "$ICONSET_DIR/icon_512x512@2x.png"
sips -z 16 16 "$ICON_PNG" --out "$ICONSET_DIR/icon_16x16.png" >/dev/null
sips -z 32 32 "$ICON_PNG" --out "$ICONSET_DIR/icon_16x16@2x.png" >/dev/null
sips -z 32 32 "$ICON_PNG" --out "$ICONSET_DIR/icon_32x32.png" >/dev/null
sips -z 64 64 "$ICON_PNG" --out "$ICONSET_DIR/icon_32x32@2x.png" >/dev/null
sips -z 128 128 "$ICON_PNG" --out "$ICONSET_DIR/icon_128x128.png" >/dev/null
sips -z 256 256 "$ICON_PNG" --out "$ICONSET_DIR/icon_128x128@2x.png" >/dev/null
sips -z 256 256 "$ICON_PNG" --out "$ICONSET_DIR/icon_256x256.png" >/dev/null
sips -z 512 512 "$ICON_PNG" --out "$ICONSET_DIR/icon_256x256@2x.png" >/dev/null
sips -z 512 512 "$ICON_PNG" --out "$ICONSET_DIR/icon_512x512.png" >/dev/null
cp "$ICON_PNG" "$ICONSET_DIR/icon_512x512@2x.png"

if ! iconutil -c icns "$ICONSET_DIR" -o "$ICON_ICNS"; then
  if [[ -f "$SYSTEM_ICON_PRIMARY" ]]; then
    cp "$SYSTEM_ICON_PRIMARY" "$ICON_ICNS"
  else
    cp "$SYSTEM_ICON_FALLBACK" "$ICON_ICNS"
  fi
fi

dotnet publish "$ROOT_DIR/Certificate GeneRator.csproj" \
  -c Release \
  -r "$RUNTIME_ID" \
  --self-contained true \
  --no-restore \
  -o "$PUBLISH_DIR"

mkdir -p "$APP_DIR/Contents/MacOS" "$APP_DIR/Contents/Resources/publish"
cp -R "$PUBLISH_DIR"/. "$APP_DIR/Contents/Resources/publish/"
cp "$ICON_ICNS" "$APP_DIR/Contents/Resources/AppIcon.icns"

cat > "$APP_DIR/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleDevelopmentRegion</key>
    <string>en</string>
    <key>CFBundleDisplayName</key>
    <string>Certificate Generator</string>
    <key>CFBundleExecutable</key>
    <string>Certificate Generator</string>
    <key>CFBundleIconFile</key>
    <string>AppIcon</string>
    <key>CFBundleIdentifier</key>
    <string>com.charbelnasr.certificategenerator</string>
    <key>CFBundleInfoDictionaryVersion</key>
    <string>6.0</string>
    <key>CFBundleName</key>
    <string>Certificate Generator</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>1.0.0</string>
    <key>CFBundleVersion</key>
    <string>1.0.0</string>
    <key>LSApplicationCategoryType</key>
    <string>public.app-category.productivity</string>
    <key>LSMinimumSystemVersion</key>
    <string>13.0</string>
    <key>NSHighResolutionCapable</key>
    <true/>
</dict>
</plist>
PLIST

cat > "$APP_DIR/Contents/MacOS/$APP_NAME" <<'LAUNCHER'
#!/bin/zsh
set -euo pipefail
SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
APP_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
EXECUTABLE="$APP_DIR/Resources/publish/Certificate GeneRator"
exec "$EXECUTABLE" "$@"
LAUNCHER

chmod +x "$APP_DIR/Contents/MacOS/$APP_NAME"
echo -n "APPL????" > "$APP_DIR/Contents/PkgInfo"

mkdir -p "$PKG_ROOT/Applications"
cp -R "$APP_DIR" "$PKG_ROOT/Applications/"

pkgbuild \
  --root "$PKG_ROOT" \
  --identifier "$BUNDLE_ID" \
  --version "$VERSION" \
  --install-location "/" \
  "$PKG_PATH"

echo "App bundle: $APP_DIR"
echo "Installer package: $PKG_PATH"
