# Dynamic strategy foundation

`StrategyManager` captures a detached `StrategyObservation`, asks `StrategyController`
to select a feasible `StrategyPlan`, and publishes it before economic execution.
`IStrategyPolicy` scores packages without access to commands or mutable game state.
The ordinary factory uses `NeuralStrategyPolicy`. `ReferenceStrategyPolicy` remains
an explicitly selected deterministic teacher for the same packages; a separate headless strategy trainer
collects demonstrations and measures externally fixed economic tasks.

## Contract and selection

A plan contains absolute unit/building/upgrade goals, bounded economic capacity,
an emergency reserve, visible expansion-source permissions and an explanation.
Packages share stable product/kind goal IDs across quantity and strategy changes.
Upgrade IDs also identify their building instance. Lost infrastructure produces
building-recovery goals; later technology requests bind to the replacement instance.
Queues cover outstanding quantities through the existing economy contract, and a
strategy change never cancels accepted production. Urgent deadlines retain their
original tick while the strategy continues. Thirty seconds after an unfulfilled deadline,
the goal can be retried with a fresh deadline; expired goals cannot stall production forever.

The seven alternatives are bootstrap, growth, production, mixed army, technology,
replacement and recovery. Catalog prerequisites and deployment paths must be
reachable within the match technology limit. The reference increases basic infantry
targets over elapsed time, opens parallel factories when funded queues justify them,
and considers mixed composition and technology after initial production.
It prioritizes lost infrastructure and recent own combat losses or local threats.
These rules are an initial baseline, not a demonstrated optimal game strategy.

Normal choices are evaluated every ten seconds and require thirty seconds of holding
the current feasible strategy plus a score improvement of at least ten. Emergencies
and unavailable continuation are evaluated immediately. Quantities, instance targets
and source permissions refresh on each bot decision, including during a hold.
The reference strategy checks sources within 24 tiles and excludes nearby threats.
The integrated prototype instead uses exploration permissions and reachable source
ranking, including remembered source identities beyond that radius. Neither path assumes
that an unseen area is safe.

`DemandManager.Publish` gives external callers ownership; automation respects even
an empty published demand. `ResumeAutomaticStrategy` restores automatic publishing
on the next decision. The fallback infantry demand is used only by hosts preparing
the demand manager without a strategy manager.

## Observation encoding

`neon-strategy-observation-1` contains 48 inputs, independent of economy model features.
Faction roles replace raw product IDs. Economic rates retain the shared observer's
inference limitations. Enemy strength approximates unit/tower counts, without armor,
weapon matchups, combat simulation or private enemy production information.

| Indices | Contents |
| --- | --- |
| 0–7 | Cash, income/spending/net rates, unpaid commitments, reserve, living/queued army. |
| 8–13 | Operational headquarters, station, extractor, infantry/vehicle factories, research. |
| 14–17 | Highest weapons, infantry-factory, vehicle-factory and station technology. |
| 18–23 | Active/free permitted sources, own remaining oil, estimated travel, tanker pressure. |
| 24–31 | Recent own losses, visible/remembered/local enemy strength, technology cap, income-chain state. |
| 32–38 | Elapsed match/strategy time, missing infrastructure, free cash, output rate, own kills/losses. |
| 39–45 | Previous active strategy, one input per strategy kind. |
| 46–47 | Pending building coverage and active upgrade-order count. |

Cash/oil values use logarithmic scaling; other quantities are bounded ratios. Net
income is signed. Contacts come exclusively from permitted observations, decay over
sixty seconds and are removed on witnessed destruction or disproven positions. Own
missing combat units exclude tankers and deployment transitions; the loss window is
thirty seconds. Unseen enemies, future losses, later demand phases and episode horizons
are absent. Each player owns its own trackers and controller state.

`neon-strategy-packages-2` defines the seven package kinds. Composition and mission
controllers extend their goals with supported counter vehicles, aircraft, anti-air,
repair bays, scouts and transports. General tower tactics remain outside this menu. New strategy training must
record both schemas and the faction catalog. Its reward must measure externally fixed
tasks and eventually game outcomes; fulfillment of self-selected demand alone would
reward requesting little or nothing.

## Current limits

Economic curricula use scripted demand; strategy curricula use those tasks only
for external assessment. Balanced teacher examples, decision traces, per-faction
screening and exact saved-model replay expose regressions, but do not measure
general combat strength.

The integrated bot supports bounded reinforcement, aircraft/anti-air/repair
composition, target-specific combat estimates and reachable tanker-route estimates.
Package contents, holds and candidate filtering still include hand-written
preferences. Scarcity robustness, modular designs and broad competitive coverage
remain open; see [evidence and limitations](../../../docs/neon/README.md).
The active economic model is the dynamic-demand repair of seed 2718.

## Learned package ranking

`StrategyCandidateEncoder` appends seven package indicators and 17 package measurements
to the 48 observation inputs, yielding 72 finite inputs in [-1, 1]. Measurements cover
emergency status, source/fleet/upgrade/producer/income ceilings, reserve, permitted
sources, unit/building/upgrade targets, urgency, deadline distance, role-specific unit
totals and uncovered units. Future assessment phases and episode length are absent.

`NeuralStrategyModel` uses a dense tanh hidden layer and one linear score. Width H
requires H × 74 parameters (2,368 at the default width 32). The immutable model copies
weights and supports concurrent inference. Its strict JSON records model, observation,
candidate-feature and package schemas. Historical artifacts may retain catalog provenance.
Unsupported schemas, dimensions and nonfinite/unbounded weights are rejected.
Catalog and compiled simulation fingerprints do not restrict inference.
It does not accept economy model files.

`NeuralStrategyPolicy` scales logits by 100, so the controller's ten-point switch margin
equals 0.1 logit. Validity filtering, hold periods, quantity refreshes and stable
deadlines remain in the controller. Any offered emergency package releases the ordinary hold;
their priority still has to be learned. No hidden reference decision alters neural
ranking. Hosts can inject the policy through `NeonPlayerAi` or `NeonCommander`:

```csharp
var strategy = new NeuralStrategyPolicy(NeuralStrategyModel.Load(strategyPath));
var bot = new NeonPlayerAi(setup, strategyPolicy: strategy);
```

The ordinary factory loads the six policies in `bundle-adaptive.json`. Direct constructor injection remains useful for explicit teachers and isolated tests. See the
[training commands](../../GameAi.EconomyModel.TrainingApp/README.md#strategy-network-training)
for imitation, real-game mutation, frozen economic weights and independent partitions.
