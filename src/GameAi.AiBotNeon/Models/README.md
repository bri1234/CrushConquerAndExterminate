# Neon models

The ordinary factory embeds and loads [bundle-adaptive.json](bundle-adaptive.json).
All six policies are required. The manifest pins normalized file checksums;
invalid or missing policies never silently select a reference fallback.

| Policy | Active file | Inputs / hidden / parameters | Training seed |
| --- | --- | --- | --- |
| Economy | `economy.json` | 69 / 64 / 4,544 | 2718 |
| Strategy | `strategy.json` | 72 / 32 / 2,368 | 1729 |
| Combat | `combat-adaptive.json` | 38 / 48 / 1,920 | 121315 |
| Composition | `composition-improved.json` | 74 / 32 / 2,432 | 91424 |
| Exploration | `exploration.json` | 20 / 32 / 704 | 5252 |
| Placement | `placement-adaptive.json` | 16 / 32 / 576 | 121626 |

Composition schema 2 includes support choices and visible capabilities.
Combat and placement schema 2 include observations for adaptive play.
See [Neon evaluation](../../../docs/neon/README.md) for coverage and limitations.

## Validation and persistence

The loader validates schemas, dimensions and finite bounded weights. Catalog and
compiled simulation fingerprints do not restrict inference. Simulation changes
require functional tests and evaluation matches, not automatic retraining or
fingerprint approval.

`NeonModelBundle.ComputeHash` computes SHA-256 over UTF-8 JSON after normalizing
CRLF to LF; all other bytes remain significant. Loader and training bundle writers
share it. External manifests using old raw-CRLF hashes must be regenerated.
Save-state bundle identity must match; pre-normalization identities are not migrated.
Brain-state schema is documented in the [bot README](../README.md).

Weights are immutable and can be shared. Online outcome memory is separate,
per-player state; it does not mutate these model arrays.

## Larger training checkpoints

[wide/bundle.json](wide/bundle.json) loads six expanded models through `NeonModelBundle.Load`.
Use it explicitly for experiments. The ordinary factory still loads `bundle-adaptive.json`.
The original neurons keep their order and output weights. New neurons have independent
seeded inputs and zero output weights. They can learn on subsequent gradient updates.
The [separate initial value model](wide/value-initial.json) belongs to the training app.
It starts at 0.5 for all states and has no influence on play.

See [training commands](../../../docs/neon/README.md#training-commands)
for the workflow and [training app](../../GameAi.EconomyModel.TrainingApp/README.md)
for evaluation requirements.

## Explicit comparison models

`bundle-improved.json`, `bundle-nn8.json` and the earlier partial bundles remain
available for explicit evaluations. The old combat and placement schemas score their
original input prefixes. Composition schema-1 models can be expanded with zero new
input weights for training. Ordinary play always uses the complete adaptive bundle.
