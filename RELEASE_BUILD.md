# Release Build Process

This document defines the release artifacts and build automation for `GameApp`.
Every release includes all 30 project maps. Original and converted KKND2 data must stay out of packages.
Application releases must preserve the CCS and CCE format versions.

## Release artifacts

Every complete release produces exactly these seven artifacts:

1. `CrushConquerAndExterminate-Windows-x64.zip`
2. `CrushConquerAndExterminate-Windows-x64.msi`
3. `CrushConquerAndExterminate-Linux-x64.tar.gz`
4. `CrushConquerAndExterminate-Linux-x86_64.AppImage`
5. `CrushConquerAndExterminate-macOS-arm64-unsigned.tar.gz`
6. `CrushConquerAndExterminate-macOS-x64-unsigned.tar.gz`
7. `SHA256SUMS`

`SHA256SUMS` contains SHA-256 hashes for the other six artifacts. It does not contain a hash
of itself.

## Priority 1: local release scripts

Local scripts are the source of truth for release creation. Each operating system has one native
build script, and no script attempts to build all platforms. The structure is:

```text
scripts/release/
|-- build-linux.sh
|-- build-windows.ps1
|-- build-macos.sh
|-- verify-package-content.sh
|-- Verify-PackageContent.ps1
`-- create-checksums.sh
```

Each platform script runs on its target operating system, places its artifacts in a specified
release output directory, and:

- runs `dotnet publish` as a self-contained, non-trimmed release;
- uses `linux-x64`, `win-x64`, `osx-arm64`, or `osx-x64` as appropriate;
- packages the MonoGame `Content` directory, the `Assets3D` model catalog and files,
  the background soundtrack, the font license and native runtime dependencies;
- recursively rejects original KKND2 file formats, loose CCS/CCE files and directories named `assets` or `imported` from the
  publish output before packaging;
- fails immediately when publishing or packaging fails; and
- treats only the explicit `dotnet publish` output as package input and never edits generated
  files under `bin/` or `obj/`.

The Linux script creates the `.tar.gz` archive and a type 2 AppImage. It appends a Zstandard-compressed
SquashFS to the official x86-64 AppImage runtime and tests extraction without FUSE.

On the first build, the script downloads the [pinned runtime](https://github.com/AppImage/type2-runtime/releases/tag/20251108)
and caches it at `$XDG_CACHE_HOME/cce/appimage/20251108/runtime-x86_64` (default cache root
`~/.cache`). For offline packaging, prepopulate this path with the same release binary.
The script verifies the runtime SHA-256 on every build. Update the version and checksum together.

The Windows PowerShell script creates the ZIP archive and uses a WiX project/tool to create the
MSI.
The macOS script creates separate unsigned `.app` bundles for Apple Silicon and Intel, then
archives them with `tar.gz` so executable permissions are preserved. The macOS packages are
experimental community builds and are not notarized. It accepts `arm64` or `x64` as an
architecture argument so the same script can create both packages on macOS.

## Bundled map provenance

The [map builder](scripts/maps/) uses independent contour lines, waterways, roads and starting areas for
each arena. Seeded variation shapes the banks, rock formations and vegetation when the maps are built.
The placement planner verifies access to every well and starting area for all three factions. It reads no external game data. Run
`dotnet run --project scripts/maps` from the repository root to regenerate the CCE archives. GameApp embeds
these 30 named resources and verifies their SHA-256 checksums during the build. Review layout changes,
licensing and regenerated files before updating the approved hashes in `src/GameApp/GameApp.csproj`.
Never approve a local import. The package checks also reject loose map archives and source installation files.

Run the scripts from any working directory. If no output directory is supplied, they write to
`artifacts/release`:

```shell
# Linux x86-64: requires .NET 10 SDK, squashfs-tools, sha256sum and curl for the first download
bash scripts/release/build-linux.sh [output-directory]

# Windows: requires .NET 10 SDK; the repository-local WiX 5 tool is restored automatically
pwsh -File scripts/release/build-windows.ps1 [-OutputDirectory path] [-Version 0.1.0]

# macOS: requires .NET 10 SDK and the Xcode command-line tools
bash scripts/release/build-macos.sh arm64 [output-directory] [version]
bash scripts/release/build-macos.sh x64 [output-directory] [version]

# Linux, after collecting all six packages in the same directory
bash scripts/release/create-checksums.sh [output-directory]
```

The package version is taken from an explicit argument, `RELEASE_VERSION`, or the latest numeric
`v` tag. If none is available, `0.1.0` is used. This package version does not alter the CCS or CCE
file format versions.

For a complete local release, the two artifacts from each operating system are collected in one
directory on Linux. `create-checksums.sh` then verifies the exact six package names and non-zero
file sizes before creating `SHA256SUMS`. The release is complete only when exactly the seven
documented artifacts exist. Packages must be tested on their target operating systems.

## Priority 2: GitHub Actions

After the local scripts are stable, `.github/workflows/release.yml` should call them instead of
duplicating packaging logic. A release tag such as `v0.1.0`, or a manual `workflow_dispatch`,
starts these jobs:

```text
verify
|-- linux: Linux tar.gz and AppImage
|-- windows: Windows ZIP and MSI
|-- macos-arm64: experimental ARM64 tar.gz
|-- macos-x64: experimental Intel tar.gz
`-- release: checksums and draft GitHub Release
```

The platform jobs use native GitHub-hosted Linux, Windows, and macOS runners and invoke the same
local scripts used by developers. Each job uploads its packages as temporary Actions artifacts.
A final Linux release job downloads all six into one directory, runs `create-checksums.sh`,
verifies that exactly seven release files exist, and attaches them to a draft GitHub Release.

The workflow needs only repository release permission:

```yaml
permissions:
  contents: write
```

It can use the automatically provided `GITHUB_TOKEN`; no personal access token is required.
Initial releases should remain drafts until the packages have been tested on Windows, Linux,
and macOS.
