#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
source Scripts/toolchain.sh
configuration="${CONFIGURATION:-release}"
xcrun swift build -c "$configuration"
binary_dir="$(xcrun swift build -c "$configuration" --show-bin-path)"
app_path="$PWD/dist/VS Code Switcher.app"
mkdir -p "$app_path/Contents/MacOS" "$app_path/Contents/Resources"
cp "$binary_dir/VSCodeSwitcher" "$app_path/Contents/MacOS/VSCodeSwitcher"
rm -rf "$app_path/Contents/Resources/VSCodeSwitcher_SwitcherCore.bundle"
cp -R "$binary_dir/VSCodeSwitcher_SwitcherCore.bundle" "$app_path/Contents/Resources/"
cp Resources/Info.plist "$app_path/Contents/Info.plist"
printf 'APPL????' > "$app_path/Contents/PkgInfo"
xcrun swift Scripts/create-icon.swift "$PWD/.build/AppIcon.iconset"
iconutil -c icns "$PWD/.build/AppIcon.iconset" -o "$app_path/Contents/Resources/AppIcon.icns"
codesign --force --options runtime --sign "${SIGNING_IDENTITY:--}" "$app_path"
codesign --verify --strict "$app_path"
printf 'Built: %s\n' "$app_path"
