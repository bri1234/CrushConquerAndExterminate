using GameAi.BuildOrder;

namespace GameAi.EconomyModel;

/// <summary>
/// Executes a build order in the economy model. The order is normalized against the scenario's
/// catalog, technology limit and initial state at the first decision. One instance belongs to one run.
/// </summary>
public sealed class BuildOrderEconomyPolicy(BuildOrderStrategy strategy) : IEconomyPolicy
{
    private BuildOrderInterpreter? _interpreter;

    /// <summary>Gets the normalized build order once the run has started.</summary>
    public BuildOrderStrategy? Normalized
    {
        get; private set;
    }

    /// <summary>
    /// The interpreter reads counts, levels, free sources, and resources minus outstanding costs, and records a
    /// step's start or completion only when its state changes, so decisions without a change can be skipped.
    /// </summary>
    public bool DecidesOnChangesOnly => true;

    /// <summary>Gets the first decision tick of start and completion of each step.</summary>
    public IReadOnlyList<BuildStepProgress> Progress => _interpreter?.Progress ?? [];

    /// <inheritdoc/>
    public IEnumerable<EconomyAction> Decide(EconomyObservation state, EconomyDefinitions definitions, EconomyScenario scenario)
    {
        if (_interpreter is null)
        {
            var catalog = Catalog(definitions, scenario.MaximumTechnologyLevel);
            Normalized = BuildOrderNormalizer.Normalize(strategy, catalog, InitialState(scenario));
            _interpreter = new(Normalized, catalog);
        }
        return _interpreter.Decide(Observe(state)).Select(Translate);
    }

    /// <summary>Describes the model's products, upgrade prices and roles for the interpreter.</summary>
    public static BuildOrderCatalog Catalog(EconomyDefinitions definitions, int technologyLimit) => new(
        definitions.Products.Values.Select(p => new BuildOrderProduct(p.Id, p.Cost, p.ProducerId, p.RequiredLevel, p.IsBuilding,
            p.MaximumCount, p.GrantedUnitId, p.Upgradeable, p.IsResearch, p.RequiredWeaponsDefinitionId, p.RequiredWeaponsLevel,
            p.DeploymentTarget, p.IsExtractor)),
        definitions.Upgrades.Select(u => u.Cost), technologyLimit, definitions.Roles);

    /// <summary>Takes the scenario's initial buildings and units; their identifiers do not matter for normalization.</summary>
    public static BuildOrderInitialState InitialState(EconomyScenario scenario) => new(
        scenario.Buildings.Select((b, i) => new BuildOrderBuilding(i + 1, b.DefinitionId, b.Level)).ToArray(), scenario.Units);

    /// <summary>Translates the model observation; deployments are the orders without producer.</summary>
    private static BuildOrderObservation Observe(EconomyObservation state) => new(state.Tick, state.Resources,
        state.Buildings.Select(b => new BuildOrderBuilding(b.Id, b.DefinitionId, b.Level)).ToArray(),
        state.Units.ToDictionary(u => u.Key, u => u.Value.Available),
        state.Orders.Select(o => new BuildOrderProductionOrder(o.ProducerId, o.ProductId, o.RemainingCount, o.RemainingCost,
            o.UpgradeTargetId, o.Paused, Deploying: o.ProducerId == 0)).ToArray(),
        state.Sources.Select(s => new BuildOrderSource(s.Id, s.Oil, s.TravelTicks, s.ExtractorId != 0, s.Deploying)).ToArray());

    /// <summary>Translates one interpreter command into a model action.</summary>
    private static EconomyAction Translate(BuildOrderAction action) => action.Kind switch
    {
        BuildOrderActionKind.Produce => new(EconomyActionKind.Produce, action.ProductId, action.ProducerId),
        BuildOrderActionKind.Upgrade => new(EconomyActionKind.Upgrade, ProducerId: action.ProducerId, TargetId: action.TargetId),
        _ => new(EconomyActionKind.Deploy, action.ProductId, SourceId: action.SourceId),
    };
}
