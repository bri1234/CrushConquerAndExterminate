using GameAi.AiBotNeon.Managers.Gathering;
using GameAi.AiBotNeon.Managers.Opening;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.AiBotNeon.Placement;
using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using GameCoreLib.Production;
using Xunit;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Exercises accepted commands, real movement outcomes and production rally refreshes in the engine.</summary>
public sealed class RallyLearningMatchTests
{
    /// <summary>A route blocked after acceptance generates a negative outcome instead of rewarding the attempted order.</summary>
    [Fact]
    public void BlockedTravelPenalizesItsSite()
    {
        var (match, player, _) = Create(true);
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => player.Placement.Learning.PendingCount > 0, 100));
        player.IssueOrders = false;
        int headquarters = GameEconomyDefinitions.Capture().Roles[BuildOrderRoles.Headquarters];
        for (int x = 0; x < 96; x += 4)
            match.State.Map.AddEntity(NeonTestMatch.CreateBuilding(headquarters, x, 28));
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => player.Placement.Learning.Outcomes > 0, 1500));
        Assert.All(player.Placement.Learning.SaveState().GetProperty("Experience").EnumerateArray(),
            entry => Assert.True(entry.GetProperty("Value").GetProperty("Value").GetDouble() < 0));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Large combat formations learn from their assigned member destinations, not just the central rally tile.</summary>
    [Fact]
    public void CombatFormationsProduceFeedbackForAllAcceptedMembers()
    {
        var (match, player, _) = Create(true, combat: true);
        var definitions = GameEconomyDefinitions.Capture();
        int id = definitions.Roles[BuildOrderRoles.VehicleType1];
        var definition = UnitDefinitionCatalog.Get(id);
        for (int index = 0; index < 30; index++)
            match.State.Map.AddEntity(new Vehicle(FixedVector2.FromPixels((12 + index % 6 * 3) * 32, (40 + index / 6 * 3) * 32),
                definition.MaximumHitPoints, 1, id, definition.SpriteId));
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => player.Placement.Learning.PendingCount >= 30, 100));
        int pending = player.Placement.Learning.PendingCount;
        player.IssueOrders = false;
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => player.Placement.Learning.PendingCount == 0, 1500));
        Assert.InRange(player.Placement.Learning.Outcomes, 1, pending - 1);
        Assert.Equal(0, player.Placement.Learning.PendingCount);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Movement redirected after acceptance is discarded instead of scored against the old destination.</summary>
    [Fact]
    public void RedirectedMovementDoesNotPenalizeTheRally()
    {
        var (match, player, _) = Create(true);
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => player.Placement.Learning.PendingCount > 0, 100));
        player.IssueOrders = false;
        player.Redirect = true;
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => player.Placement.Learning.PendingCount == 0, 100));
        Assert.Equal(0, player.Placement.Learning.Outcomes);
        Assert.Empty(match.CreateResult().AiFailures);
    }
    /// <summary>Actual rally damage changes the next factory destination only when online learning is enabled.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DamagedRallyIsReplacedDuringTheMatch(bool learningEnabled)
    {
        var (match, player, factory) = Create(learningEnabled);
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => factory.RallyPoint is not null, 100));
        var initial = factory.RallyPoint;
        Assert.Equal(learningEnabled, player.Placement.Learning.PendingCount > 0);

        var damage = new DamageResolver(match.State.Map, match.State.Production.Players, match.State.Match);
        foreach (var unit in match.State.Map.Entities.OfType<Infantry>().Where(unit => unit.OwnerId == 1))
            damage.Apply(unit, unit.MaximumHitPoints * 3 / 4);
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => match.CurrentTick >= 1800, 1800));

        if (learningEnabled)
        {
            Assert.True(player.Placement.Learning.Outcomes > 0);
            Assert.NotEqual(initial, factory.RallyPoint);
        }
        else
        {
            Assert.Equal(0, player.Placement.Learning.Outcomes);
            Assert.Equal(initial, factory.RallyPoint);
        }
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Pending journeys round-trip and produce exactly the same later feedback and exploration choices.</summary>
    [Fact]
    public void PendingResultsSurviveSaveAndContinueIdentically()
    {
        var (match, player, _) = Create(true);
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => player.Placement.Learning.PendingCount > 0, 100));
        player.IssueOrders = false;
        var savedOpening = new OpeningManager(71819, player.Placement);
        var restoredPlacement = new PlacementController(NeonModelBundle.LoadEmbedded().PlacementModel!);
        var restoredOpening = new OpeningManager(71819, restoredPlacement);
        restoredOpening.RestoreState(savedOpening.SaveState());
        player.Shadow = restoredPlacement.Learning;
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => player.Placement.Learning.Outcomes > 0, 1500));
        Assert.Equal(player.Placement.Learning.SaveState().GetRawText(), player.Shadow.SaveState().GetRawText());
        Assert.Contains(player.Placement.Learning.SaveState().GetProperty("Experience").EnumerateArray(),
            entry => entry.GetProperty("Value").GetProperty("Value").GetDouble() > 0);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Higher-priority ownership cancels a trial without a false failure or reward.</summary>
    [Fact]
    public void ReservedUnitsDoNotProduceFeedback()
    {
        var (match, player, _) = Create(true);
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => player.Placement.Learning.PendingCount > 0, 100));
        player.ReserveUnits = true;
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => match.CurrentTick >= 450, 450));
        Assert.Equal(0, player.Placement.Learning.PendingCount);
        Assert.Equal(0, player.Placement.Learning.Outcomes);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Losses during an active gathering trial yield negative experience rather than disappearing silently.</summary>
    [Fact]
    public void DestroyedGatherersPenalizeTheirSite()
    {
        var (match, player, _) = Create(true);
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => player.Placement.Learning.PendingCount > 0, 100));
        player.IssueOrders = false;
        var damage = new DamageResolver(match.State.Map, match.State.Production.Players, match.State.Match);
        foreach (var unit in match.State.Map.Entities.OfType<Infantry>().Where(unit => unit.OwnerId == 1).ToArray())
            damage.Apply(unit, int.MaxValue);
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => player.Placement.Learning.Outcomes > 0, 100));
        Assert.Equal(0, player.Placement.Learning.PendingCount);
        Assert.All(player.Placement.Learning.SaveState().GetProperty("Experience").EnumerateArray(),
            entry => Assert.True(entry.GetProperty("Value").GetProperty("Value").GetDouble() < 0));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Creates legal equal-scored rally alternatives so measured feedback alone can distinguish them.</summary>
    private static (HeadlessMatch Match, RallyPlayer Player, Building Factory) Create(bool learning, bool combat = false)
    {
        var factory = new Factory(learning, combat);
        PlayerAiCatalog.Register(factory);
        var definitions = GameEconomyDefinitions.Capture();
        var level = new GameLevel(new GameMap(96, 96));
        level.AddStartPosition(new StartPosition { PosX = 20 * 32, PosY = 20 * 32 });
        level.AddStartPosition(new StartPosition { PosX = 80 * 32, PosY = 80 * 32 });
        var headquarters = NeonTestMatch.CreateBuilding(definitions.Roles[BuildOrderRoles.Headquarters], 28, 20);
        var producer = NeonTestMatch.CreateBuilding(definitions.Roles[BuildOrderRoles.InfantryFactory], 23, 24);
        var match = HeadlessMatch.Create(new HeadlessMatchSetup(level,
            [new HeadlessPlayerSetup(1, GameSpriteFaction.Remnants, 1, aiSelection: new(factory.Id)),
             new HeadlessPlayerSetup(2, GameSpriteFaction.Remnants, 2)])
        {
            StartingForce = HeadlessStartingForce.UnitsWithoutProducers, RandomSeed = 71819,
            FogOfWarMode = MultiplayerFogOfWarMode.Off,
            StartPositionIndices = new Dictionary<int, int> { [1] = 0, [2] = 1 },
        });
        match.State.Map.AddEntity(headquarters);
        match.State.Map.AddEntity(producer);
        return (match, (RallyPlayer)match.ComputerPlayers.Single(), producer);
    }

    /// <summary>Registers an isolated fixture without changing the release factory or models.</summary>
    private sealed class Factory(bool learning, bool combat) : IPlayerAiFactory
    {
        public string Id { get; } = "rally-learning-test-" + Guid.NewGuid().ToString("N");
        public string DisplayName => Id;
        /// <inheritdoc/>
        public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) => new RallyPlayer(setup, learning, combat);
    }

    /// <summary>Runs the production gathering manager with real commands and a controlled neural scorer.</summary>
    private sealed class RallyPlayer : IPlayerAi
    {
        public int PlayerId { get; }
        public AiSkillProfile Profile { get; }
        public PlacementController Placement { get; }
        public GatheringManager Gathering { get; }
        public CombatManager? Combat { get; }
        public bool ReserveUnits { get; set; }
        public bool Redirect { get; set; }
        public bool IssueOrders { get; set; } = true;
        public RallyLearning? Shadow { get; set; }

        /// <summary>Gives every legal rally score zero and waiting a lower score, without an offline teacher.</summary>
        public RallyPlayer(AiPlayerSetup setup, bool learning, bool combat)
        {
            PlayerId = setup.PlayerId;
            Profile = AiSkillProfile.FromSkill(setup.Skill);
            var definitions = GameEconomyDefinitions.Capture(setup.Faction);
            var weights = new double[DenseRankingNetwork.WeightCount(1, NeuralPlacementModel.FeatureCount)];
            weights[PlacementFeatures.Wait] = -2;
            weights[^1] = 1;
            Placement = new(new NeuralPlacementModel(1, weights, 71819));
            Placement.Learning.Enabled = learning;
            Placement.Learning.ExplorationEnabled = false;
            Gathering = new(_ => ReserveUnits, Placement);
            if (combat)
                Combat = new(NeonModelBundle.LoadEmbedded().CombatModel!, placement: Placement)
                {
                    TrainingPolicy = choices => Enumerable.Range(0, choices.Count).First(index => choices[index].Action == CombatAction.Gather),
                };
        }

        /// <inheritdoc/>
        public void Prepare(AiWorldView world)
        {
            Gathering.Prepare(world);
            Combat?.Prepare(world);
        }

        /// <inheritdoc/>
        public void Think(AiWorldView world, AiCommandIssuer commands)
        {
            Placement.Learning.Observe(world, _ => ReserveUnits);
            Shadow?.Observe(world, _ => ReserveUnits);
            if (Redirect)
            {
                commands.MoveGroup(world.OwnUnitObservations.Select(unit => unit.Id), FixedVector2.FromPixels(60 * 32, 60 * 32));
                Redirect = false;
            }
            if (IssueOrders)
            {
                if (Combat is not null) Combat.Decide(world, commands);
                else Gathering.Decide(world, commands);
            }
        }
    }
}
