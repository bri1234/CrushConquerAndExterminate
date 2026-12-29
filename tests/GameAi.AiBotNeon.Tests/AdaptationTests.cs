using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Learning;
using GameAi.AiBotNeon.Placement;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Exercises adaptation evidence, broader alternatives and temporal memory using permitted engine observations.</summary>
public sealed class AdaptationTests
{
    /// <summary>Learning is bounded, forgets old evidence and round-trips independently for each player.</summary>
    [Fact]
    public void OutcomeMemoryIsBoundedAndDecays()
    {
        var memory = new ActionExperience();
        for (int i = 0; i < 200; i++) memory.Record($"context:{i}", i, -1);
        Assert.Equal(128, memory.SaveState().GetProperty("Entries").EnumerateObject().Count());
        Assert.Equal(0, memory.Correction("context:0", 200));
        double value = memory.Correction("context:199", 199);
        Assert.InRange(value, -0.5, 0);
        Assert.Equal(value / 2, memory.Correction("context:199", 2599), 12);
        var restored = new ActionExperience();
        restored.RestoreState(memory.SaveState());
        for (int i = 200; i < 210; i++)
        {
            memory.Record($"context:{i}", 200, 1);
            restored.Record($"context:{i}", 200, 1);
        }
        Assert.Equal(memory.SaveState().GetRawText(), restored.SaveState().GetRawText());
        restored.Enabled = false;
        Assert.Equal(0, restored.Correction("context:209", 200));
        Assert.Throws<ArgumentOutOfRangeException>(() => memory.Record("invalid", 0, double.NaN));
    }

    /// <summary>An observed damage event changes the temporal features and survives continuation.</summary>
    [Fact]
    public void RecentDamageTriggersReevaluationAndSurvivesSave()
    {
        var match = Create();
        var own = Add(match, 1, 40, 40);
        var situation = new CombatSituation();
        Inspect(match, world => situation.Observe(world));
        foreach (var entity in match.State.Map.Entities.OfType<DamageableEntity>().Where(entity => entity.OwnerId == 1))
            entity.ApplyDamage(entity.MaximumHitPoints / 2);
        Inspect(match, world => Assert.True(situation.Observe(world)));
        Assert.True(situation.RecentDamage > 0);
        var restored = new CombatSituation();
        restored.RestoreState(situation.SaveState());
        match.AdvanceTick();
        Inspect(match, world => { situation.Observe(world); restored.Observe(world); });
        Assert.Equal(situation.SaveState().GetRawText(), restored.SaveState().GetRawText());
    }

    /// <summary>Damage during one group engagement produces one negative correction, including after save/load.</summary>
    [Fact]
    public void EngagementCreditsOneWindowAndPreservesPendingEvidence()
    {
        var match = Create();
        var own = Add(match, 1, 40, 40);
        var enemy = Add(match, 2, 58, 40);
        var learning = new CombatLearning();
        var choice = Attack(enemy);
        Inspect(match, world => learning.Track(world, [world.OwnUnitObservations.Single(unit => unit.Id == own.Id)], choice));
        own.ApplyDamage(own.MaximumHitPoints / 2);
        Inspect(match, world => learning.Observe(world));
        var restored = new CombatLearning();
        restored.RestoreState(learning.SaveState());
        learning.Finish(240);
        restored.Finish(240);
        Assert.Equal(1, learning.Experience.Outcomes);
        Assert.True(learning.Correction(choice, 240) < 0);
        Assert.Equal(learning.SaveState().GetRawText(), restored.SaveState().GetRawText());
        learning.Finish(480);
        Assert.Equal(1, learning.Experience.Outcomes);
    }

    /// <summary>A contact removed without an observed destruction cannot earn a kill reward.</summary>
    [Fact]
    public void DisappearingEnemyDoesNotBecomeAReward()
    {
        var match = Create();
        var own = Add(match, 1, 40, 40);
        var enemy = Add(match, 2, 58, 40);
        var learning = new CombatLearning();
        var choice = Attack(enemy);
        Inspect(match, world => learning.Track(world, [world.OwnUnitObservations.Single(unit => unit.Id == own.Id)], choice));
        match.State.Map.RemoveEntity(enemy);
        Inspect(match, world => learning.Observe(world));
        learning.Finish(240);
        Assert.Equal(0, learning.Correction(choice, 240));
        Assert.Equal(1, learning.Experience.Outcomes);
    }

