#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 1 ]]; then
    printf 'Usage: %s <package-directory>\n' "$0" >&2
    exit 1
fi

package_directory=$1
if [[ ! -d "$package_directory" ]]; then
    printf 'Package directory not found: %s\n' "$package_directory" >&2
    exit 1
fi

blocked_file_found=false
while IFS= read -r -d '' file_path; do
    file_name=$(basename "$file_path")
    lower_file_name=$(printf '%s' "$file_name" | tr '[:upper:]' '[:lower:]')
    case "$lower_file_name" in
        *.bpk|*.spk|*.lpk|*.lpm|*.lps|*.pal|*.ccs|*.cco|*.cce)
            printf 'Prohibited original-data or map asset in package: %s\n' "$file_path" >&2
            blocked_file_found=true
            ;;
    esac
done < <(find "$package_directory" -type f -print0)

blocked_directory_found=false
while IFS= read -r -d '' directory_path; do
    directory_name=$(basename "$directory_path")
    lower_directory_name=$(printf '%s' "$directory_name" | tr '[:upper:]' '[:lower:]')
    if [[ "$lower_directory_name" == "assets" || "$lower_directory_name" == "imported" ]]; then
        printf 'Prohibited asset directory in package: %s\n' "$directory_path" >&2
        blocked_directory_found=true
    fi
done < <(find "$package_directory" -type d -print0)

if [[ "$blocked_file_found" == true || "$blocked_directory_found" == true ]]; then
    exit 1
fi

printf 'Verified that the package contains no prohibited KKND2 or CCS/CCE asset files.\n'
