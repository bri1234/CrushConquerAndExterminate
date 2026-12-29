# CCE Map Converter

This standalone utility builds local CCE skirmish maps from a player's own KKND2
installation. The converter ships without maps. It reads the layout and uses
CCE terrain graphics. It leaves the original installation unchanged.

## Windows

1. Install the .NET 10 x64 runtime if needed. Extract the entire ZIP and run
   `MapConverterApp.exe`.
2. Click **Choose installation...** and select the folder containing `LEVELS`.
   The converter looks for at least one `.lpm` file under `LEVELS/Multi`.
3. Keep the default multiplayer selection or select individual maps. Click
   **Convert selected maps**. The list shows any skipped files and the reasons.
4. Restart CCE and select a map starting with `LAYOUT_`. For network play, each
   player needs a matching local map. The lobby compares names and fingerprints.

The output folder is shown in the window. On Windows it is
`%LOCALAPPDATA%\CrushConquerAndExterminate\maps\layouts`. Existing files are
preserved. Cancelling a batch keeps completed maps.

## What is converted

- Multiplayer maps retain terrain, start positions, oil deposits and tech bunkers.
- Optional `.lps` missions in `LEVELS` become eight-player skirmish maps with
  planned starts and adjusted oil placement. The converter skips terrain smaller
  than 70 tiles in either dimension or without enough suitable starting areas.
- CCE supplies the landscape and the small fallback tileset in each archive.
  Original graphics, mission scripts, units and bases are omitted.

Use local files you are authorized to convert. Keep converted maps private
unless you have permission to share them.

## Build from the repository root

Run `dotnet run --project src/MapConverterApp` with the .NET 10 SDK or newer.
An optional installation folder can be passed after `--`.

To publish the standalone Windows build, run
`dotnet publish src/MapConverterApp -c Release -r win-x64 --self-contained false -p:DebugType=None -o artifacts/MapConverter-win-x64`.
