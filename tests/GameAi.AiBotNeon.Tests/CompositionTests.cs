using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Strategy;
using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Checks NN4's actual demand contracts independently of training scores.</summary>
public sealed class CompositionTests
{
    /// <summary>All factions can request a supported vehicle in bounded batches only when the model offers it.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void MotorizedFormationIsOptionalAndHonorsFundingAndDeadlines(GameSpriteFaction faction)
    {
        var definitions = GameEconomyDefinitions.Capture(faction);
        var observation = StrategyTestState.Create(definitions, income: 0, resources: 100000, army: 2);
        var package = StrategyCandidates.Create(observation, definitions)[0];
        var deadlines = new Dictionary<int, int>();
        var ordinary = CompositionCandidates.Create(observation, definitions, package, null, deadlines);
        Assert.DoesNotContain(ordinary, c => c.Action == CompositionAction.Motorized);

        var vehicle = ArmyCapabilities.MotorizedUnit(definitions)!;
        Assert.Equal(0, vehicle.RequiredLevel);
        Assert.Equal(0, vehicle.RequiredWeaponsLevel);
        var offers = CompositionCandidates.Create(observation, definitions, package, null, deadlines, true);
        var first = Assert.Single(offers, c => c.Action == CompositionAction.Motorized);
        Assert.Equal(6, first.Vehicles);
        Assert.Equal(vehicle.Id, first.VehicleProduct);
        Assert.Equal(0, first.Basic);
        Assert.Contains(first.Plan.Demand.Goals.OfType<EconomyBuildingGoal>(), goal => goal.ProductId == vehicle.ProducerId);
        Assert.Contains(first.Plan.Demand.Goals.OfType<EconomyUnitGoal>(), goal => goal.ProductId == vehicle.Id && goal.Count == 6);

        var queued = observation with { Economy = observation.Economy with
            { Orders = [new EconomyOrderView(100, 4, vehicle.Id, 4, 50, 0, null, false)] } };
        var retained = CompositionCandidates.Create(queued, definitions, package, first, deadlines, true);
        Assert.Equal(6, Assert.Single(retained, c => c.Action == CompositionAction.Motorized).Vehicles);
        var unfunded = observation with { Economy = observation.Economy with { Resources = 0 } };
        Assert.DoesNotContain(CompositionCandidates.Create(unfunded, definitions, package, null, deadlines, true),
            c => c.Action == CompositionAction.Motorized);
        deadlines[vehicle.Id] = observation.Economy.Tick;
        Assert.DoesNotContain(CompositionCandidates.Create(observation, definitions, package, null, deadlines, true),
            c => c.Action == CompositionAction.Motorized);
    }

    /// <summary>Every faction can fund a catalog counter and retain its concrete role when the sighting expires.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void VehicleThreatOffersAndRetainsConcreteCounter(GameSpriteFaction faction)
    {
        var definitions = GameEconomyDefinitions.Capture(faction);
        var observation = StrategyTestState.Create(definitions, income: 20, resources: 100000, army: 2) with { EnemyVehicles = 4 };
        var package = StrategyCandidates.Create(observation, definitions)[0];
        var counter = CompositionCandidates.Create(observation, definitions, package, null, new Dictionary<int, int>())
            .Single(choice => choice.Action == CompositionAction.VehiclesSmall);
        Assert.NotNull(counter.VehicleProduct);
        Assert.NotEqual(definitions.Roles[BuildOrderRoles.VehicleType1], counter.VehicleProduct);
        Assert.Contains(counter.Plan.Demand.Goals.OfType<EconomyUnitGoal>(), goal => goal.ProductId == counter.VehicleProduct);
        var continued = CompositionCandidates.Create(observation with { EnemyVehicles = 0 }, definitions, package, counter, new Dictionary<int, int>())
            .Single(choice => choice.Action == CompositionAction.Continue);
        Assert.Equal(counter.VehicleProduct, continued.VehicleProduct);
    }

