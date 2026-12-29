using GameAi.BuildOrder;

namespace GameAi.EconomyModel;

/// <summary>
/// Runtime inputs of one build-strategy search. The application loads an objective file and supplies
/// search settings from its UI and separately selected scenarios. Every scenario is run unchanged until
/// its own time limit, where the objective rates it.
/// </summary>
public sealed record EconomySearchConfiguration
{
    /// <summary>Start situations over which a strategy is rated.</summary>
    public EconomyScenario[] Scenarios { get; init; } = [new()];

    /// <summary>Objective that defines what a good strategy is.</summary>
    public EconomyObjective Objective { get; init; } = new();

    /// <summary>Settings of the build-order search, or null when strategies are only rated.</summary>
    public BuildOrderSearchSettings? Search
    {
        get; init;
    }

    /// <summary>Checks the objective, every scenario with the objective's deadlines and the search settings.</summary>
    public void Validate(EconomyDefinitions definitions)
    {
        if (Scenarios.Length == 0)
        {
            throw new ArgumentException("A search needs at least one scenario.");
        }

        Objective.Validate(definitions);
        foreach (var scenario in Scenarios)
        {
            scenario.Validate(definitions);
            Objective.ValidateDeadlines(scenario);
        }
        if (Search is null)
        {
            return;
        }

        var (catalog, initial) = BuildOrderBase(definitions);
        Search.Resolve(catalog, initial);
    }

    /// <summary>Runs a strategy on every scenario with a fresh policy and rates the runs.</summary>
    public EconomyObjectiveScore Evaluate(EconomyDefinitions definitions, Func<IEconomyPolicy> createPolicy, CancellationToken cancellationToken = default)
    {
        var runs = Scenarios
            .Select(scenario => (scenario, new EconomySimulation(definitions, scenario, createPolicy()).Run(cancellationToken))).ToArray();
        return Objective.Score(runs, definitions);
    }

    /// <summary>
    /// Gets the catalog and initial state against which build orders are normalized. A build-order
    /// search normalizes each candidate once, so every scenario must have the same buildings, levels,
    /// units and technology limit.
    /// </summary>
    public (BuildOrderCatalog Catalog, BuildOrderInitialState Initial) BuildOrderBase(EconomyDefinitions definitions)
    {
        if (Scenarios.Length == 0)
        {
            throw new ArgumentException("A search needs at least one scenario.");
        }

        if (Scenarios.Any(scenario => !SameBase(scenario, Scenarios[0])))
        {
            throw new ArgumentException("A build-order search needs the same starting buildings, levels, units and technology limit in every scenario.");
        }

        return (BuildOrderEconomyPolicy.Catalog(definitions, Scenarios[0].MaximumTechnologyLevel), BuildOrderEconomyPolicy.InitialState(Scenarios[0]));
    }

    /// <summary>Whether two scenarios agree in everything that normalization reads; extractor sources do not matter.</summary>
    private static bool SameBase(EconomyScenario a, EconomyScenario b) =>
        a.MaximumTechnologyLevel == b.MaximumTechnologyLevel &&
        a.Buildings.Select(x => (x.DefinitionId, x.Level)).Order().SequenceEqual(b.Buildings.Select(x => (x.DefinitionId, x.Level)).Order()) &&
        a.Units.Where(u => u.Value > 0).Select(u => (u.Key, u.Value)).Order().SequenceEqual(b.Units.Where(u => u.Value > 0).Select(u => (u.Key, u.Value)).Order());
}
