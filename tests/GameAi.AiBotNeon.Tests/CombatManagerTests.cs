using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Exercises fog, target invalidation, reachability and command ownership in the actual simulation.</summary>
public sealed class CombatManagerTests
{
    private static readonly Lazy<CombatFactory> Factory = new(Register);

    /// <summary>A newly observed home threat interrupts the ordinary four-second neural evaluation interval.</summary>
    [Fact]
    public void NewHomeThreatTriggersAnEarlyDecision()
    {
        var match = Create();
        var manager = Manager(match);
        int decisions = 0;
        manager.DecisionObserver = (_, _) => decisions++;
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => decisions > 0, 100));
        int first = match.CurrentTick;
        AddInfantry(match, 2, 25, 20, 531);
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => decisions > 1, first + 60));
        Assert.True(manager.UrgentEvaluations > 0);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A visible destroyed target is removed without retaining an indefinite pursuit order.</summary>
    [Fact]
    public void DestroyedTargetIsReleased()
    {
        var match = Create();
        var enemy = AddInfantry(match, 2, 38, 32, 100);
        for (int i = 0; i < 12; i++) AddInfantry(match, 1, 30 + i % 3, 32 + i / 3, i);
        var manager = Manager(match);
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => manager.TargetId == enemy.Id, 400));
        new DamageResolver(match.State.Map, match.State.Production.Players, match.State.Match).Apply(enemy, int.MaxValue);
        int deadline = match.CurrentTick + 160;
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => manager.TargetId != enemy.Id, deadline));
        Assert.DoesNotContain(manager.LastCandidates, choice => choice.Target == enemy.Id);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Enemy units beyond sight never become neural alternatives, despite being present in the host state.</summary>
    [Fact]
    public void HiddenEnemiesAreNotCandidates()
    {
        var match = Create(fog: true);
        var enemy = AddInfantry(match, 2, 80, 80, 100);
        NeonTestMatch.AdvanceUntil(match, () => match.CurrentTick >= 160, 160);
        Assert.NotEmpty(Manager(match).LastCandidates);
        Assert.DoesNotContain(Manager(match).LastCandidates, choice => choice.Target == enemy.Id);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A closed cliff barrier prevents attacking a visible but unreachable target.</summary>
    [Fact]
    public void UnreachableEnemiesAreNotPursued()
    {
        var match = Create(cliff: true);
        var enemy = AddInfantry(match, 2, 30, 64, 100);
        NeonTestMatch.AdvanceUntil(match, () => match.CurrentTick >= 160, 160);
        Assert.DoesNotContain(Manager(match).LastCandidates, choice => choice.Target == enemy.Id);
        Assert.Null(Manager(match).TargetId);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A route blocked after submission cancels the old pursuit instead of merely hiding its candidate.</summary>
    [Fact]
    public void NewlyBlockedRouteCancelsTheExistingOrder()
    {
        var match = Create();
        var manager = Manager(match);
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => manager.TargetId is not null, 400));
        Guid target = manager.TargetId!.Value;
        for (int x = 0; x < 96; x++) match.State.Map.Tiles[x, 48].Terrain = TerrainAttribute.CliffSouth;
        int deadline = match.CurrentTick + 160;
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => manager.TargetId is null, deadline));
        // Apply the queued stop/movement commands before inspecting live units.
        match.AdvanceTick();
        Assert.DoesNotContain(match.State.Map.Entities.OfType<MobileEntity>(), unit => unit.OwnerId == 1 && unit.TargetEntityId == target);
        Assert.Equal(0, manager.RejectedCommands);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Construction clearance retains command ownership even when a unit is an eligible fighter.</summary>
    [Fact]
    public void ReservedUnitReceivesNoCombatOrder()
    {
        var observer = new OpeningObserver();
        var match = Create(observer: observer);
        var reserved = AddInfantry(match, 1, 32, 32, 777);
        AddInfantry(match, 2, 38, 32, 100);
        NeonTestMatch.AdvanceUntil(match, () => match.CurrentTick >= 160, 160);
        Assert.DoesNotContain(reserved.Id, Manager(match).ClaimedUnits);
        Assert.DoesNotContain(observer.Commands, command => command.UnitId == reserved.Id);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>All supported secondary infantry and vehicle roles receive working combat orders for every faction.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants, BuildOrderRoles.InfantryType2)]
    [InlineData(GameSpriteFaction.Remnants, BuildOrderRoles.VehicleType1)]
    [InlineData(GameSpriteFaction.Ashborn, BuildOrderRoles.InfantryType2)]
    [InlineData(GameSpriteFaction.Ashborn, BuildOrderRoles.VehicleType1)]
    [InlineData(GameSpriteFaction.Mechanoids, BuildOrderRoles.InfantryType2)]
    [InlineData(GameSpriteFaction.Mechanoids, BuildOrderRoles.VehicleType1)]
    public void SupportedRolesExecuteTheirAttacks(GameSpriteFaction faction, string role)
    {
        var match = Create(faction: faction);
        var definitions = GameEconomyDefinitions.Capture(faction);
        int definitionId = definitions.Resolve(role)!.Id;
        var definition = UnitDefinitionCatalog.Get(definitionId);
        for (int i = 0; i < 12; i++)
        {
            var position = FixedVector2.FromPixels((40 + i % 4 * 2) * 32, (40 + i / 4 * 2) * 32);
            MobileEntity unit = role == BuildOrderRoles.InfantryType2
                ? new Infantry(position, definition.MaximumHitPoints, 1, definitionId, definition.SpriteId)
                : new Vehicle(position, definition.MaximumHitPoints, 1, definitionId, definition.SpriteId);
            unit.RestorePersistentState(new Guid(1000 + i, 0, 0, new byte[8]));
            match.State.Map.AddEntity(unit);
        }
        int enemyId = definitions.Resolve(BuildOrderRoles.InfantryType1)!.Id;
        var enemyDefinition = UnitDefinitionCatalog.Get(enemyId);
        var enemy = new Infantry(FixedVector2.FromPixels(54 * 32, 42 * 32), enemyDefinition.MaximumHitPoints, 2, enemyId, enemyDefinition.SpriteId);
        match.State.Map.AddEntity(enemy);
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => enemy.IsDestroyed, 4000));
        Assert.True(Manager(match).AcceptedCommands > 0);
        Assert.Equal(0, Manager(match).RejectedCommands);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Gathering cannot overwrite the real commander's military orders in the same decision.</summary>
    [Fact]
    public void OrdinaryCommanderHasOneCommandOwnerPerFighter()
    {
        var factory = new NormalCombatFactory();
        PlayerAiCatalog.Register(factory);
        var observer = new OpeningObserver();
        var match = Create(observer: observer, factoryId: factory.Id);
        AddInfantry(match, 2, 54, 42, 100);
        for (int i = 0; i < 12; i++) AddInfantry(match, 1, 40 + i % 3, 40 + i / 3, i);
        var player = Assert.IsType<NeonPlayerAi>(Assert.Single(match.ComputerPlayers));
        var combat = player.Commander.Managers.OfType<CombatManager>().Single();
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => combat.AcceptedCommands > 0, 400));
        var commands = observer.Commands.Where(command => combat.ClaimedUnits.Contains(command.UnitId)).ToArray();
        Assert.NotEmpty(commands);
        Assert.All(commands.GroupBy(command => command.UnitId), group => Assert.Single(group));
        Assert.Null(combat.TrainingPolicy);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>The optional combat model is hash-pinned just like the economy and strategy models.</summary>
    [Fact]
    public void BundleRejectsChangedCombatBytes()
    {
        string source = Path.Combine(AppContext.BaseDirectory, "NN2");
        string directory = Path.Combine(Path.GetTempPath(), "neon-combat-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            foreach (string name in new[] { "economy.json", "strategy.json", "combat.json", "bundle-nn3.json" })
                File.Copy(Path.Combine(source, name), Path.Combine(directory, name));
            Assert.NotNull(NeonModelBundle.Load(Path.Combine(directory, "bundle-nn3.json")).CombatModel);
            File.AppendAllText(Path.Combine(directory, "combat.json"), " ");
            Assert.Throws<InvalidDataException>(() => NeonModelBundle.Load(Path.Combine(directory, "bundle-nn3.json")));
        }
        finally { Directory.Delete(directory, true); }
    }

    /// <summary>Creates an isolated ordinary headless lifecycle with a combat-only player.</summary>
    private static HeadlessMatch Create(bool fog = false, bool cliff = false, IMatchObserver? observer = null, GameSpriteFaction faction = GameSpriteFaction.Remnants, string? factoryId = null)
    {
        var level = new GameLevel(new GameMap(96, 96));
        level.AddStartPosition(new StartPosition { PosX = 20 * 32, PosY = 20 * 32 });
        level.AddStartPosition(new StartPosition { PosX = 80 * 32, PosY = 80 * 32 });
        if (cliff)
            for (int x = 0; x < 96; x++) level.Map.Tiles[x, 48].Terrain = TerrainAttribute.CliffSouth;
        return HeadlessMatch.Create(new HeadlessMatchSetup(level,
        [new HeadlessPlayerSetup(1, faction, 1, aiSelection: new(factoryId ?? Factory.Value.Id)),
            new HeadlessPlayerSetup(2, faction, 2)])
        {
            RandomSeed = 20340101, StartingForce = HeadlessStartingForce.DeployedBase,
            FogOfWarMode = fog ? MultiplayerFogOfWarMode.LineOfSight : MultiplayerFogOfWarMode.Off,
            StartPositionIndices = new Dictionary<int, int> { [1] = 0, [2] = 1 },
        }, observer);
    }

    /// <summary>Adds a stable, real basic infantry unit before the first decision.</summary>
    private static Infantry AddInfantry(HeadlessMatch match, int owner, int x, int y, int identity)
    {
        int id = GameEconomyDefinitions.Capture(GameSpriteFaction.Remnants).Resolve(BuildOrderRoles.InfantryType1)!.Id;
        var definition = UnitDefinitionCatalog.Get(id);
        var unit = new Infantry(FixedVector2.FromPixels(x * 32, y * 32), definition.MaximumHitPoints, owner, id, definition.SpriteId);
        unit.RestorePersistentState(new Guid(identity + 1, 0, 0, new byte[8]));
        match.State.Map.AddEntity(unit);
        return unit;
    }

    /// <summary>Gets the independent manager attached to this match.</summary>
    private static CombatManager Manager(HeadlessMatch match) => ((CombatPlayer)match.ComputerPlayers.Single()).Manager;

    /// <summary>Registers once while keeping the default Neon factory unchanged.</summary>
    private static CombatFactory Register()
    {
        var factory = new CombatFactory();
        PlayerAiCatalog.Register(factory);
        return factory;
    }

    /// <summary>Test factory loading the actual selected checkpoint.</summary>
    private sealed class CombatFactory : IPlayerAiFactory
    {
        public string Id => "neon-combat-regression-tests";
        public string DisplayName => Id;
        /// <inheritdoc/>
        public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) => new CombatPlayer(setup,
            NeuralCombatModel.Load(Path.Combine(AppContext.BaseDirectory, "NN2", "combat.json")));
    }

    /// <summary>Routes the ownership test through the production Neon factory and all its managers.</summary>
    private sealed class NormalCombatFactory : IPlayerAiFactory
    {
        public string Id => "neon-combat-command-ownership-test";
        public string DisplayName => Id;
        /// <inheritdoc/>
        public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) =>
            new NeonPlayerAiFactory(NeonModelBundle.Load(Path.Combine(AppContext.BaseDirectory, "NN2", "bundle-nn3.json")))
                .Create(setup, configurationId);
    }

    /// <summary>Uses the real manager with one deliberately reserved construction-clearance unit.</summary>
    private sealed class CombatPlayer(AiPlayerSetup setup, NeuralCombatModel model) : IPlayerAi
    {
        public int PlayerId => setup.PlayerId;
        public AiSkillProfile Profile => AiSkillProfile.FromSkill(setup.Skill);
        public CombatManager Manager { get; } = new(model, id => id == new Guid(778, 0, 0, new byte[8]));
        /// <inheritdoc/>
        public void Prepare(AiWorldView world) => Manager.Prepare(world);
        /// <inheritdoc/>
        public void Think(AiWorldView world, AiCommandIssuer commands) => Manager.Decide(world, commands);
    }
}
