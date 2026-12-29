using GameAi.AiBotNeon.Managers.Demand;
using GameAi.AiBotNeon.Strategy;
using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameCoreLib.SpriteFiles;
using Xunit;
using static GameAi.AiBotNeon.Tests.StrategyTestState;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Verifies bounded strategy targets, teacher decisions and switching behavior across factions.</summary>
public sealed class StrategyControllerTests
{
    /// <summary>All packages produce catalog-valid demand and bounded features for each faction.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void PackagesAndFeaturesAreValidForEveryFaction(GameSpriteFaction faction)
    {
        var definitions = Definitions(faction);
        var observation = Create(definitions, income: 20, resources: 12000, army: 32) with
        {
            RecentUnitLosses = 2,
            MissingEstablishedBuildings = [definitions.Roles[BuildOrderRoles.WeaponsBuilding]],
        };
        var candidates = StrategyCandidates.Create(observation, definitions);
        Assert.Equal(7, candidates.Count);
        foreach (var candidate in candidates)
        {
            var context = new EconomyDecisionContext(observation.Economy, definitions, new(5, 40, 1),
                candidate.Demand, new(candidate.ResourceReserve, []));
            Assert.NotEmpty(context.Demand.Goals);
            Assert.InRange(candidate.Demand.Capacity.MaximumActiveSources, 0, 2);
            Assert.InRange(candidate.Demand.Capacity.TankersPerSource, 0, 3);
            Assert.All(candidate.Demand.Goals.OfType<EconomyUnitGoal>(), goal => Assert.InRange(goal.Count, 1, 120));
        }
        float[] features = StrategyFeatureEncoder.Encode(observation, definitions);
        Assert.Equal(StrategyFeatureEncoder.Count, features.Length);
        Assert.All(features, feature => Assert.True(float.IsFinite(feature) && feature is >= -1 and <= 1));
    }

    /// <summary>Technology limits and unavailable oil remove unsupported requests without inventing sources.</summary>
    [Fact]
    public void LowTechnologyAndNoOilRestrictInvestmentAndGoals()
    {
        var definitions = Definitions();
        var observation = Create(definitions, income: 20, resources: 12000, army: 32) with
        {
            MaximumTechnologyLevel = 0,
            Sources = [],
            WasEconomyEstablished = false,
        };
        var candidates = StrategyCandidates.Create(observation, definitions);
        Assert.DoesNotContain(candidates, candidate => candidate.Kind == StrategyKind.Technology);
        Assert.All(candidates, candidate =>
        {
            Assert.False(candidate.Demand.Capacity.AllowsInvestment);
            Assert.Empty(candidate.AllowedExpansionSourceIds);
            Assert.DoesNotContain(candidate.Demand.Goals.OfType<EconomyUnitGoal>(), goal =>
                definitions.Products[goal.ProductId].RequiredLevel > 0);
        });
    }

    /// <summary>An income bottleneck receives a growth plan even after its temporary infantry target is met.</summary>
    [Fact]
    public void LowIncomeKeepsUsefulInvestmentAvailable()
    {
        var definitions = Definitions();
        var observation = Create(definitions);
        StrategyPlan plan = new StrategyController().Decide(observation, definitions);
        Assert.Equal(StrategyKind.Growth, plan.Kind);
        Assert.True(plan.Demand.Capacity.DesiredIncomePerSecond > observation.Economy.Metrics.IncomePerSecond);
        Assert.Equal(3, plan.Demand.Capacity.TankersPerSource);
        Assert.Equal(0, plan.ResourceReserve);
    }

    /// <summary>Accepted queues cover targets instead of being ordered again after strategy changes.</summary>
    [Fact]
    public void QueuedInfantryAlreadyCoversPublishedTotal()
    {
        var definitions = Definitions();
        var observation = Create(definitions, income: 20, resources: 1500, army: 2);
        int infantry = definitions.Roles[BuildOrderRoles.InfantryType1];
        var factory = observation.Economy.Buildings.Single(building => building.DefinitionId == definitions.Roles[BuildOrderRoles.InfantryFactory]);
        observation = observation with
        {
            Economy = observation.Economy with { Orders = [new(40, factory.Id, infantry, 10, definitions.Products[infantry].Cost, 0, null, false)] },
        };
        var plan = StrategyCandidates.Create(observation, definitions).Single(candidate => candidate.Kind == StrategyKind.Bootstrap);
        var context = new EconomyDecisionContext(observation.Economy, definitions, new(5, 40, 1), plan.Demand, new(0, []));
        var goal = plan.Demand.Goals.OfType<EconomyUnitGoal>().Single();
        Assert.Equal(0, context.GetProgress(goal.Id).Uncovered);
        Assert.False(context.GetProgress(goal.Id).IsComplete);
    }

