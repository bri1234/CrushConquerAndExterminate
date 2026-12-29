# Neon evaluation and limitations

See the [runtime guide](../../src/GameAi.AiBotNeon/README.md), [air missions](air-missions.md),
[strategy contract](../../src/GameAi.AiBotNeon/Strategy/README.md) and
[model inventory](../../src/GameAi.AiBotNeon/Models/README.md) for implementation details.

## Current scope and open work

The active bundle covers strategy, economy, exploration, combat, composition and
placement. Check changes in complete matches as well as focused scenarios.

- On islands and maps with barriers, watch for idle reserves, lost scouts and
  transport missions that never reach enemy structures.
- Measure oil deliveries, expansion and rebuilding after a source runs dry.
  Verify that a plan still works when funds are scarce.
- Look for blocked ground routes and late inactivity after losing the main group.
  Inspect recorded commands and damage events alongside automated review findings.
- Evaluate team games, modular designs, unfamiliar terrain and each difficulty
  separately before drawing conclusions about competitive strength.

## Training lessons to retain

Separate training, validation and final test cases. Keep seeds and starting
positions paired when comparing two policies. Reserve fresh cases for final
assessment. Report timeouts and failed cases alongside wins and losses.

Check that training actually changes decisions. Measure ranking margins and
verify the effects of orders in play. Compare against the active bundle before
promoting a candidate. Keep the current bundle available for rollback.

## Training commands

Run from the repository root in PowerShell. Use a fresh directory under
`training-runs/` for each candidate. The [training app guide](../../src/GameAi.EconomyModel.TrainingApp/README.md)
covers configuration, validation and model loading.

```powershell
$project = 'src/GameAi.EconomyModel.TrainingApp'
dotnet build $project -c Release
$app = "$project/bin/Release/net10.0/GameAi.EconomyModel.TrainingApp.dll"
$run = 'training-runs/neon-generation-01'
dotnet $app neon-benchmark --output "$run/bench"
dotnet $app neon-collect --seconds 360 --output "$run/data"
dotnet $app neon-value --data "$run/data" --output "$run/value"
dotnet $app neon-continue --data "$run/data" --value "$run/value/value.json" --output "$run/combat" --seconds 180
dotnet $app neon-objectives --value "$run/value/value.json" --output "$run/objectives" --seconds 240
dotnet $app neon-league --mode screen --bundle "$run/combat/bundle.json" --output "$run/screen"
dotnet $app neon-report --data "$run/screen" --output "$run/report"
dotnet $app neon-league --mode explore --bundle "$run/combat/bundle.json" --output "$run/explore"
dotnet $app neon-report --data "$run/explore" --output "$run/variation"
```

## Comparing matches

Keep the output of the comparison scripts under the ignored `artifacts/` directory.
Recordings and run plans can include local paths. By default, `compare-neon-helium.py`
writes to `artifacts/neon-helium/`. Run `analyze-neon-extended.py` on a completed
extended series to generate the baseline. For a separate run, pass its
`matches.json` to `compare-neon-fixes.py analyze --baseline`.
