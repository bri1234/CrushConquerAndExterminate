#!/usr/bin/env bash
set -euo pipefail

if [[ $# -lt 1 || ("$1" != "arm64" && "$1" != "x64") ]]; then
    printf 'Usage: %s <arm64|x64> [output-directory] [version]\n' "$0" >&2
    exit 1
fi

architecture=$1
script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
repository_root=$(cd -- "$script_dir/../.." && pwd)
output_directory=${2:-"$repository_root/artifacts/release"}
requested_version=${3:-${RELEASE_VERSION:-}}
project_file="$repository_root/src/GameApp/GameApp.csproj"
icon_source="$repository_root/assets/graphics/ui/icons/Icon.png"
package_verifier="$script_dir/verify-package-content.sh"
app_name="Crush, Conquer and Exterminate.app"
artifact_name="CrushConquerAndExterminate-macOS-$architecture-unsigned.tar.gz"

require_command() {
    if ! command -v "$1" >/dev/null 2>&1; then
        printf 'Required command not found: %s\n' "$1" >&2
        exit 1
    fi
}

require_file() {
    if [[ ! -f "$1" ]]; then
        printf 'Required file not found: %s\n' "$1" >&2
        exit 1
    fi
}

resolve_version() {
    local candidate=$requested_version
    if [[ -z "$candidate" ]]; then
        candidate=$(git -C "$repository_root" describe --tags --match 'v[0-9]*' --abbrev=0 2>/dev/null || true)
    fi
    if [[ -z "$candidate" ]]; then
        candidate=0.1.0
    fi
    candidate=${candidate#v}
    candidate=${candidate%%-*}
    if [[ ! "$candidate" =~ ^[0-9]+\.[0-9]+\.[0-9]+(\.[0-9]+)?$ ]]; then
        printf 'Version is not a numeric macOS bundle version: %s\n' "$candidate" >&2
        exit 1
    fi
    printf '%s\n' "$candidate"
}

require_command dotnet
require_command git
require_command iconutil
require_command mktemp
require_command sips
require_command tar
require_file "$project_file"
require_file "$repository_root/LICENSE"
require_file "$repository_root/README.md"
require_file "$icon_source"
require_file "$package_verifier"

version=$(resolve_version)
output_directory=$(mkdir -p -- "$output_directory" && cd -- "$output_directory" && pwd)
work_directory=$(mktemp -d "${TMPDIR:-/tmp}/cce-release-macos.XXXXXXXX")
cleanup() {
    rm -rf -- "$work_directory"
}
trap cleanup EXIT

publish_directory="$work_directory/publish"
bundle_directory="$work_directory/package/$app_name"
macos_directory="$bundle_directory/Contents/MacOS"
resources_directory="$bundle_directory/Contents/Resources"
iconset_directory="$work_directory/GameApp.iconset"

dotnet publish "$project_file" \
    --disable-build-servers \
    --configuration Release \
    --runtime "osx-$architecture" \
    --self-contained true \
    --output "$publish_directory" \
    -p:PublishTrimmed=false \
    -p:PublishSingleFile=false \
    -p:DebugSymbols=false \
    -p:DebugType=None

require_file "$publish_directory/GameApp"
bash "$package_verifier" "$publish_directory"

mkdir -p -- "$macos_directory" "$resources_directory"
cp -R -- "$publish_directory/." "$macos_directory/"
chmod +x "$macos_directory/GameApp"
if [[ -d "$macos_directory/Content" ]]; then
    mv -- "$macos_directory/Content" "$resources_directory/Content"
fi
cp -- "$repository_root/LICENSE" "$repository_root/README.md" "$resources_directory/"

mkdir -p -- "$iconset_directory"
sips -z 16 16 "$icon_source" --out "$iconset_directory/icon_16x16.png" >/dev/null
sips -z 32 32 "$icon_source" --out "$iconset_directory/icon_16x16@2x.png" >/dev/null
sips -z 32 32 "$icon_source" --out "$iconset_directory/icon_32x32.png" >/dev/null
sips -z 64 64 "$icon_source" --out "$iconset_directory/icon_32x32@2x.png" >/dev/null
sips -z 128 128 "$icon_source" --out "$iconset_directory/icon_128x128.png" >/dev/null
sips -z 256 256 "$icon_source" --out "$iconset_directory/icon_128x128@2x.png" >/dev/null
sips -z 256 256 "$icon_source" --out "$iconset_directory/icon_256x256.png" >/dev/null
sips -z 512 512 "$icon_source" --out "$iconset_directory/icon_256x256@2x.png" >/dev/null
sips -z 512 512 "$icon_source" --out "$iconset_directory/icon_512x512.png" >/dev/null
sips -z 1024 1024 "$icon_source" --out "$iconset_directory/icon_512x512@2x.png" >/dev/null
iconutil -c icns "$iconset_directory" -o "$resources_directory/GameApp.icns"

cat >"$bundle_directory/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleDevelopmentRegion</key>
    <string>en</string>
    <key>CFBundleDisplayName</key>
    <string>Crush, Conquer and Exterminate</string>
    <key>CFBundleExecutable</key>
    <string>GameApp</string>
    <key>CFBundleIconFile</key>
    <string>GameApp</string>
    <key>CFBundleIdentifier</key>
    <string>org.crushconquerandexterminate.GameApp</string>
    <key>CFBundleInfoDictionaryVersion</key>
    <string>6.0</string>
    <key>CFBundleName</key>
    <string>Crush, Conquer and Exterminate</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>$version</string>
    <key>CFBundleVersion</key>
    <string>$version</string>
    <key>LSMinimumSystemVersion</key>
    <string>12.0</string>
    <key>NSHighResolutionCapable</key>
    <true/>
</dict>
</plist>
EOF

temporary_archive="$work_directory/$artifact_name"
tar -C "$work_directory/package" -czf "$temporary_archive" "$app_name"
mv -f -- "$temporary_archive" "$output_directory/$artifact_name"

printf 'Created:\n  %s\n' "$output_directory/$artifact_name"