    /// <summary>A busy producer with sufficient income receives an explicit parallel-production goal.</summary>
    [Fact]
    public void ProductionBottleneckRequestsASecondFactory()
    {
        var definitions = Definitions();
        var observation = Create(definitions, income: 20, resources: 1500, army: 2);
        int infantry = definitions.Roles[BuildOrderRoles.InfantryType1];
        int factory = definitions.Roles[BuildOrderRoles.InfantryFactory];
        observation = observation with
        {
            Economy = observation.Economy with { Orders = [new(40, 4, infantry, 10, definitions.Products[infantry].Cost, 0, null, false)] },
        };
        var plan = new StrategyController().Decide(observation, definitions);
        Assert.Equal(StrategyKind.Production, plan.Kind);
        Assert.Contains(plan.Demand.Goals.OfType<EconomyBuildingGoal>(), goal => goal.ProductId == factory && goal.Count == 2);
    }

    /// <summary>A force without any producer or deployment vehicle cannot request unreachable rebuilding.</summary>
    [Fact]
    public void NoProductionCapabilityDoesNotInventReachableGoals()
    {
        var definitions = Definitions();
        var observation = Create(definitions) with
        {
            PresentBuildings = new Dictionary<int, int>(),
            ExpectedBuildings = new Dictionary<int, int>(),
            Sources = [],
            WasEconomyEstablished = false,
        };
        observation = observation with { Economy = observation.Economy with { Buildings = [] } };
        var plan = new StrategyController().Decide(observation, definitions);
        Assert.Empty(plan.Demand.Goals);
        Assert.False(plan.Demand.Capacity.AllowsInvestment);
        Assert.Equal(0, plan.ResourceReserve);
    }

    /// <summary>Missing unreachable research excludes upgrades and unit roles requiring a producer upgrade.</summary>
    [Fact]
    public void UnreachableResearchExcludesDependentTechnology()
    {
        var original = Definitions();
        int research = original.Roles[BuildOrderRoles.ResearchBuilding];
        var definitions = new EconomyDefinitions(original.Products.Values.Select(product =>
            product.Id == research ? product with { RequiredLevel = 6 } : product), original.Upgrades,
            original.TicksPerSecond, original.StepsPerSecond, original.ResourceScale, original.TankCapacity,
            original.MaximumQueueCount, original.Identity, original.Rules, original.Roles);
        var observation = Create(definitions, income: 20, resources: 12000, army: 32);
        var candidates = StrategyCandidates.Create(observation, definitions);
        Assert.DoesNotContain(candidates, candidate => candidate.Kind == StrategyKind.Technology);
        Assert.All(candidates, candidate => Assert.DoesNotContain(candidate.Demand.Goals.OfType<EconomyUnitGoal>(), goal =>
            definitions.Products[goal.ProductId].RequiredLevel > 0));
    }

    /// <summary>Routine changes wait for the hold period; local pressure bypasses it.</summary>
    [Fact]
    public void HoldPeriodPreventsOscillationButAllowsEmergency()
    {
        var definitions = Definitions();
        var controller = new StrategyController();
        var growth = Create(definitions);
        Assert.Equal(StrategyKind.Growth, controller.Decide(growth, definitions).Kind);

        var rich = Create(definitions, income: 30, resources: 8000, army: 32);
        Assert.Equal(StrategyKind.Growth, controller.Decide(At(rich, definitions, 10), definitions).Kind);
        Assert.Equal(StrategyKind.Technology, controller.Decide(At(rich, definitions, 30), definitions).Kind);

        var threatened = At(rich, definitions, 31) with { NearbyThreatStrength = 4 };
        var replacement = controller.Decide(threatened, definitions);
        Assert.Equal(StrategyKind.Replacement, replacement.Kind);
        Assert.Equal(0, replacement.ResourceReserve);
        Assert.Contains(replacement.Demand.Goals, goal => goal.Priority == EconomyGoalPriority.Urgent);
    }

