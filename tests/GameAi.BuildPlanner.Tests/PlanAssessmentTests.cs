using GameAi.BuildOrder;
using GameAi.EconomyModel;
using Xunit;

namespace GameAi.BuildPlanner.Tests;

/// <summary>Checks the three axes measured from a finished run.</summary>
public sealed class PlanAssessmentTests
{
    /// <summary>
    /// Income is tanker plus passive income. Towers and combat units count with their cost times the
    /// share of the early horizon left at completion; tankers and later completions count nothing.
    /// </summary>
    [Fact]
    public void MeasuresIncomeAndEarlyTowersAndUnits()
    {
        var definitions = PlannerScenario.Definitions;
        int tower = definitions.Roles[BuildOrderRoles.TowerLevel1];
        int tanker = definitions.Roles[BuildOrderRoles.Tanker];
        int highYield = definitions.Roles[BuildOrderRoles.HighYieldBuilding];
        var assessment = new PlanAssessment(definitions, [PlannerScenario.Create()], 14400);
        var result = new EconomyResult(24000, 0, 7000, 3000, [], new Dictionary<int, EconomyUnitCount>(), [], [], 0, 0, 0,
        [
            new(7200, 1, tower, 10),
            new(3600, 2, highYield, 11),
            new(0, 3, PlannerScenario.Infantry, null),
            new(20000, 4, PlannerScenario.Infantry, null),
            new(100, 5, tanker, null),
        ], [], []);

        var axes = assessment.Measure(result);

        Assert.Equal(10000, axes.Economy);
        Assert.Equal(definitions.Products[tower].Cost * 0.5, axes.Defense, 9);
        Assert.Equal(definitions.Products[PlannerScenario.Infantry].Cost, axes.Attack, 9);
    }
}
