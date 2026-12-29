using System.Text.Json;
using GameAi.AiBotNeon.Placement;
using GameAi.AiBotNeon.Managers.Opening;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameAi.BuildOrder;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Protects permitted-information placement, meaningful alternatives and immutable model contracts.</summary>
public sealed class PlacementTests
{
    /// <summary>Hidden entities and hidden sources cannot affect neural opening candidates or scores.</summary>
    [Fact]
    public void HiddenChangesLeaveOpeningIdentical()
    {
        var first = Create(false);
        var second = Create(true);
        for (int i = 0; i < 500; i++) { first.AdvanceTick(); second.AdvanceTick(); }
        var a = (PlacementPlayer)first.ComputerPlayers.Single();
        var b = (PlacementPlayer)second.ComputerPlayers.Single();
        Assert.NotEmpty(a.Decisions);
        Assert.Equal(a.Decisions, b.Decisions);
        Assert.Empty(first.CreateResult().AiFailures);
        Assert.Empty(second.CreateResult().AiFailures);
    }

    /// <summary>Open terrain exposes genuinely different headquarters and source choices before economic execution.</summary>
    [Fact]
    public void OpeningOffersMultipleHeadquartersAndSources()
    {
        var match = Create(false);
        match.AdvanceTick();
        var player = (PlacementPlayer)match.ComputerPlayers.Single();
        Assert.True(player.Controller.LastCandidates.Where(choice => choice.Anchor is not null).Select(choice => choice.Anchor).Distinct().Count() >= 2);
        Assert.True(player.Controller.LastCandidates.Where(choice => choice.Source is not null).Select(choice => choice.Source).Distinct().Count() >= 2);
        Assert.Contains(player.Controller.LastCandidates, choice => choice.Anchor is null);
    }

    /// <summary>A reloaded model reproduces scores exactly and rejects changed encoders and invalid features.</summary>
    [Fact]
    public void ModelIsImmutableAndStrict()
    {
        var weights = Enumerable.Repeat(0.01, DenseRankingNetwork.WeightCount(4, NeuralPlacementModel.FeatureCount)).ToArray();
        var model = new NeuralPlacementModel(4, weights, 6262);
        double score = model.Score(new double[NeuralPlacementModel.FeatureCount]);
        weights[0] = double.NaN;
        model.CopyWeights()[0] = double.NaN;
        Assert.Equal(score, model.Score(new double[NeuralPlacementModel.FeatureCount]));
        string path = Path.GetTempFileName();
        try
        {
            model.Save(path);
            Assert.Equal(score, NeuralPlacementModel.Load(path).Score(new double[NeuralPlacementModel.FeatureCount]));
            File.WriteAllText(path, File.ReadAllText(path).Replace(NeuralPlacementModel.Encoder, "wrong"));
            Assert.Throws<InvalidDataException>(() => NeuralPlacementModel.Load(path));
        }
        finally { File.Delete(path); }
        Assert.Throws<ArgumentException>(() => model.Score([double.NaN]));
    }

    /// <summary>Builds identical permitted starts, optionally changing only distant hidden state.</summary>
    private static HeadlessMatch Create(bool hidden)
    {
        var factory = new PlacementFactory();
        PlayerAiCatalog.Register(factory);
        var level = new GameLevel(new GameMap(112, 112));
        foreach (int point in new[] { 24, 88 }) level.AddStartPosition(new StartPosition { PosX = point * 32, PosY = point * 32 });
        foreach (int offset in new[] { 8, 14 }) level.Map.AddEntity(new OilPatch(FixedVector2.FromPixels((24 + offset) * 32, 28 * 32), 0, 16, new Guid(offset, 0, 0, new byte[8])));
        if (hidden)
        {
            level.Map.AddEntity(new OilPatch(FixedVector2.FromPixels(90 * 32, 92 * 32), 0, 16, new Guid(900, 0, 0, new byte[8])));
            int id = GameEconomyDefinitions.Capture().Roles[BuildOrderRoles.InfantryType1];
            var definition = UnitDefinitionCatalog.Get(id);
            var enemy = new Infantry(FixedVector2.FromPixels(92 * 32, 90 * 32), definition.MaximumHitPoints, 2, id, definition.SpriteId);
            enemy.RestorePersistentState(new Guid(901, 0, 0, new byte[8]));
            level.Map.AddEntity(enemy);
        }
        return HeadlessMatch.Create(new HeadlessMatchSetup(level,
            [new HeadlessPlayerSetup(1, GameSpriteFaction.Remnants, 1, aiSelection: new(factory.Id)),
             new HeadlessPlayerSetup(2, GameSpriteFaction.Remnants, 2)])
        { StartingForce = HeadlessStartingForce.Standard, FogOfWarMode = MultiplayerFogOfWarMode.LineOfSight, RandomSeed = 6262,
          StartPositionIndices = new Dictionary<int, int> { [1] = 0, [2] = 1 } });
    }

    /// <summary>Uses an isolated factory without replacing the real lobby bot.</summary>
    private sealed class PlacementFactory : IPlayerAiFactory
    {
        public string Id { get; } = "nn6-test-" + Guid.NewGuid().ToString("N");
        public string DisplayName => Id;
        /// <inheritdoc/>
        public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) => new PlacementPlayer(setup);
    }

    /// <summary>Isolates opening inference from unrelated military behavior.</summary>
    private sealed class PlacementPlayer : IPlayerAi
    {
        public int PlayerId { get; }
        public AiSkillProfile Profile { get; }
        public PlacementController Controller { get; }
        public OpeningManager Opening { get; }
        public List<string> Decisions { get; } = [];
        /// <summary>Captures preparation-time choices and immutable scores.</summary>
        internal PlacementPlayer(AiPlayerSetup setup)
        {
            PlayerId = setup.PlayerId;
            Profile = AiSkillProfile.FromSkill(setup.Skill);
            Controller = new(NeuralPlacementModel.Load(Path.Combine(AppContext.BaseDirectory, "NN2", "placement.json")));
            Controller.DecisionObserver = (choices, selected) => Decisions.Add(JsonSerializer.Serialize(new { choices, selected, Controller.LastScores }, new JsonSerializerOptions { IncludeFields = true }));
            Opening = new(setup.RandomSeed, Controller);
        }
        /// <inheritdoc/>
        public void Prepare(AiWorldView world) => Opening.Prepare(world);
        /// <inheritdoc/>
        public void Think(AiWorldView world, AiCommandIssuer commands) => Opening.Decide(world, commands);
    }
}
