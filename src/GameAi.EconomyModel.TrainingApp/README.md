# Training and evaluating Neon

Run commands from the repository root in a POSIX shell. Use a new or empty output directory
for each run. Training leaves the [embedded models](../GameAi.AiBotNeon/Models/README.md) unchanged.
For benchmarks, data collection and league comparisons, see [Neon commands](../../docs/neon/README.md#training-commands).

## Economy simulator

Use the [economy model](../GameAi.EconomyModel/README.md) to compare policies quickly.
Train with [default.json](Configuration/default.json), then reload the saved weights for evaluation.

```sh
dotnet run --project src/GameAi.EconomyModel.TrainingApp -c Release -- train \
  --config src/GameAi.EconomyModel.TrainingApp/Configuration/default.json \
  --output training-runs/neural-pilot

dotnet run --project src/GameAi.EconomyModel.TrainingApp -c Release -- evaluate \
  --config training-runs/neural-pilot/configuration.json \
  --model training-runs/neural-pilot/model.json \
  --output training-runs/neural-pilot-evaluation
```

`configuration.json` and `episodes.json` capture the inputs. Compare the imitation checkpoint
(`imitation.json`) with `model.json` using the per-episode results in `report.json`.
`training.json` records losses and generation scores. Ctrl+C preserves the last complete checkpoint.

## Headless economy

Use [headless.json](Configuration/headless.json) for actual game ticks, including construction,
oil transport and recovery after losses. Check completed goals and delivered income against
the same demands and baseline. An accepted command can still fail in the game.

```sh
dotnet run --project src/GameAi.EconomyModel.TrainingApp -c Release -- headless-train \
  --baseline src/GameAi.AiBotNeon/Models/economy.json \
  --output training-runs/headless-economy

dotnet run --project src/GameAi.EconomyModel.TrainingApp -c Release -- headless-evaluate \
  --config training-runs/headless-economy/configuration.json \
  --model training-runs/headless-economy/model.json \
  --output training-runs/headless-economy-evaluation
```

## Strategy network training

The strategy network ranks permitted targets while the economic model stays frozen.
Keep the saved economic weights with the strategy checkpoint for replay.

```sh
dotnet run --project src/GameAi.EconomyModel.TrainingApp -c Release -- strategy-train \
  --output training-runs/neon-strategy

dotnet run --project src/GameAi.EconomyModel.TrainingApp -c Release -- strategy-evaluate \
  --config training-runs/neon-strategy/configuration.json \
  --model training-runs/neon-strategy/model.json \
  --economy-model training-runs/neon-strategy/frozen-economy.json \
  --output training-runs/neon-strategy-reloaded
```

[Strategy settings](Configuration/strategy.json) control the fitting budget. Check `budget.json`
for actual usage. Compare decision and state hashes after reloading the frozen runtime and weights.

## Other policies

For `combat`, `composition`, `exploration` and `placement`, substitute the policy name below.
Use the matching [configuration](Configuration/) and a compatible input bundle.

```text
POLICY-train --config FILE --bundle FILE --output DIR
POLICY-evaluate --config FILE --bundle FILE --model FILE --output DIR --split development
```

`full-game-train` uses [full-game.json](Configuration/full-game.json) and a complete six-policy
bundle. It varies one policy at a time. Use `full-game-evaluate --config FILE --bundle FILE
--output DIR --split validation` to compare bundles.

## Evaluation and release

- Register scenarios, seeds and limits before training. Fit on training cases, select on validation
  and reserve fresh final cases for the frozen selection. Keep hidden state out of policy inputs.
- Use `release-development` to test embedded defaults and `release-diagnose SEED` to record a failure.
  Run `release-profile` separately to measure latency and allocations.
- Run `release-evaluate` twice with the same build and different output directories to verify
  deterministic replay. Each release command takes `--output DIR`.
- Record failed checks as well as successful runs. See [evaluation limits](../../docs/neon/README.md)
  before drawing conclusions about playing strength.
