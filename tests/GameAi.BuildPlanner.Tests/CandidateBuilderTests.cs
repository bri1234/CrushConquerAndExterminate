using GameAi.BuildOrder;
using Xunit;

namespace GameAi.BuildPlanner.Tests;

/// <summary>Checks how candidates become build orders with explicit targets.</summary>
public sealed class CandidateBuilderTests
{
    private static readonly CandidateBuilder Builder = CreateBuilder();

    /// <summary>
    /// An attack package of 1000 resources adds four Mechanoids infantry at 250 each on top of the two
    /// starting infantry, instead of counting the starting infantry towards the package.
    /// </summary>
    [Fact]
    public void AttackTargetsCountTheStartingInfantry()
    {
        int cost = PlannerScenario.Definitions.Products[PlannerScenario.Infantry].Cost;
        var steps = Builder.BuildRaw(new PlanCandidate(AttackValueLevel: 2)).Steps;
        var infantry = Assert.Single(steps, s => s.Kind == BuildStepKind.Unit && s.Value == PlannerScenario.Infantry);
        Assert.Equal(PlannerScenario.StartingInfantry + 1000 / cost, infantry.TargetCount);
    }

    /// <summary>
    /// A package never starts before the first power station, and the normalizer adds the weapons
    /// building and its upgrade in front of the towers.
    /// </summary>
    [Fact]
    public void TowersStartAfterTheFirstPowerStationWithTheirPrerequisites()
    {
        var steps = Builder.Build(new PlanCandidate(TowerCount: 2, TowerPosition: 0)).Steps;
        Assert.Equal(steps, Builder.Build(new PlanCandidate(TowerCount: 2, TowerPosition: 1)).Steps);
        Assert.Equal(new BuildStep(BuildStepKind.Building, Role(BuildOrderRoles.PowerStation), 1), steps[0]);
        int weapons = steps.ToList().FindIndex(s => s.Value == Role(BuildOrderRoles.WeaponsBuilding));
        int tower = steps.ToList().FindIndex(s => s.Value == Role(BuildOrderRoles.TowerLevel1));
        int secondStation = steps.ToList().FindIndex(s => s.Value == Role(BuildOrderRoles.PowerStation) && s.TargetCount == 2);
        Assert.True(weapons > 0 && weapons < tower && tower < secondStation);
        Assert.Equal([1, 2], steps.Where(s => s.Value == Role(BuildOrderRoles.TowerLevel1)).Select(s => s.TargetCount));
    }

    /// <summary>
    /// Tankers of the third extractor come on top of the tankers granted by the four power stations,
    /// and extractors on top of the starting extractor.
    /// </summary>
    [Fact]
    public void TankerAndExtractorTargetsCountGrantedAndStartingCopies()
    {
        var steps = Builder.BuildRaw(new PlanCandidate(ThirdExtractor: ThirdExtractorTiming.Late)).Steps;
        Assert.Equal([5, 6], steps.Where(s => s.Value == Role(BuildOrderRoles.Tanker)).Select(s => s.TargetCount));
        Assert.Equal([2, 3], steps.Where(s => s.Kind == BuildStepKind.Extractor).Select(s => s.TargetCount));
    }

    /// <summary>The number of attack factories is absolute, so an existing factory counts towards it.</summary>
    [Fact]
    public void AttackFactoriesAreAbsoluteCounts()
    {
        var steps = Builder.BuildRaw(new PlanCandidate(AttackValueLevel: 2, AttackFactories: 2)).Steps;
        Assert.Equal([1, 2], steps.Where(s => s.Value == Role(BuildOrderRoles.InfantryFactory)).Select(s => s.TargetCount));
    }

    /// <summary>The attack position counts the towers, so the attack package can start between two towers.</summary>
    [Fact]
    public void AttackCanStartBetweenTowers()
    {
        var steps = Builder.BuildRaw(new PlanCandidate(TowerCount: 2, TowerPosition: 1, AttackValueLevel: 2, AttackPosition: 2)).Steps;
        Assert.Equal([BuildOrderRoles.PowerStation, BuildOrderRoles.TowerLevel1, BuildOrderRoles.InfantryFactory, BuildOrderRoles.InfantryType1,
            BuildOrderRoles.TowerLevel1], steps.Take(5).Select(s => PlannerScenario.Definitions.Roles.First(r => r.Value == s.Value).Key));
    }

    /// <summary>Resolves a role of the Mechanoids catalog.</summary>
    private static int Role(string role) => PlannerScenario.Definitions.Roles[role];

    /// <summary>Creates a builder for the test scenario with the default options.</summary>
    private static CandidateBuilder CreateBuilder()
    {
        var (catalog, initial) = PlannerScenario.Base();
        return new CandidateBuilder(catalog, initial, new BuildPlannerOptions());
    }
}
