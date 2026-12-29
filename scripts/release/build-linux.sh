#!/usr/bin/env bash
set -euo pipefail

script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
repository_root=$(cd -- "$script_dir/../.." && pwd)
output_directory=${1:-"$repository_root/artifacts/release"}
project_file="$repository_root/src/GameApp/GameApp.csproj"
icon_file="$repository_root/assets/graphics/ui/icons/Icon.png"
desktop_file="$script_dir/linux/crushconquerandexterminate.desktop"
app_run_file="$script_dir/linux/AppRun"
package_verifier="$script_dir/verify-package-content.sh"
archive_name="CrushConquerAndExterminate-Linux-x64.tar.gz"
appimage_name="CrushConquerAndExterminate-Linux-x86_64.AppImage"
package_name="CrushConquerAndExterminate"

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

require_command dotnet
require_command tar
require_command mktemp
require_file "$project_file"
require_file "$repository_root/LICENSE"
require_file "$repository_root/README.md"
require_file "$icon_file"
require_file "$desktop_file"
require_file "$app_run_file"
require_file "$package_verifier"

require_command mksquashfs
require_command sha256sum

runtime_version=20251108
runtime_sha256=2fca8b443c92510f1483a883f60061ad09b46b978b2631c807cd873a47ec260d
runtime_url="https://github.com/AppImage/type2-runtime/releases/download/$runtime_version/runtime-x86_64"
cache_directory="${XDG_CACHE_HOME:-$HOME/.cache}/cce/appimage/$runtime_version"
cached_runtime="$cache_directory/runtime-x86_64"

output_directory=$(mkdir -p -- "$output_directory" && cd -- "$output_directory" && pwd)
work_directory=$(mktemp -d "${TMPDIR:-/tmp}/cce-release-linux.XXXXXXXX")
cleanup() {
    rm -rf -- "$work_directory"
}
trap cleanup EXIT

publish_directory="$work_directory/publish"
package_directory="$work_directory/package/$package_name"
app_dir="$work_directory/AppDir"

# Verify the exact runtime bytes used for this build, including on cache hits.
runtime_file="$work_directory/runtime-x86_64"
if [[ -f "$cached_runtime" ]]; then
    cp -- "$cached_runtime" "$runtime_file"
else
    require_command curl
    curl --fail --location --show-error --retry 3 --output "$runtime_file" "$runtime_url"
fi

if ! (cd "$work_directory" && echo "$runtime_sha256  runtime-x86_64" | sha256sum --check); then
    printf 'Invalid AppImage runtime. Remove %s and retry.\n' "$cached_runtime" >&2
    exit 1
fi

if [[ ! -f "$cached_runtime" ]]; then
    mkdir -p -- "$cache_directory"
    cache_temp=$(mktemp "$cache_directory/runtime.XXXXXXXX")
    cp -- "$runtime_file" "$cache_temp"
    mv -f -- "$cache_temp" "$cached_runtime"
fi

dotnet publish "$project_file" \
    --disable-build-servers \
    --configuration Release \
    --runtime linux-x64 \
    --self-contained true \
    --output "$publish_directory" \
    -p:PublishTrimmed=false \
    -p:PublishSingleFile=false \
    -p:DebugSymbols=false \
    -p:DebugType=None

require_file "$publish_directory/GameApp"
bash "$package_verifier" "$publish_directory"

mkdir -p -- "$package_directory"
cp -a -- "$publish_directory/." "$package_directory/"
cp -- "$repository_root/LICENSE" "$repository_root/README.md" "$package_directory/"
chmod +x "$package_directory/GameApp"

temporary_archive="$work_directory/$archive_name"
tar -C "$work_directory/package" -czf "$temporary_archive" "$package_name"
mv -f -- "$temporary_archive" "$output_directory/$archive_name"

mkdir -p \
    "$app_dir/usr/bin" \
    "$app_dir/usr/share/applications" \
    "$app_dir/usr/share/icons/hicolor/512x512/apps"
cp -a -- "$package_directory/." "$app_dir/usr/bin/"
cp -- "$desktop_file" "$app_dir/crushconquerandexterminate.desktop"
cp -- "$desktop_file" "$app_dir/usr/share/applications/"
cp -- "$icon_file" "$app_dir/crushconquerandexterminate.png"
cp -- "$icon_file" \
    "$app_dir/usr/share/icons/hicolor/512x512/apps/crushconquerandexterminate.png"
cp -- "$app_run_file" "$app_dir/AppRun"
chmod +x "$app_dir/AppRun" "$app_dir/usr/bin/GameApp"

ln -s crushconquerandexterminate.png "$app_dir/.DirIcon"

# A type 2 AppImage stores the SquashFS directly after the ELF runtime.
squashfs_file="$work_directory/appimage.squashfs"
mksquashfs "$app_dir" "$squashfs_file" -noappend -all-root -comp zstd -no-progress

temporary_appimage="$work_directory/$appimage_name"
cat "$runtime_file" "$squashfs_file" > "$temporary_appimage"
chmod +x "$temporary_appimage"

# Test extraction without requiring FUSE or starting the game.
(cd "$work_directory" && "./$appimage_name" --appimage-extract >/dev/null)
require_file "$work_directory/squashfs-root/AppRun"
require_file "$work_directory/squashfs-root/usr/bin/GameApp"

mv -f -- "$temporary_appimage" "$output_directory/$appimage_name"

printf 'Created:\n  %s\n  %s\n' \
    "$output_directory/$archive_name" \
    "$output_directory/$appimage_name"
