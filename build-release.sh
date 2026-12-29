#!/usr/bin/env bash
set -euo pipefail

# Build the Linux AppImage and tar.gz archive.
root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
exec bash "$root/scripts/release/build-linux.sh" "$@"
