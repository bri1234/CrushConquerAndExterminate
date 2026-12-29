using GameAi.BuildOrder;
using GameAi.EconomyModel;

namespace GameAi.BuildPlanner;

/// <summary>
/// Simulates a build order in every scenario and measures the three axes, averaged over the scenarios:
/// the resource income until the end of the scenario, and the cost of the towers and of the combat
/// units, each completion weighted by how early it lies before the early horizon.
/// </summary>
internal sealed class PlanAssessment
{
    private readonly EconomyDefinitions _definitions;
    private readonly IReadOnlyList<EconomyScenario> _scenarios;
    private readonly int _horizon;
    private readonly HashSet<int> _towers;

    /// <summary>Creates the assessment of one planning problem.</summary>
    public PlanAssessment(EconomyDefinitions definitions, IReadOnlyList<EconomyScenario> scenarios, int earlyHorizonTicks)
    {
        if (earlyHorizonTicks <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(earlyHorizonTicks), "The early horizon must be positive.");
        }

        _definitions = definitions;
        _scenarios = scenarios;
        _horizon = earlyHorizonTicks;
        _towers = new[] { BuildOrderRoles.TowerLevel1, BuildOrderRoles.TowerLevel2, BuildOrderRoles.TowerLevel3, BuildOrderRoles.TowerLevel4 }
            .Select(role => definitions.Resolve(role)?.Id ?? 0).Where(id => id != 0).ToHashSet();
    }

    /// <summary>Simulates a build order in every scenario and returns the mean axes.</summary>
    public PlanAxes Assess(BuildOrderStrategy strategy, CancellationToken cancellationToken = default)
    {
        double economy = 0, defense = 0, attack = 0;
        foreach (var scenario in _scenarios)
        {
            var result = new EconomySimulation(_definitions, scenario, new BuildOrderEconomyPolicy(strategy)).Run(cancellationToken);
            var axes = Measure(result);
            economy += axes.Economy;
            defense += axes.Defense;
            attack += axes.Attack;
        }

        return new(economy / _scenarios.Count, defense / _scenarios.Count, attack / _scenarios.Count);
    }

    /// <summary>Measures the axes of one finished run.</summary>
    public PlanAxes Measure(EconomyResult result)
    {
        double defense = 0, attack = 0;
        foreach (var completion in result.Completions)
        {
            var product = _definitions.Products[completion.ProductId];
            double weight = Math.Max(0, _horizon - completion.Tick) / (double)_horizon;
            if (completion.BuildingId is not null && _towers.Contains(product.Id))
            {
                defense += product.Cost * weight;
            }
            else if (!product.IsBuilding && !product.IsTanker && product.DeploymentTarget == 0)
            {
                attack += product.Cost * weight;
            }
        }

        return new(result.TotalIncome, defense, attack);
    }
}