    /// <summary>A small preference change cannot flip a still-feasible strategy after the hold period.</summary>
    [Fact]
    public void HysteresisRejectsSmallRoutinePreferenceChanges()
    {
        var definitions = Definitions();
        var controller = new StrategyController();
        var observation = Create(definitions, income: 20, resources: 8000, army: 32);
        Assert.Equal(StrategyKind.Technology, controller.Decide(observation, definitions).Kind);
        int infantry = definitions.Roles[BuildOrderRoles.InfantryType1];
        var busy = At(observation, definitions, 60);
        busy = busy with
        {
            Economy = busy.Economy with { Orders = [new(40, 4, infantry, 8, definitions.Products[infantry].Cost, 0, null, false)] },
        };
        Assert.Equal(StrategyKind.Technology, controller.Decide(busy, definitions).Kind);
        Assert.Equal(0, controller.SwitchCount);
    }

    /// <summary>Goal identities survive amount changes and urgent deadlines never slide with each observation.</summary>
    [Fact]
    public void StableGoalsAndDeadlinesSurviveRepeatedDecisions()
    {
        var definitions = Definitions();
        var controller = new StrategyController();
        var observation = Create(definitions) with { RecentUnitLosses = 3 };
        var first = controller.Decide(observation, definitions);
        var second = controller.Decide(At(observation, definitions, 60), definitions);
        var old = first.Demand.Goals.OfType<EconomyUnitGoal>().Single();
        var updated = second.Demand.Goals.OfType<EconomyUnitGoal>().Single();
        Assert.Equal(old.Id, updated.Id);
        Assert.True(updated.Count > old.Count);
        Assert.Equal(old.DeadlineTick, updated.DeadlineTick);
    }

    /// <summary>A lost upgraded instance becomes recovery demand and a replacement receives a different upgrade identity.</summary>
    [Fact]
    public void LostTechnologyTargetBecomesBuildingRecovery()
    {
        var definitions = Definitions();
        var observation = Create(definitions, income: 30, resources: 10000, army: 32);
        var first = new StrategyController().Decide(observation, definitions);
        var upgrade = Assert.Single(first.Demand.Goals.OfType<EconomyUpgradeGoal>());
        int factoryId = definitions.Roles[BuildOrderRoles.InfantryFactory];
        var lost = observation with
        {
            Economy = observation.Economy with { Buildings = observation.Economy.Buildings.Where(building => building.Id != upgrade.BuildingId).ToArray() },
            MissingEstablishedBuildings = [factoryId],
        };
        var recoveredPlan = new StrategyController().Decide(lost, definitions);
        Assert.Equal(StrategyKind.Recovery, recoveredPlan.Kind);
        Assert.Contains(recoveredPlan.Demand.Goals.OfType<EconomyBuildingGoal>(), goal => goal.ProductId == factoryId && goal.Priority == EconomyGoalPriority.Urgent);
        Assert.Empty(recoveredPlan.Demand.Goals.OfType<EconomyUpgradeGoal>());

        var replacement = observation with
        {
            Economy = observation.Economy with
            {
                Buildings = observation.Economy.Buildings.Select(building => building.Id == upgrade.BuildingId ? building with { Id = 50 } : building).ToArray(),
            },
        };
        var newUpgrade = Assert.Single(new StrategyController().Decide(replacement, definitions).Demand.Goals.OfType<EconomyUpgradeGoal>());
        Assert.NotEqual(upgrade.Id, newUpgrade.Id);
        Assert.Equal(50, newUpgrade.BuildingId);
    }

    /// <summary>Automated strategy cannot override explicit host demand until the host releases ownership.</summary>
    [Fact]
    public void ExternalDemandRetainsOwnership()
    {
        var definitions = Definitions();
        var plan = new StrategyController().Decide(Create(definitions), definitions);
        var demand = new DemandManager();
        demand.Publish(EconomyDemand.Empty, 500);
        demand.PublishStrategy(plan);
        Assert.Same(EconomyDemand.Empty, demand.Demand);
        Assert.Equal(500, demand.ResourceReserve);
        Assert.True(demand.HasExternalDemand);
        demand.ResumeAutomaticStrategy();
        demand.PublishStrategy(plan);
        Assert.Same(plan.Demand, demand.Demand);
        Assert.Equal(plan.AllowedExpansionSourceIds, demand.AllowedExpansionSourceIds);
    }

    /// <summary>Captures one real faction catalog without copying prices or technology rules.</summary>
    private static EconomyDefinitions Definitions(GameSpriteFaction faction = GameSpriteFaction.Remnants) =>
        GameEconomyDefinitions.Capture(faction);
}
