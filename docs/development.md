# Development guide

Run `dotnet run --project src/GameApp` from the repository root with the .NET 10 SDK.
You can also use `start_game.bat` on Windows or `./start_game.sh` on Linux and macOS. Run the commands below from the same directory.

## Documentation

| Topic | Maintained documentation |
| --- | --- |
| Development | [Release builds](../RELEASE_BUILD.md) |
| Graphics | [3D rendering](3d-rendering-plan.md), [terrain](terrain-plan.md), [UI artwork](../scripts/graphics/README.md) |
| Argon and Helium | [Argon test commands](../scripts/argon/README.md), [Helium behavior and settings](../src/GameAi.AiBotHelium/README.md) |
| Neon | [Runtime](../src/GameAi.AiBotNeon/README.md), [models](../src/GameAi.AiBotNeon/Models/README.md), [strategy](../src/GameAi.AiBotNeon/Strategy/README.md), [air missions](neon/air-missions.md) |
| AI evaluation | [Match recording and review](#match-recording), [training commands](../src/GameAi.EconomyModel.TrainingApp/README.md) |
| Economy | [Decision model and live integration](../src/GameAi.EconomyModel/README.md), [build orders and planning](../src/GameAi.BuildPlanner/BUILD_PLANNER.md), [optimization and opening book](../src/GameAi.EconomyModel.OptimizationApp/Configuration/README.md) |

## Debug keys

These only do something in a match that was started with debug mode enabled.

| Key | Effect |
|---|---|
| `I`, `A`, `V` | Places infantry, an aircraft, or a vehicle; `Shift`, `Ctrl` and `Alt` pick the variant. These keys replace the sidebar keys of the same letter here |
| `B` | Completes every upgrade of the own buildings, and likewise replaces the sidebar key |
| `F9` | Switches simulated network latency and jitter on and off |
| `F10` | Shows and hides the performance overlay |
| `F12` | Injects a local desync, to exercise the recovery path |

## Test arena

Debug builds provide a local test arena on the multiplayer maps. It opens on `MLTI_02` when available,
otherwise on the first bundled map. It can switch to every loaded map without opening a network connection
or multiplayer lobby.

| Command-line option | Scenario |
|---|---|
| `--testarena` | Shows the deterministic building-placement plans of `GameAi.BuildingPlacement` on the unchanged map. This is the default placement scenario and creates no players or simulation. |
| `--testarena=placement` | Explicit form of the default building-placement scenario. |
| `--testarena=bot` | Opens a setup screen to choose the multiplayer map and bot settings, then runs the bot in the regular deterministic AI/tick pipeline against one passive simulated participant. There is no human-controlled player. |

For example:

```sh
dotnet run --project src/GameApp/GameApp.csproj -- --testarena=bot
```

The placement arena uses a fixed seed; the bot arena lets you choose its seed. Both use fixed
start positions, so restarting with the same settings reproduces the same run. If `--testarena`
and `--start-multi` are supplied together, the test arena takes
precedence.

| Input | Effect |
|---|---|
| Right button held | Pans the map using the configured map-drag behavior |
| Left click on a building | Inspects its health and technology, regardless of owner; includes construction sites and neutral bunkers |
| Left click on empty map space | Clears the inspected building |
| Mouse wheel | Zooms in and out |
| Middle click | Resets the zoom |
| `Page Down` or `Page Up` | Switches to the next or previous multiplayer map and restarts the active scenario on it |
| `1` | Shows or hides the terrain regions in the placement scenario |
| `2` | Shows or hides the rated and rejected camp sites in the placement scenario |
| `3` | Shows or hides the selected camp with its buildings in the placement scenario |
| `F` | Selects the next faction and plans the camp again in the placement scenario |
| `Tab` or `Shift` + `Tab` | Selects the next or previous map start in the placement scenario |
| `Space` | Pauses or resumes the bot scenario |
| `.` | Advances one tick while the bot scenario is paused |
| `R` | Restarts the bot scenario |
| `Esc` | Returns to the main menu |

The bot arena additionally offers **8x and 16x**. Use `Ctrl` + `+` / `-` to change speed
and `Ctrl` + `Home` to return to 1x. Its status text shows the selected factor. Restarting the
scenario or changing maps retains that factor; reopening the arena resets it to 1x. Pause
retains the factor, and `.` still advances exactly one tick regardless of speed.

Building inspection uses the regular game's selection marker, health bar, and technology
indicators. Active upgrades show the regular progress bar. Selection and inspection work while
paused and update after single simulation steps; they do not issue gameplay commands. Destroying
or removing the selected building, restarting the scenario, or changing maps clears the selection.
In the static placement scenario, only real map buildings can be selected; planned building
previews are not simulated entities.

### Local HTTP diagnostics

**Settings > HTTP Diagnostics > Apply** enables or disables a read-only JSON listener immediately,
without restarting the application. The setting defaults to **On** and shows `Starting`, `On`, or
`Unavailable`; a bind failure, for example a second game instance on the same port, is recorded in
the application log. Switch the setting off and on after resolving a port conflict to retry.

The API listens at **http://127.0.0.1:18765**, bound only to IPv4 loopback. It works with regular
matches and `--testarena=bot`, including paused games; the static placement arena has no simulated
match to expose, and `GameHeadlessApp` does not start a listener.

| GET endpoint | Response |
| --- | --- |
| `/diagnostics/summary` | Match ID, seed, completed tick, pause/host state, and players. Also works with no match loaded. |
| `/diagnostics/snapshot?playerId=1` | Player economy, technology, orders, units, terrain, visibility, and map entities. |
| `/diagnostics/entities/{uuid}?playerId=1` | One entity visible from the selected perspective, with the snapshot tick and match ID. |

Omitting `playerId` selects the local player, or the computer player in the bot arena.
`perspective=player` is the default; `perspective=omniscient` includes hidden map entities for
developer analysis. Pass the summary's `matchId` with later queries to detect a replaced match.
JSON property names use camel case and enums use names; fixed-point values become decimal numbers.
`map.terrain` and `map.visibility` are flat integer arrays indexed by `y * widthInTiles + x`, with
legends included. Snapshots are captured between game updates and never retain live game entities.
Errors are JSON: `400` for invalid parameters, `404` for unknown endpoints, players, or invisible
entities, `405` for methods other than GET, `409` for a missing or replaced match, and `503` for a
stopped or overloaded capture service.

### Match recording

`GameHeadlessApp --record <dir>` and, in debug builds, `GameApp --testarena=bot --record=<dir>`
write a match as JSON files: setup, terrain with regions, time series, events, the bot's explained
decisions, snapshots, and the result. In the bot arena, `F9` writes an extra snapshot.
`--verify-determinism` replays a headless match and compares the state hashes, and `--resume-at <ticks>`
saves and loads it as a save game does, with new computer players. `--review <dir>`
checks the recording against the [review rules](../src/GameReviewLib/Triggers/) and
[thresholds](../src/GameReviewLib/ReviewThresholds.cs). Use `--matrix <plan.json>` to play,
record and review matches in parallel and compare them with a baseline.

## AI difficulty settings

The lobby exposes only the five difficulty levels: Minimal, Low, Normal, High and Extreme.
Each bot reads its own JSON file from `AiSettings` beside the executable. Source files are
`src/GameAi.AiBotArgon/AiSettings/argon.json`, `src/GameAi.AiBotHelium/AiSettings/helium.json`
and `src/GameAi.AiBotNeon/AiSettings/neon.json`; builds and publishes copy them automatically.
Settings are loaded once per process. Restart the application after editing a deployed file.
Missing files, missing levels and invalid values cause an explicit configuration error.

Each level defines `thinkMs` (simulation milliseconds between decisions), `commands` (maximum
commands per decision), `costPercent` (production price) and `timePercent` (production duration).
Intervals must be positive multiples of 50 ms; command counts and percentages must be positive.
100 percent means ordinary production, smaller percentages grant an advantage, and larger
percentages impose a handicap. All three bots ship with the same production factors for each
difficulty level. Human players always use 100 percent for both cost and duration.

Argon and Neon plan with the prices and durations they really have at their level. Helium's rules
do not read the factors.
Saved matches retain their production factors; decision settings are read from the running
process's configuration when bots are recreated.

Argon also defines `maxOilRoutes`, `maxUpgradeLevel`, `maxArmyUnits`, `maxTankersPerRoute`
and `earliestAttackMinutes`. These preserve the existing strategic handicaps. The upgrade
limit applies to strategic upgrades, not the camp standard's prerequisites. `999999` is an
ordinary large limit used for practically unlimited routes and tankers. Attack time is measured
in simulation minutes, with zero allowing immediate strategic attacks when other conditions permit.

## Combat balance

The armor of every unit and building and the damage every weapon deals to infantry, vehicles,
beasts, buildings and aircraft can be changed with `combat-balance.json` in the settings directory:
`~/.config/crush-conquer-and-exterminate/` on Linux (or `$XDG_CONFIG_HOME`),
`~/Library/Application Support/CrushConquerAndExterminate/` on macOS and
`%LOCALAPPDATA%\CrushConquerAndExterminate\` on Windows. Without this file, CCE uses its
built-in balance settings.

Generate an editable template with the current defaults.

```bash
dotnet run --project src/GameHeadlessApp -- --write-combat-balance combat-balance.json
```

Armor is given in 256ths (`64` reduces every hit by a quarter, `0`–`255`), damage per class from
`0` to `4000`. Omitted values keep their defaults, so the file can list only the entries
it changes. Names, `damageClass` and `usedBy` only help the reader; the damage class cannot
be changed. Definitions that are not in the template, such as campaign units, can be added by `id`.

```json
{
  "definitions": [ { "id": 148, "armor": 128 } ],
  "weapons": [ { "id": 4, "damage": { "building": 20 } } ]
}
```

Only the host of a match reads the file, in the local skirmish and in a network match alike. The
values travel to the clients with the start of the match and are stored in every saved game, so
all players always compute with the same numbers and a saved game keeps the values it was played
with. A broken file keeps the match from starting and the lobby shows the reason. Headless runs
select a file with `--combat-balance <file>`, and a matrix plan with `combatBalancePath` in its
rules.

## Game resources

- [assets/](../assets/) contains the files used to build the game. UI images live under
  `graphics/ui/`, the model catalog in `models.json`, and the 3D files under `models/`.
  The nine background tracks are in `music/`. The game uses project sound effects
  and German and English speech from `sounds/`. The German text catalog lives in
  `localization/de.json`. See the [audio production guide](../design/audio/README.md)
  for the voice scripts, synthesis tools and event IDs.
- [Command and pointer artwork](../scripts/graphics/README.md) explains how to rebuild
  the faction atlases and map cursors. Run `dotnet run --project scripts/maps` from the repository root
  to rebuild all 30 standalone arenas in `assets/maps/multiplayer/` from their layout code.
- [ParticleRenderer](../src/GameRenderLib/Render/ParticleRenderer.cs) draws impacts, fire,
  smoke and debris from simulation events. The graphics quality setting controls the
  particle count. The renderer creates its own masks at runtime.
- [design/](../design/) holds editable artwork, high-resolution masters, prompts, concepts
  and model references. These files stay out of release packages.
- [Content.mgcb](../src/GameApp/Content/Content.mgcb) maps the source images, fonts and
  songs to MonoGame content names. [GameApp.csproj](../src/GameApp/GameApp.csproj)
  copies the model catalog and GLBs to `Assets3D/` without changing their relative paths.

## Tests

The test suite is split by the xUnit `Category=LongRunning` trait. The fast suite is intended for
the normal edit-build-test cycle and excludes long AI simulations and the slower network-session
integration tests:

```sh
./scripts/test-fast.sh
```

Run the long suite before integrating larger simulation, AI, or networking changes:

```sh
./scripts/test-long.sh
```

Arguments supplied to either script are forwarded to `dotnet test`; for example,
`./scripts/test-fast.sh --no-restore`. A plain `dotnet test CrushConquerAndExterminate.slnx` still
runs both suites.
