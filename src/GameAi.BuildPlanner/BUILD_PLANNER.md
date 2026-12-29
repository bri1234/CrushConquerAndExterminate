# Build orders and planning

Use the **Planner** tab in [OptimizationApp](../GameAi.EconomyModel.OptimizationApp/Configuration/README.md)
to generate an opening offline. Choose a faction and scenario, adjust the priorities,
then choose **Save build order JSON...**. Load the result in **Simulation** to inspect the timeline.
In a match, Argon uses its own [opening rules](../GameAi.AiBotArgon/Managers/Opening/OpeningManager.cs).

## Search planner

[SearchPlanner](SearchPlanner/) simulates candidates across one or two scenarios.
Only the ratio of defense, attack and economy matters. Three zeros select pure economy.
Economy measures income excluding starting resources. Defense and attack count the cost
of completed towers and combat units, weighted by time remaining in the early window
(default 12 minutes). A tower completed halfway through counts at half cost.

The planner compares each score to the best candidate on that axis, favors the weakest
share relative to its priority and uses the sum of normalized scores to break ties.

```csharp
var planner = new BuildOrderPlanner(definitions, [scenario]);
BuildPlan plan = planner.Plan(new StrategyPriorities(defense: 0.5, attack: 0, economy: 1));
BuildOrderStrategy order = plan.Strategy;   // normalized, ready for BuildOrderInterpreter
```

## Fixed openings

[StrategyBuildOrderPresets](StrategyPlanner/StrategyBuildOrderPresets.cs) defines
`oil-expansion`, `research-economy`, `fortified-opening`, `infantry-rush`, `passive-income`
and `air-power`. Check `AvailablePresetIds` and `Unavailable` for technology, oil and
prerequisite constraints. Choose a preset by ID or sample uniformly from eligible presets.
The same seed, scenario and preset order reproduce the choice.

```csharp
var planner = new StrategyBuildOrderPlanner(definitions, scenario);
StrategyBuildPlan chosen = planner.Plan(StrategyBuildOrderPresets.FortifiedOpening);
StrategyBuildPlan random = planner.Plan(seed: 42);
BuildOrderStrategy order = chosen.Strategy;
```

## Build order JSON

```json
{
  "Schema": "build-order-2",
  "Credit": 500,
  "MaxOrdersPerProducer": 2,
  "Steps": [
    { "Build": "PowerStation", "UntilCount": 2 },
    { "WaitFor": "PreviousSteps" },
    { "Deploy": "OilExtractor" },
    { "Upgrade": "PowerStation", "ToLevel": 2 },
    { "Upgrade": "PowerStation", "ToLevel": 1, "Buildings": 2 },
    { "Produce": "Tanker", "UntilCount": 3 },
    { "SetCredit": -300 },
    { "SetOrderLimit": 1 }
  ],
  "Sustain": ["InfantryType1", "Tanker"]
}
```

- Use faction roles or definition IDs. The normalizer inserts prerequisites and removes satisfied steps.
- `UntilCount` and `ToLevel` are absolute targets. Omitting them advances one count or level.
  `Buildings` sets how many buildings must reach the upgrade level and defaults to one.
- Steps start in order. Independent production can overlap. `WaitFor` blocks until all earlier
  steps finish. The interpreter checks targets again after losses.
- `Credit` limits how far outstanding costs plus the next order can exceed resources.
  A negative value reserves funds. `MaxOrdersPerProducer` limits concurrent orders.
  `SetCredit` and `SetOrderLimit` change those limits for subsequent steps.
- `Deploy` uses an extractor vehicle and the nearest eligible oil source by trip time.
  The interpreter skips the step if no source is available.
- `Sustain` repeats unit production after every step has started. Replacing losses takes priority.
  Placement and tanker routing are handled separately.
