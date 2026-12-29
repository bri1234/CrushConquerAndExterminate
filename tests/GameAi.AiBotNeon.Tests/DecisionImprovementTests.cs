using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Strategy;
using GameAi.AiBotNeon.Models;
using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Protects recovery, bounded reinforcement and capability requests independently of model scores.</summary>
public sealed class DecisionImprovementTests
{
    /// <summary>The embedded learned scorer selects useful capabilities from affordable observed threats and damage.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void LearnedCompositionUsesNewCapabilities(GameSpriteFaction faction)
    {
        var definitions = GameEconomyDefinitions.Capture(faction);
        var initial = StrategyTestState.Create(definitions, resources: 40000, army: 10);
        var buildings = initial.Economy.Buildings.Select(building => building with { Level = 5 }).ToList();
        foreach (string role in new[] { BuildOrderRoles.VehicleFactory, BuildOrderRoles.WeaponsBuilding, BuildOrderRoles.ResearchBuilding })
            buildings.Add(new(buildings.Count + 1, definitions.Roles[role], 5));
        var counts = buildings.ToDictionary(building => building.DefinitionId, _ => 1);
        foreach (var action in new[] { CompositionAction.AirDefense, CompositionAction.AirSupport, CompositionAction.Repair })
        {
            var observation = initial with { Economy = initial.Economy with { Buildings = buildings }, PresentBuildings = counts, ExpectedBuildings = counts,
                EnemyAircraft = action == CompositionAction.AirDefense ? 3 : 0, EnemyVehicles = action == CompositionAction.AirSupport ? 5 : 0,
                VisibleEnemyStrength = action == CompositionAction.AirDefense ? 3 : action == CompositionAction.AirSupport ? 5 : 0,
                DamagedVehicles = action == CompositionAction.Repair ? 3 : 0 };
            var controller = new CompositionController(NeonModelBundle.LoadEmbedded().CompositionModel!);
            controller.Decide(observation, definitions, StrategyCandidates.Create(observation, definitions)[0]);
            Assert.Equal(action, controller.Current!.Action);
        }
    }

    /// <summary>An expired target is withdrawn, survives a save, and becomes available again after the cooldown.</summary>
    [Fact]
    public void ExpiredProductionRetriesAfterCooldownAcrossSave()
    {
        var definitions = GameEconomyDefinitions.Capture(GameSpriteFaction.Remnants);
        var model = new NeuralCompositionModel(1, new double[DenseRankingNetwork.WeightCount(1, NeuralCompositionModel.FeatureCount)], 1);
        var controller = Controller();
        var observation = StrategyTestState.Create(definitions, resources: 100000, army: 2);
        var package = StrategyCandidates.Create(observation, definitions)[0];
        var first = controller.Decide(observation, definitions, package);
        int deadline = first.Demand.Goals.OfType<EconomyUnitGoal>().First().DeadlineTick!.Value;
        observation = observation with { Economy = observation.Economy with { Tick = deadline } };
        Assert.Empty(controller.Decide(observation, definitions, package).Demand.Goals.OfType<EconomyUnitGoal>());
        var restored = Controller();
        restored.RestoreState(controller.SaveState());
        observation = observation with { Economy = observation.Economy with { Tick = deadline + CompositionController.RetrySeconds * definitions.TicksPerSecond } };
        var retried = restored.Decide(observation, definitions, package);
        Assert.All(retried.Demand.Goals.OfType<EconomyUnitGoal>(), goal => Assert.True(goal.DeadlineTick > observation.Economy.Tick));
        Assert.Equal(2, retried.Demand.Goals.OfType<EconomyUnitGoal>().Count());
        Assert.Equal(retried.Demand.Goals, controller.Decide(observation, definitions, package).Demand.Goals);

        /// <summary>Selects a small army whenever it is legal, otherwise explicitly waits.</summary>
        CompositionController Controller() => new(model) { TrainingPolicy = (_, choices) =>
            Enumerable.Range(0, choices.Count).FirstOrDefault(index => choices[index].Action == CompositionAction.InfantrySmall) };
    }

