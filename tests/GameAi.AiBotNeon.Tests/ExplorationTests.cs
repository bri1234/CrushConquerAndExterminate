using System.Text.Json;
using GameAi.AiBotNeon.Exploration;
using GameAi.AiBotNeon.Models;
using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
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

/// <summary>Checks spatial visibility boundaries, reachability and strict model contracts in real worlds.</summary>
public sealed class ExplorationTests
{
    /// <summary>A scout trapped among vehicles yields to another infantryman, even across a save.</summary>
    [Fact]
    public void BlockedScoutRotatesAndBecomesEligibleAgain()
    {
        var match = Create(fog: true, motorized: true);
        var manager = Player(match).Manager;
        var infantry = match.State.Map.Entities.OfType<Infantry>().Where(unit => unit.OwnerId == 1)
            .OrderBy(unit => unit.Id).ToArray();
        var first = infantry[0];
        var second = infantry[1].Id;
        var origin = first.Position;
        var menus = new List<Guid[]>();
        manager.DecisionOverride = (choices, selected) =>
        {
            var scouts = choices.Where(c => c.Unit.HasValue && !c.Group).ToArray();
            if (scouts.Length == 0) return selected;
            menus.Add(scouts.Select(c => c.Unit!.Value).Distinct().ToArray());
            if (menus.Count > 1) return selected;
            return Enumerable.Range(0, choices.Count).First(i => choices[i].Unit == first.Id &&
                GameAi.AiBotNeon.Combat.CombatCandidates.Distance(origin, choices[i].Destination) > 5);
        };

        match.AdvanceTick();
        Assert.Contains(first.Id, Assert.Single(menus));
        var beforeBlock = manager.SaveState();
        while (menus.Count == 1 && match.CurrentTick < 200)
        {
            first.Position = origin;
            first.RestoreMovementState(first.Destination, FixedVector2.Zero, [], 150);
            match.AdvanceTick();
        }
        Assert.Equal(2, menus.Count);
        Assert.Equal(second, Assert.Single(menus[1]));
        var saved = manager.SaveState();
        manager.RestoreState(beforeBlock);
        manager.RestoreState(saved);
        Assert.Equal(saved.GetRawText(), manager.SaveState().GetRawText());
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => menus.Count >= 3, match.CurrentTick + 200));
        Assert.DoesNotContain(first.Id, menus[2]);
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => menus[^1].Contains(first.Id), match.CurrentTick + 1400));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Outmatched motorized forces stay available for defense against observed threats.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GroupScoutingRespectsObservedStrength(bool motorized)
    {
        var match = Create(motorized: motorized);
        for (int i = 0; i < 6; i++) Add(match, 2, 68 + i, 70, 20001 + i);
        var choices = new List<ExplorationChoice>();
        Player(match).Manager.DecisionObserver = (menu, _) => choices.AddRange(menu);
        match.AdvanceTick();
        Assert.Empty(match.CreateResult().AiFailures);
        Assert.Equal(!motorized, choices.Any(choice => choice.Group));
    }

    /// <summary>A network that always ties on waiting eventually tries a safe reachable replacement source.</summary>
    [Fact]
    public void ExhaustedIncomeBreaksPersistentWaitingAndSurvivesSave()
    {
        var match = Create();
        var manager = Player(match).Manager;
        for (int tick = 0; tick < 600; tick++) match.AdvanceTick();
        Assert.Null(manager.SelectedSource);
        var saved = manager.SaveState();
        manager.RestoreState(saved);
        Assert.Equal(saved.GetRawText(), manager.SaveState().GetRawText());
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => manager.SelectedSource == SourceId, 1600));
        Assert.True(manager.Experience.Outcomes > 0);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Observing a selected source never requests a position inside its future construction footprint.</summary>
    [Fact]
    public void SourceObserverLeavesExtractorFootprintFree()
    {
        var match = Create();
        bool checkedSource = false;
        Player(match).Observer = world =>
        {
            int extractor = GameEconomyDefinitions.Capture().Roles[BuildOrderRoles.OilExtractor];
            var bounds = GameAi.BuildingPlacement.Common.BuildingSiteChecker.GetBounds(extractor, new(56, 26));
            bounds.Inflate(1, 1);
            var choices = ExplorationCandidates.Scouts(world, new EnemyKnowledge(), world.OwnUnitObservations,
                new Dictionary<Microsoft.Xna.Framework.Point, int>(), 0, null, new Dictionary<Microsoft.Xna.Framework.Point, int>(), SourceId);
            var observers = choices.Where(choice => choice.Features[ExplorationFeatures.ObserveSource] == 1).ToArray();
            Assert.NotEmpty(observers);
            Assert.All(observers, choice => Assert.False(bounds.Contains(GameCoreLib.Ai.Support.AiGeometry.GetCell(choice.Destination))));
            checkedSource = true;
        };
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => checkedSource, 40));
    }

    /// <summary>Scouting becomes urgent before the last owned oil source is empty.</summary>
    [Fact]
    public void LowOilTriggersEarlyReplacementSearch()
    {
        var match = Create();
        var source = match.State.Map.Entities.OfType<OilPatch>().Single();
        source.RestoreOilState(2000, false);
        int extractor = GameEconomyDefinitions.Capture().Roles[BuildOrderRoles.OilExtractor];
        var building = NeonTestMatch.CreateBuilding(extractor, 56, 26);
        building.RestoreOilState(2000, false);
        match.State.Map.AddEntity(building);
        source.RestoreOccupancy(building.Id);
        double need = 0;
        Player(match).Observer = world => need = ExplorationCandidates.IncomeNeed(world);
        NeonTestMatch.AdvanceUntil(match, () => match.CurrentTick >= 21, 21);
        Assert.InRange(need, 0.4, 0.6);
        Assert.True(source.OilContent > 0);
    }

    /// <summary>A failed source is excluded only during its bounded retry interval.</summary>
    [Fact]
    public void SourcePostponementExpires()
    {
        var match = Create();
        bool checkedSource = false;
        Player(match).Observer = world =>
        {
            var definitions = GameEconomyDefinitions.Capture();
            var knowledge = new EnemyKnowledge();
            Assert.DoesNotContain(ExplorationCandidates.Sources(world, knowledge, definitions, null, 0,
                new Dictionary<Guid, int> { [SourceId] = world.CurrentTick + 100 }), choice => choice.Source == SourceId);
            Assert.Contains(ExplorationCandidates.Sources(world, knowledge, definitions, null, 0,
                new Dictionary<Guid, int> { [SourceId] = world.CurrentTick }), choice => choice.Source == SourceId);
            checkedSource = true;
        };
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => checkedSource, 40));
    }

    /// <summary>Changing only hidden enemy positions/counts cannot change spatial inputs, candidates or selections.</summary>
    [Fact]
    public void HiddenEnemyChangesLeaveDecisionsIdentical()
    {
        var first = Create(fog: true);
        var second = Create(fog: true);
        Add(second, 2, 84, 84, 991);
        Add(second, 2, 88, 82, 992);
        var a = Capture(first);
        var b = Capture(second);
        for (int tick = 0; tick < 400; tick++) { first.AdvanceTick(); second.AdvanceTick(); }
        Assert.NotEmpty(a);
        Assert.Equal(a, b);
        Assert.Empty(Player(first).Manager.Knowledge.Contacts);
        Assert.Empty(Player(second).Manager.Knowledge.Contacts);
        Assert.Empty(Player(first).Manager.Knowledge.SearchContacts);
        Assert.Empty(Player(second).Manager.Knowledge.SearchContacts);
        Assert.Empty(first.CreateResult().AiFailures);
        Assert.Empty(second.CreateResult().AiFailures);
    }

    /// <summary>Old mobile sightings remain revisitable across saves, but expire as threats and disappear when disproven.</summary>
    [Fact]
    public void ExpiredMobileThreatRetainsOnlyAnUnconfirmedSearchPosition()
    {
        var match = Create(fog: true);
        var knowledge = Player(match).Manager.Knowledge;
        Guid enemyId = new(99001, 0, 0, new byte[8]);
        int extractorId = GameAi.BuildingPlacement.Common.CampBuildingSet.Resolve(GameSpriteFaction.Remnants).MobileOilExtractorDefinitionId;
        var definition = UnitDefinitionCatalog.Get(extractorId);
        var enemy = new Vehicle(FixedVector2.FromPixels(72 * 32, 50 * 32), definition.MaximumHitPoints, 2, extractorId, definition.SpriteId);
        enemy.RestorePersistentState(enemyId);
        match.State.Map.AddEntity(enemy);
        var scout = match.State.Map.Entities.OfType<Infantry>().Single(unit => unit.Id == new Guid(10001, 0, 0, new byte[8]));
        scout.Position = FixedVector2.FromPixels(70 * 32, 50 * 32);
        for (int tick = 0; tick < 25; tick++) match.AdvanceTick();
        Assert.Contains(knowledge.Contacts, contact => contact.Id == enemyId);

        foreach (var unit in match.State.Map.Entities.OfType<MobileEntity>().Where(unit => unit.OwnerId == 1).ToArray())
            match.State.Map.RemoveEntity(unit);
        for (int tick = 0; tick < 2500; tick++) match.AdvanceTick();
        Assert.DoesNotContain(knowledge.Contacts, contact => contact.Id == enemyId);
        Assert.Contains(knowledge.SearchContacts, contact => contact.Id == enemyId);

        var restored = new EnemyKnowledge();
        restored.RestoreState(knowledge.SaveState());
        Player(match).Observer = world => restored.Observe(world);
        for (int tick = 0; tick < 25; tick++) match.AdvanceTick();
        Assert.DoesNotContain(restored.Contacts, contact => contact.Id == enemyId);
        Assert.Contains(restored.SearchContacts, contact => contact.Id == enemyId);

        enemy.Position = FixedVector2.FromPixels(90 * 32, 90 * 32);
        match.State.Map.AddEntity(scout);
        scout.Position = FixedVector2.FromPixels(70 * 32, 50 * 32);
        for (int tick = 0; tick < 25; tick++) match.AdvanceTick();
        Assert.DoesNotContain(restored.SearchContacts, contact => contact.Id == enemyId);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A distant visible land patch is offered, but a closed terrain barrier removes it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DistantSourcesRequireActualLandReachability(bool cliff)
    {
        var match = Create(cliff: cliff);
        var choices = new List<ExplorationChoice>();
        Player(match).Manager.DecisionObserver = (candidates, _) => choices.AddRange(candidates);
        match.AdvanceTick();
        Assert.Equal(!cliff, choices.Any(choice => choice.Source == SourceId));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Exploration exposes multiple reachable frontier/assignment alternatives without querying unseen entities.</summary>
    [Fact]
    public void FogOffersReachableScoutAssignments()
    {
        var match = Create(fog: true);
        var choices = new List<ExplorationChoice>();
        Player(match).Manager.DecisionObserver = (candidates, _) => choices.AddRange(candidates);
        match.AdvanceTick();
        Assert.True(choices.Count(choice => choice.Action == ExplorationAction.Scout) > 1);
        Assert.Equal(2, choices.Where(choice => choice.Unit is not null).Select(choice => choice.Unit).Distinct().Count());
        Assert.Contains(choices, choice => choice.Features[ExplorationFeatures.Information] > 0);
    }

    /// <summary>Arrival is measured against the actual approach point, preventing endless reacquisition before combat handoff.</summary>
    [Fact]
    public void ArrivedSearchGroupIsNotOfferedAgain()
    {
        var match = Create();
        Add(match, 1, 68, 80, 20001);
        Add(match, 1, 70, 80, 20002);
        IReadOnlyList<ExplorationChoice>? choices = null;
        FixedVector2? approach = null;
        Player(match).Observer = world =>
        {
            var knowledge = new EnemyKnowledge();
            knowledge.Observe(world);
            var group = world.OwnUnitObservations.Where(unit => unit.Id == new Guid(20001, 0, 0, new byte[8]) ||
                unit.Id == new Guid(20002, 0, 0, new byte[8])).ToArray();
            approach = GameAi.AiBotNeon.Combat.CombatCandidates.Reach(world, group[0],
                world.VisibleEnemyStructureObservations.Single().Position);
            choices = ExplorationCandidates.Scouts(world, knowledge, [], new Dictionary<Microsoft.Xna.Framework.Point, int>(),
                0, null, new Dictionary<Microsoft.Xna.Framework.Point, int>(), group: group);
        };
        match.AdvanceTick();
        Assert.NotNull(choices);
        Assert.NotNull(approach);
        Assert.DoesNotContain(choices, choice => choice.Group && choice.Destination == approach);
    }

    /// <summary>Accepted extraction work keeps its chosen source even when the next policy evaluation would prefer waiting.</summary>
    [Fact]
    public void CommittedSourceSurvivesPolicyChanges()
    {
        var match = Create();
        var manager = Player(match).Manager;
        manager.TrainingPolicy = choices => Math.Max(0, choices.ToList().FindIndex(choice => choice.Source == SourceId));
        match.AdvanceTick();
        Assert.Equal(SourceId, manager.SelectedSource);
        manager.CommitSource(match.CurrentTick);
        manager.TrainingPolicy = _ => 0;
        for (int tick = 0; tick < 400; tick++) match.AdvanceTick();
        Assert.Equal(SourceId, manager.SelectedSource);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A previously seen source can be revisited under fog, but hidden patches cannot authorize deployment.</summary>
    [Fact]
    public void SourceMemorySurvivesFogWithoutGrantingHiddenDeployment()
    {
        var match = Create(fog: true);
        var manager = Player(match).Manager;
        var unit = match.State.Map.Entities.OfType<Infantry>().Single(unit => unit.Id == new Guid(10001, 0, 0, new byte[8]));
        foreach (int x in new[] { 54, 46, 38, 30 })
        {
            unit.Position = FixedVector2.FromPixels(x * 32, 26 * 32);
            for (int tick = 0; tick < 80; tick++) match.AdvanceTick();
        }
        Assert.Contains(manager.KnownSources, source => source.Id == SourceId);
        bool observed = false;
        Player(match).Observer = world =>
        {
            Assert.DoesNotContain(world.VisibleOilPatchObservations, source => source.Id == SourceId);
            var definitions = GameEconomyDefinitions.Capture();
            Assert.DoesNotContain(ExplorationCandidates.Sources(world, manager.Knowledge, definitions, null, 0), choice => choice.Source == SourceId);
            var scouts = world.OwnUnitObservations.Where(candidate => candidate.Id == unit.Id).ToArray();
            var choices = ExplorationCandidates.Scouts(world, manager.Knowledge, scouts,
                new Dictionary<Microsoft.Xna.Framework.Point, int>(), 0, null, new Dictionary<Microsoft.Xna.Framework.Point, int>(), knownSources: manager.KnownSources);
            Assert.Contains(choices, choice => choice.Features[ExplorationFeatures.ObserveSource] == 1);
            observed = true;
        };
        for (int tick = 0; tick < 40; tick++) match.AdvanceTick();
        Assert.True(observed);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Model reload preserves scores and rejects changed schemas and nonfinite inputs.</summary>
    [Fact]
    public void ModelRoundTripAndInputValidation()
    {
        var model = Model();
        string path = Path.Combine(Path.GetTempPath(), "neon-spatial-" + Guid.NewGuid() + ".json");
        try
        {
            model.Save(path);
            var loaded = NeuralExplorationModel.Load(path);
            Assert.Equal(model.Score(new double[20]), loaded.Score(new double[20]));
            Assert.Throws<ArgumentException>(() => loaded.Score([double.NaN, .. new double[19]]));
            File.WriteAllText(path, File.ReadAllText(path).Replace(NeuralExplorationModel.Encoder, "changed"));
            Assert.Throws<InvalidDataException>(() => NeuralExplorationModel.Load(path));
        }
        finally { File.Delete(path); }
    }

    private static readonly Guid SourceId = new(50001, 0, 0, new byte[8]);

    /// <summary>Builds a zero-weight model so observations can be compared without runtime movement.</summary>
    private static NeuralExplorationModel Model() => new(2, new double[DenseRankingNetwork.WeightCount(2, 20)], 5252);

    /// <summary>Creates two identical scouts and a source farther than the former local radius.</summary>
    private static HeadlessMatch Create(bool fog = false, bool cliff = false, bool motorized = false)
    {
        var factory = new SpatialFactory(motorized);
        PlayerAiCatalog.Register(factory);
        var level = new GameLevel(new GameMap(96, 96));
        level.AddStartPosition(new StartPosition { PosX = 20 * 32, PosY = 20 * 32 });
        level.AddStartPosition(new StartPosition { PosX = 80 * 32, PosY = 80 * 32 });
        level.Map.AddEntity(new OilPatch(FixedVector2.FromPixels(56 * 32, 26 * 32), 0, 16, SourceId));
        if (cliff) for (int y = 0; y < 96; y++) level.Map.Tiles[44, y].Terrain = TerrainAttribute.CliffSouth;
        var match = HeadlessMatch.Create(new HeadlessMatchSetup(level,
            [new HeadlessPlayerSetup(1, GameSpriteFaction.Remnants, 1, aiSelection: new(factory.Id)),
                new HeadlessPlayerSetup(2, GameSpriteFaction.Remnants, 2)])
        { RandomSeed = 5252, StartingForce = HeadlessStartingForce.DeployedBase,
            FogOfWarMode = fog ? MultiplayerFogOfWarMode.LineOfSight : MultiplayerFogOfWarMode.Off,
            StartPositionIndices = new Dictionary<int, int> { [1] = 0, [2] = 1 } });
        Add(match, 1, 30, 30, 10001);
        Add(match, 1, 32, 30, 10002);
        return match;
    }

    /// <summary>Adds a deterministic real infantry entity without exposing it directly to the policy.</summary>
    private static void Add(HeadlessMatch match, int owner, int x, int y, int identity)
    {
        int id = GameEconomyDefinitions.Capture().Resolve(BuildOrderRoles.InfantryType1)!.Id;
        var definition = UnitDefinitionCatalog.Get(id);
        var unit = new Infantry(FixedVector2.FromPixels(x * 32, y * 32), definition.MaximumHitPoints, owner, id, definition.SpriteId);
        unit.RestorePersistentState(new Guid(identity, 0, 0, new byte[8]));
        match.State.Map.AddEntity(unit);
    }

    /// <summary>Serializes every candidate and score, including assignment and source identities.</summary>
    private static List<string> Capture(HeadlessMatch match)
    {
        var records = new List<string>();
        var manager = Player(match).Manager;
        manager.DecisionObserver = (choices, selected) => records.Add(JsonSerializer.Serialize(new { choices, selected, manager.LastScores }));
        return records;
    }

    /// <summary>Returns the isolated per-player controller.</summary>
    private static SpatialPlayer Player(HeadlessMatch match) => (SpatialPlayer)match.ComputerPlayers.Single();

    /// <summary>Uses a unique registration without changing the ordinary factory.</summary>
    private sealed class SpatialFactory(bool motorized) : IPlayerAiFactory
    {
        public string Id { get; } = "nn5-test-" + Guid.NewGuid().ToString("N");
        public string DisplayName => Id;
        /// <inheritdoc/>
        public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) => new SpatialPlayer(setup, motorized);
    }

    /// <summary>Runs only spatial control to isolate information-flow and pathfinding regressions.</summary>
    private sealed class SpatialPlayer(AiPlayerSetup setup, bool motorized) : IPlayerAi
    {
        public int PlayerId => setup.PlayerId;
        public AiSkillProfile Profile => AiSkillProfile.FromSkill(setup.Skill);
        public ExplorationManager Manager { get; } = new(Model(), new(), _ => false, motorized);
        public Action<AiWorldView>? Observer { get; set; }
        /// <inheritdoc/>
        public void Prepare(AiWorldView world) => Manager.Prepare(world);
        /// <inheritdoc/>
        public void Think(AiWorldView world, AiCommandIssuer commands)
        {
            Observer?.Invoke(world);
            Manager.Decide(world, commands);
        }
    }
}