    /// <summary>A higher-priority reservation discards ambiguous engagement evidence.</summary>
    [Fact]
    public void ReservedEngagementIsCancelled()
    {
        var match = Create();
        var own = Add(match, 1, 40, 40);
        var enemy = Add(match, 2, 58, 40);
        var learning = new CombatLearning();
        Inspect(match, world =>
        {
            learning.Track(world, [world.OwnUnitObservations.Single(unit => unit.Id == own.Id)], Attack(enemy));
            learning.Observe(world, _ => true);
        });
        learning.Finish(240);
        Assert.False(learning.Pending);
        Assert.Equal(0, learning.Experience.Outcomes);
    }

    /// <summary>Economic opportunities remain available even with many closer infantry contacts.</summary>
    [Fact]
    public void TargetMenuIncludesDistantEconomyAndRalliesCoverAllSides()
    {
        var match = Create();
        for (int i = 0; i < 12; i++) Add(match, 2, 50 + i % 4, 40 + i / 4);
        int id = GameEconomyDefinitions.Capture().Roles[BuildOrderRoles.PowerStation];
        var station = NeonTestMatch.CreateBuilding(id, 80, 80, ownerId: 2);
        match.State.Map.AddEntity(station);
        Inspect(match, world =>
        {
            var targets = CombatTargets.Select(world, world.VisibleEnemyUnitObservations.Cast<IAiObservation>()
                .Concat(world.VisibleEnemyStructureObservations).ToArray(), FixedVector2.FromPixels(40 * 32, 40 * 32));
            Assert.Contains(targets, target => target.Id == station.Id);
            Assert.InRange(targets.Count, 1, 12);
            var sites = RallySites.Create(world, new Point(48, 48)).ToArray();
            Assert.Contains(sites, point => point.X < 48);
            Assert.Contains(sites, point => point.Y < 48);
            Assert.Contains(sites, point => point.X > 48);
            Assert.Contains(sites, point => point.Y > 48);
            Assert.Equal(sites.Length, sites.Distinct().Count());
        });
    }

    /// <summary>A compact group cannot choose an ineffective move to the approach it already occupies.</summary>
    [Fact]
    public void ReachedApproachDoesNotOfferAnotherMarch()
    {
        var match = Create();
        var own = Add(match, 1, 40, 40);
        var enemy = Add(match, 2, 42, 40);
        Inspect(match, world =>
        {
            var unit = world.OwnUnitObservations.Single(unit => unit.Id == own.Id);
            var choices = CombatCandidates.Create(world, [unit], unit.Position, null, new Dictionary<Guid, int>());
            Assert.Contains(choices, choice => choice.Target == enemy.Id && choice.Action == CombatAction.AttackUnit);
            Assert.DoesNotContain(choices, choice => choice.Target == enemy.Id && choice.Action == CombatAction.Move);
        });
    }

    /// <summary>Creates a detached legal attack description for controlled outcome attribution.</summary>
    private static CombatChoice Attack(MobileEntity enemy) => new(CombatAction.AttackUnit, enemy.Id, enemy.Position,
        new double[CombatFeatures.Count]);

    /// <summary>Uses a passive simulation so no policy overwrites the tested accepted engagement.</summary>
    private static HeadlessMatch Create()
    {
        var level = new GameLevel(new GameMap(96, 96));
        level.AddStartPosition(new StartPosition { PosX = 20 * 32, PosY = 20 * 32 });
        level.AddStartPosition(new StartPosition { PosX = 80 * 32, PosY = 80 * 32 });
        return HeadlessMatch.Create(new HeadlessMatchSetup(level,
            [new HeadlessPlayerSetup(1, GameSpriteFaction.Remnants, 1), new HeadlessPlayerSetup(2, GameSpriteFaction.Remnants, 2)])
        { FogOfWarMode = MultiplayerFogOfWarMode.Off, StartingForce = HeadlessStartingForce.DeployedBase, RandomSeed = 71919,
            StartPositionIndices = new Dictionary<int, int> { [1] = 0, [2] = 1 } });
    }

    /// <summary>Adds one real combat unit outside the starting camps.</summary>
    private static MobileEntity Add(HeadlessMatch match, int owner, int x, int y)
    {
        int id = GameEconomyDefinitions.Capture().Roles[BuildOrderRoles.InfantryType1];
        var definition = UnitDefinitionCatalog.Get(id);
        var unit = new Infantry(FixedVector2.FromPixels(x * 32, y * 32), definition.MaximumHitPoints, owner, id, definition.SpriteId);
        match.State.Map.AddEntity(unit);
        return unit;
    }

    /// <summary>Limits world access to one permitted, short-lived decision scope.</summary>
    private static void Inspect(HeadlessMatch match, Action<AiWorldView> inspect)
    {
        var scope = new AiDecisionScope();
        try { inspect(new AiWorldView(match.State, match.State.Production.Players[1], scope)); }
        finally { scope.Invalidate(); }
    }
}