    /// <summary>Exhausted oil does not prevent affordable use of saved resources for an army.</summary>
    [Fact]
    public void SavingsRemainUsableAfterOilExhaustion()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var observation = StrategyTestState.Create(definitions, income: 0, resources: 100000, army: 2) with { Sources = [] };
        var package = StrategyCandidates.Create(observation, definitions)[0];
        Assert.Contains(CompositionCandidates.Create(observation, definitions, package, null, new Dictionary<int, int>()),
            choice => choice.Action == CompositionAction.VehiclesSmall);
    }

    /// <summary>Every faction receives two mixes at two sizes using only NN3-supported roles.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void MenuContainsBothMixesAndSizes(GameSpriteFaction faction)
    {
        var definitions = GameEconomyDefinitions.Capture(faction);
        var observation = StrategyTestState.Create(definitions, income: 20, resources: 100000, army: 2);
        var package = StrategyCandidates.Create(observation, definitions)[0];
        var choices = CompositionCandidates.Create(observation, definitions, package, null, new Dictionary<int, int>());
        Assert.Contains(choices, choice => choice.Action == CompositionAction.InfantrySmall && choice.Basic == 8 && choice.Secondary == 4);
        Assert.Contains(choices, choice => choice.Action == CompositionAction.InfantryLarge && choice.Basic == 16 && choice.Secondary == 8);
        Assert.Contains(choices, choice => choice.Action == CompositionAction.VehiclesSmall && choice.Basic == 8 && choice.Vehicles == 2);
        Assert.Contains(choices, choice => choice.Action == CompositionAction.VehiclesLarge && choice.Basic == 16 && choice.Vehicles == 4);
        var supported = ArmyCapabilities.Products(definitions).Where(product => product is not null).Select(product => product!.Id).ToHashSet();
        Assert.All(choices.SelectMany(choice => choice.Plan.Demand.Goals.OfType<EconomyUnitGoal>()), goal => Assert.Contains(goal.ProductId, supported));
        foreach (var group in choices.SelectMany(choice => choice.Plan.Demand.Goals.OfType<EconomyUnitGoal>()).GroupBy(goal => goal.ProductId))
            Assert.Single(group.Select(goal => goal.Id).Distinct());
    }

    /// <summary>Insufficient funding and expired deficits cannot create permanent new requests.</summary>
    [Fact]
    public void UnfundedOrExpiredRequestsYieldOnlyWaiting()
    {
        var definitions = GameEconomyDefinitions.Capture(GameSpriteFaction.Remnants);
        var observation = StrategyTestState.Create(definitions, income: 0, resources: 0, army: 2);
        var package = StrategyCandidates.Create(observation, definitions)[0];
        Assert.Equal(CompositionAction.Wait, Assert.Single(CompositionCandidates.Create(observation, definitions, package, null, new Dictionary<int, int>())).Action);
        observation = observation with { Economy = observation.Economy with { Resources = 100000, Tick = 2000 } };
        int primary = definitions.Resolve(BuildOrderRoles.InfantryType1)!.Id;
        var expired = new Dictionary<int, int> { [primary] = 1000 };
        Assert.Equal(CompositionAction.Wait, Assert.Single(CompositionCandidates.Create(observation, definitions, package, null, expired)).Action);
    }

    /// <summary>Queued units cover an absolute target; repeated publications never add another batch.</summary>
    [Fact]
    public void ExistingQueueCoversTheSameAbsoluteTarget()
    {
        var definitions = GameEconomyDefinitions.Capture(GameSpriteFaction.Remnants);
        var observation = StrategyTestState.Create(definitions, income: 10, resources: 100000, army: 3);
        int primary = definitions.Resolve(BuildOrderRoles.InfantryType1)!.Id;
        observation = observation with { Economy = observation.Economy with { Orders = [new EconomyOrderView(100, 4, primary, 5, 50, 0, null, false)] } };
        var package = StrategyCandidates.Create(observation, definitions)[0];
        var first = CompositionCandidates.Create(observation, definitions, package, null, new Dictionary<int, int>()).Single(choice => choice.Action == CompositionAction.InfantrySmall);
        var second = CompositionCandidates.Create(observation, definitions, package, first, new Dictionary<int, int>()).Single(choice => choice.Action == CompositionAction.Continue);
        Assert.Equal(8, first.Plan.Demand.Goals.OfType<EconomyUnitGoal>().Single(goal => goal.ProductId == primary).Count);
        Assert.Equal(first.MissingCost, second.MissingCost);
        Assert.Equal(first.Plan.Demand.Goals.OfType<EconomyUnitGoal>(), second.Plan.Demand.Goals.OfType<EconomyUnitGoal>());
    }

    /// <summary>Changing the parent package and repeatedly refreshing targets cannot postpone unit deadlines.</summary>
    [Fact]
    public void PackageSwitchDoesNotResetAnUnfinishedDeadline()
    {
        var definitions = GameEconomyDefinitions.Capture(GameSpriteFaction.Remnants);
        var model = new NeuralCompositionModel(1, new double[DenseRankingNetwork.WeightCount(1, NeuralCompositionModel.FeatureCount)], 42);
        var controller = new CompositionController(model) { TrainingPolicy = (_, candidates) =>
            Enumerable.Range(0, candidates.Count).First(index => candidates[index].Action == CompositionAction.InfantrySmall) };
        var observation = StrategyTestState.Create(definitions, income: 20, resources: 100000, army: 2);
        var first = controller.Decide(observation, definitions, StrategyCandidates.Create(observation, definitions)[0]);
        observation = StrategyTestState.At(observation, definitions, 60);
        var next = controller.Decide(observation, definitions, StrategyCandidates.Create(observation, definitions).Single(plan => plan.Kind == StrategyKind.Production));
        foreach (var goal in first.Demand.Goals.OfType<EconomyUnitGoal>())
            Assert.Equal(goal.DeadlineTick, next.Demand.Goals.OfType<EconomyUnitGoal>().Single(other => other.Id == goal.Id).DeadlineTick);
    }

    /// <summary>Neon never opts into the new production advantages implicitly.</summary>
    [Fact]
    public void OrdinaryNeonUsesNormalProductionFactors()
    {
        IPlayerAiFactory factory = new NeonPlayerAiFactory();
        Assert.Equal(100, factory.GetSkillSettings(GameCoreLib.Multiplayer.Lobby.MultiplayerAiSkill.Normal).CostPercent);
        Assert.Equal(100, factory.GetSkillSettings(GameCoreLib.Multiplayer.Lobby.MultiplayerAiSkill.Normal).TimePercent);
    }

    /// <summary>Completion of an old mix clears its deadline even while another mix is selected.</summary>
    [Fact]
    public void RetiredGoalCompletionPermitsASeparateLaterLossEpisode()
    {
        var definitions = GameEconomyDefinitions.Capture(GameSpriteFaction.Remnants);
        var model = new NeuralCompositionModel(1, new double[DenseRankingNetwork.WeightCount(1, NeuralCompositionModel.FeatureCount)], 42);
        var desired = CompositionAction.InfantrySmall;
        var controller = new CompositionController(model) { TrainingPolicy = (_, choices) =>
            Enumerable.Range(0, choices.Count).First(index => choices[index].Action == desired) };
        var observation = StrategyTestState.Create(definitions, resources: 100000, army: 8);
        var package = StrategyCandidates.Create(observation, definitions)[0];
        controller.Decide(observation, definitions, package);
        desired = CompositionAction.VehiclesSmall;
        controller.Decide(StrategyTestState.At(observation, definitions, 40), definitions, package);
        int secondary = definitions.Resolve(BuildOrderRoles.InfantryType2)!.Id;
        var completed = observation.Economy.Units.ToDictionary(pair => pair.Key, pair => pair.Value);
        completed[secondary] = new(Initial: 4);
        observation = observation with { Economy = observation.Economy with { Units = completed } };
        controller.Decide(StrategyTestState.At(observation, definitions, 80), definitions, package);
        completed = completed.ToDictionary(pair => pair.Key, pair => pair.Value);
        completed[secondary] = new(Initial: 2);
        observation = observation with { Economy = observation.Economy with { Units = completed } };
        desired = CompositionAction.InfantrySmall;
        var plan = controller.Decide(StrategyTestState.At(observation, definitions, 400), definitions, package);
        Assert.Equal(700 * definitions.TicksPerSecond, plan.Demand.Goals.OfType<EconomyUnitGoal>().Single(goal => goal.ProductId == secondary).DeadlineTick);
    }
}
