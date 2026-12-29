#!/usr/bin/env bash
set -euo pipefail

script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
repository_root=$(cd -- "$script_dir/../.." && pwd)
output_directory=${1:-"$repository_root/artifacts/release"}
checksum_name=SHA256SUMS
expected_files=(
    CrushConquerAndExterminate-Windows-x64.zip
    CrushConquerAndExterminate-Windows-x64.msi
    CrushConquerAndExterminate-Linux-x64.tar.gz
    CrushConquerAndExterminate-Linux-x86_64.AppImage
    CrushConquerAndExterminate-macOS-arm64-unsigned.tar.gz
    CrushConquerAndExterminate-macOS-x64-unsigned.tar.gz
)

if ! command -v sha256sum >/dev/null 2>&1; then
    printf 'Required command not found: sha256sum\n' >&2
    exit 1
fi
if [[ ! -d "$output_directory" ]]; then
    printf 'Release output directory not found: %s\n' "$output_directory" >&2
    exit 1
fi

output_directory=$(cd -- "$output_directory" && pwd)
for file_name in "${expected_files[@]}"; do
    if [[ ! -s "$output_directory/$file_name" ]]; then
        printf 'Expected non-empty release artifact not found: %s\n' "$file_name" >&2
        exit 1
    fi
done

while IFS= read -r file_path; do
    file_name=${file_path#./}
    if [[ "$file_name" == "$checksum_name" ]]; then
        continue
    fi

    is_expected=false
    for expected_file in "${expected_files[@]}"; do
        if [[ "$file_name" == "$expected_file" ]]; then
            is_expected=true
            break
        fi
    done
    if [[ "$is_expected" == false ]]; then
        printf 'Unexpected file in release output directory: %s\n' "$file_name" >&2
        exit 1
    fi
done < <(cd -- "$output_directory" && find . -maxdepth 1 -type f -print)

temporary_checksum=$(mktemp "$output_directory/.SHA256SUMS.XXXXXXXX")
cleanup() {
    rm -f -- "$temporary_checksum"
}
trap cleanup EXIT

(
    cd -- "$output_directory"
    sha256sum -- "${expected_files[@]}"
) >"$temporary_checksum"
mv -f -- "$temporary_checksum" "$output_directory/$checksum_name"
trap - EXIT

file_count=$(find "$output_directory" -maxdepth 1 -type f | wc -l | tr -d '[:space:]')
if [[ "$file_count" != 7 ]]; then
    printf 'Expected exactly seven release artifacts, found %s.\n' "$file_count" >&2
    exit 1
fi

printf 'Created:\n  %s\n' "$output_directory/$checksum_name"