    /// <summary>Reinforcements exceed the old fixed cap without requesting an entire unaffordable late-game army at once.</summary>
    [Fact]
    public void ReinforcementsGrowInBoundedSteps()
    {
        var definitions = GameEconomyDefinitions.Capture(GameSpriteFaction.Remnants);
        var observation = StrategyTestState.At(StrategyTestState.Create(definitions, resources: 100000, army: 24), definitions, 600);
        var package = StrategyCandidates.Create(observation, definitions).Single(plan => plan.Kind == StrategyKind.Production);
        var choice = CompositionCandidates.Create(observation, definitions, package, null, new Dictionary<int, int>())
            .Single(candidate => candidate.Action == CompositionAction.InfantryLarge);
        Assert.Equal(32, choice.Basic);
        Assert.All(choice.Features, value => Assert.InRange(value, -1, 1));
    }

    /// <summary>Every faction offers legal air, anti-air and repair prerequisites, with no duplicate absolute unit goals.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void SupportChoicesRespectTechnologyAndQueues(GameSpriteFaction faction)
    {
        var definitions = GameEconomyDefinitions.Capture(faction);
        var observation = StrategyTestState.Create(definitions, resources: 100000, army: 16) with { EnemyAircraft = 3, DamagedVehicles = 3 };
        var package = StrategyCandidates.Create(observation, definitions)[0];
        var choices = CompositionCandidates.Create(observation, definitions, package, null, new Dictionary<int, int>());
        Assert.Contains(choices, choice => choice.Action == CompositionAction.AirSupport && choice.Aircraft == 2);
        Assert.Contains(choices, choice => choice.Action == CompositionAction.AirDefense && choice.AntiAir == 6);
        var repair = Assert.Single(choices, choice => choice.Action == CompositionAction.Repair);
        Assert.Contains(repair.Plan.Demand.Goals.OfType<EconomyBuildingGoal>(), goal => goal.ProductId == definitions.Roles[BuildOrderRoles.RepairBuilding]);
        foreach (var choice in choices)
        {
            var goals = choice.Plan.Demand.Goals.OfType<EconomyUnitGoal>().ToArray();
            Assert.Equal(goals.Length, goals.Select(goal => goal.ProductId).Distinct().Count());
        }
        observation = observation with { MaximumTechnologyLevel = 0 };
        choices = CompositionCandidates.Create(observation, definitions, package, null, new Dictionary<int, int>());
        Assert.DoesNotContain(choices, choice => choice.Action == CompositionAction.AirSupport);
        Assert.All(choices.SelectMany(choice => choice.Plan.Demand.Goals.OfType<EconomyUnitGoal>()), goal =>
            Assert.True(definitions.Products[goal.ProductId].RequiredLevel == 0 && definitions.Products[goal.ProductId].RequiredWeaponsLevel == 0));
    }

    /// <summary>A real income failure immediately releases the ordinary hold, even if the scorer prefers growth to recovery.</summary>
    [Fact]
    public void IncomeEmergencyReleasesHoldForAnySelectedResponse()
    {
        var definitions = GameEconomyDefinitions.Capture(GameSpriteFaction.Remnants);
        var policy = new EmergencyPolicy();
        var controller = new StrategyController(policy);
        var observation = StrategyTestState.Create(definitions, resources: 10000);
        Assert.Equal(StrategyKind.Bootstrap, controller.Decide(observation, definitions).Kind);
        policy.Response = true;
        int tanker = definitions.Roles[BuildOrderRoles.Tanker];
        observation = observation with { Economy = observation.Economy with
            { Tick = 20, Units = observation.Economy.Units.Where(pair => pair.Key != tanker).ToDictionary() } };
        Assert.Equal(StrategyKind.Growth, controller.Decide(observation, definitions).Kind);
    }

    /// <summary>Provides explicit test scores so controller behavior is independent of training.</summary>
    private sealed class EmergencyPolicy : IStrategyPolicy
    {
        public bool Response { get; set; }
        /// <inheritdoc/>
        public double Score(StrategyObservation observation, EconomyDefinitions definitions, StrategyPlan plan) =>
            plan.Kind == (Response ? StrategyKind.Growth : StrategyKind.Bootstrap) ? 100 : 0;
    }
}
