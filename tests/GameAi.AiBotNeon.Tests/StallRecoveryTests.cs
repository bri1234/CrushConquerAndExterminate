using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Managers.Economy;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Xunit;
using GameCoreLib.Entity;
using GameCoreLib.Numerics;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Reproduces persistent neural waiting and verifies bounded, legal recovery in a real match.</summary>
public sealed class StallRecoveryTests
{
    /// <summary>Funded production progresses even when all neural scores tie on waiting.</summary>
    [Fact]
    public void IdleEconomyEventuallyExecutesFeasibleDemand()
    {
        var match = Create(economy: true);
        var manager = ((NeonPlayerAi)match.ComputerPlayers.Single()).Commander.Managers.OfType<EconomyManager>().Single();
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => manager.AcceptedActions > 0, 3000),
            System.Text.Json.JsonSerializer.Serialize(new { match.CurrentTick, match.CreateResult().AiFailures, manager.LastContext, manager.AcceptedActions }));
        Assert.True(manager.Learning.Experience.Outcomes > 0);
        Assert.Equal(0, manager.RejectedActions);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>An idle combat group eventually approaches a safe known target despite a strongly biased wait score.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IdleArmyReevaluatesOnlySafeMovement(bool defended)
    {
        var match = Create(economy: false);
        if (!defended)
            foreach (var unit in match.State.Map.Entities.OfType<MobileEntity>().Where(unit => unit.OwnerId == 2).ToArray())
                match.State.Map.RemoveEntity(unit);
        var manager = ((CombatPlayer)match.ComputerPlayers.Single()).Manager;
        NeonTestMatch.AdvanceUntil(match, () => false, 600);
        Assert.Equal(0, manager.AcceptedCommands);
        var saved = manager.SaveState();
        manager.RestoreState(saved);
        Assert.Equal(!defended, NeonTestMatch.AdvanceUntil(match, () => manager.AcceptedCommands > 0, 1800));
        Assert.True(defended || manager.Learning.Experience.Outcomes > 0,
            System.Text.Json.JsonSerializer.Serialize(new { match.CurrentTick, match.CreateResult().AiFailures, manager.LastCandidates, State = manager.SaveState() }));
        Assert.Equal(0, manager.RejectedCommands);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Creates a funded open map with a deterministic waiting policy and a permitted enemy base.</summary>
    private static HeadlessMatch Create(bool economy)
    {
        var factory = new Factory(economy);
        PlayerAiCatalog.Register(factory);
        var level = new GameLevel(new GameMap(96, 96));
        level.AddStartPosition(new StartPosition { PosX = 20 * 32, PosY = 20 * 32 });
        level.AddStartPosition(new StartPosition { PosX = 80 * 32, PosY = 80 * 32 });
        level.Map.AddEntity(new OilPatch(FixedVector2.FromPixels(32 * 32, 26 * 32), 0, 16));
        return HeadlessMatch.Create(new HeadlessMatchSetup(level,
            [new HeadlessPlayerSetup(1, GameSpriteFaction.Remnants, 1, aiSelection: new(factory.Id)),
             new HeadlessPlayerSetup(2, GameSpriteFaction.Remnants, 2)])
        {
            StartingForce = HeadlessStartingForce.DeployedBase, RandomSeed = 202, Resources = 50000,
            FogOfWarMode = MultiplayerFogOfWarMode.Off,
            StartPositionIndices = new Dictionary<int, int> { [1] = 0, [2] = 1 },
        });
    }

    /// <summary>Injects waiting neural weights without using a teacher that bypasses runtime recovery.</summary>
    private sealed class Factory(bool economy) : IPlayerAiFactory
    {
        public string Id { get; } = "neon-stall-test-" + Guid.NewGuid().ToString("N");
        public string DisplayName => Id;
        /// <inheritdoc/>
        public IPlayerAi Create(AiPlayerSetup setup, string? configurationId)
        {
            if (economy) return new NeonPlayerAi(setup, economyModel: new NeuralEconomyModel(1,
                new double[DenseRankingNetwork.WeightCount(1, EconomyFeatureEncoder.Count)], 202));
            var weights = new double[DenseRankingNetwork.WeightCount(1, NeuralCombatModel.FeatureCount)];
            weights[(int)CombatAction.Continue] = 10;
            weights[NeuralCombatModel.FeatureCount + 1] = 10;
            return new CombatPlayer(setup, new NeuralCombatModel(1, weights, 202));
        }
    }

    /// <summary>Runs only military decisions so scouting cannot hide a combat stall.</summary>
    private sealed class CombatPlayer(AiPlayerSetup setup, NeuralCombatModel model) : IPlayerAi
    {
        public int PlayerId => setup.PlayerId;
        public AiSkillProfile Profile => AiSkillProfile.FromSkill(setup.Skill);
        public CombatManager Manager { get; } = new(model);
        /// <inheritdoc/>
        public void Prepare(AiWorldView world) => Manager.Prepare(world);
        /// <inheritdoc/>
        public void Think(AiWorldView world, AiCommandIssuer commands) => Manager.Decide(world, commands);
    }
}
