# Economy decisions

The [decision contracts](Contracts/Decisions/) let rule-based and learned policies use the same
observations. The bot supplies desired totals (`EconomyDemand`) and limits (`EconomyConstraints`).
The host adds visible state, definitions, pending work and feedback to `EconomyDecisionContext`.
The policy returns an `EconomyDecision`. An empty decision means wait.

Keep one policy per player and episode. Share only immutable weights and pure definitions.
Keep IDs stable within an episode. Retransmit pending intents with the same ID and payload.
Use a new ID to retry a rejection. An empty set of permitted sources blocks new oil deployments.

## Simulated episodes

Use one [training environment](Training/) per worker. The caller supplies scenarios and seeds.
The [reference policy](Policies/) attempts one action per decision. It prioritizes urgent goals,
then oil infrastructure, normal goals and power upgrades. Compare policies at the same interval.

```csharp
IEconomyDecisionPolicy policy = new ReferenceEconomyPolicy(new()
{
    MaximumActiveSources = 1,
    TankersPerSource = 2,
    EconomicUpgradeLevel = 1,
});
var environment = new EconomyTrainingEnvironment(definitions);
var transition = environment.Reset(scenario, demand, constraints, objective);

while (!transition.IsTruncated)
{
    transition = environment.Step(policy.Decide(transition.Context), cancellationToken);
}

EconomyResult result = transition.Result!;
EconomyObjectiveScore? score = transition.Score;
```

Fulfillment averages the completed fraction of each goal, capped at one. Empty demand scores one.
Queued work contributes nothing. Step reward measures the change under the same demand.
An optional end-of-episode objective scores income, completion times and penalties separately.

The simulator covers production, upgrades, deployment and approximate oil transport.
Validate placement, pathfinding, losses and combat in actual game ticks.

## Live matches

Create one [adapter](../GameAi.EconomyModel.Game/) per player and give it exclusive control
of its spending budget. Resolve entity IDs through `adapter.Observations.Identify`.
Capture observations and execute commands within the same synchronous decision.

```csharp
var adapter = new GameEconomyAdapter(playerId, definitions);
var policy = new NeuralEconomyPolicy(model);

// Inside one synchronous Think call:
var context = adapter.Capture(world, demand, constraints, decisionIntervalTicks);
var candidates = adapter.Candidates(world, context);
var decision = policy.Decide(context, candidates);
var feedback = adapter.Execute(world, commands, context, decision);
```

The adapter checks visible sources, technology, queues, sites and reachability. It accepts at
most one new economic intent per decision tick. Include commitments from other managers before
capture. Accepted submissions reserve funds until the adapter observes their effects.

Use the [training app](../GameAi.EconomyModel.TrainingApp/README.md) to compare saved weights
in simulated episodes and headless matches. For scripted openings see [build orders](../GameAi.BuildPlanner/BUILD_PLANNER.md).
