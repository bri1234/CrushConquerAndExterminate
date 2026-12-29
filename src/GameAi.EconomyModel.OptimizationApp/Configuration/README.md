# Economy optimization

Launch `dotnet run --project src/GameAi.EconomyModel.OptimizationApp` from the repository root.
In **Simulation**, select Mechanoids, the example scenario and the example build order.
Inspect the timeline before starting a search in **Optimization**.

## Configuration files

| Example | Required `Schema` | Purpose |
| --- | --- | --- |
| [Scenario](economy-scenario-variant1.json) | `economy-scenario-1` | Starting forces, resources, oil and tick limit |
| [Build order](economy-build-order-variant1.json) | `build-order-2` | Production, deployment and upgrades |
| [Objective](economy-objective.json) | `economy-objective-1` | Requirements and weighted scores |
| [Settings](optimization-settings.json) | `economy-optimization-settings-1` | Faction, file paths and search controls |
| [Test plan](opening-book/test-plan-pilot.json) | `economy-test-plan-1` | Batch of searches and result paths |

JSON keys and schemas are case-sensitive. Unknown fields fail validation. Product roles resolve
within the selected faction. Numeric definition IDs must match that faction. Paths are relative
to the settings or plan file. See [build orders and planning](../../GameAi.BuildPlanner/BUILD_PLANNER.md)
for step syntax, priorities and fixed openings.

## Run a search

1. Choose a faction, objective and scenario. An optional second scenario must start with the same
   buildings, levels, units and technology limit. Oil sources, resources and `MaximumTicks` may vary.
2. Select allowed production and upgrade tokens, a seed and search limits. Supply starting orders
   or begin with an empty order. **Save settings** stores these selections and references the inputs.
3. Compare requirement fulfillment first, then the weighted sum of objective terms. A deadline must
   fit every scenario. `Aggregate` supports `Mean`, `Min` and `MeanMinusStandardDeviation`.
4. Save the best order and report. Stopping a single search retains the best fully rated candidate
   if one exists. Its report sets `IsPartial` to `true`.

## Opening book

The [opening book](opening-book/) pairs near and far oil scenarios for each faction and starting
budget. Nine objectives combine three defense and three attack levels. Each maximizes income
after meeting its military deadlines. These openings are offline experiments.

Under **TEST PLAN**, load the [three-search pilot](opening-book/test-plan-pilot.json) and set
the search controls before selecting **Start Testplan**. Check feasibility and runtime before
running the [full plan](opening-book/test-plan.json) with 81 searches.

Each entry in `Tests` needs `Faction`, `ObjectiveFile`, `ScenarioFile` and a unique `BuildOrderFile`.
`SecondScenarioFile` and `ReportFile` are optional. The plan uses the current search controls
without starting orders. A failed search leaves the remaining tests scheduled. **Stop** discards
the active search. Restarting skips existing build order files, so use fresh result paths to repeat tests.
