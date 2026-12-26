#!/bin/bash
# Usage: ./package.sh arm64|x86_64  ->  dist/VLCUpdater-macOS-<version>-<arch>.dmg
set -euo pipefail
arch=$1
ver=$(tr -d '[:space:]' < VERSION)
swift build -c release --arch "$arch"
bin=$(swift build -c release --arch "$arch" --show-bin-path)
app="build/$arch/VLC Updater.app"
rm -rf "build/$arch"; mkdir -p "$app/Contents/MacOS" dist
mkdir -p "$app/Contents/Resources"
cp "$bin/VLCUpdater" "$app/Contents/MacOS/"
cp AppIcon.icns "$app/Contents/Resources/"
cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<plist version="1.0"><dict>
<key>CFBundleExecutable</key><string>VLCUpdater</string>
<key>CFBundleIdentifier</key><string>surf.devs.vlcupdater</string>
<key>CFBundleName</key><string>VLC Updater</string>
<key>CFBundleIconFile</key><string>AppIcon</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>$ver</string>
<key>CFBundleVersion</key><string>$ver</string>
<key>LSMinimumSystemVersion</key><string>13.0</string>
<key>NSHighResolutionCapable</key><true/>
</dict></plist>
PLIST
codesign --force --sign - "$app"
ln -s /Applications "build/$arch/Applications"
hdiutil create -volname "VLC Updater" -srcfolder "build/$arch" -ov -format UDZO "dist/VLCUpdater-macOS-$ver-$arch.dmg"
