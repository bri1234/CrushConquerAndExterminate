/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Perception;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies what Argon's world model remembers and derives about the enemy and the map.</summary>
public sealed class PerceptionTests
{
    /// <summary>The player of the passive opponent in <see cref="ArgonTestMatch"/>.</summary>
    private const int EnemyPlayerId = ArgonPlayerId + 1;

    /// <summary>The start tile of the passive opponent in <see cref="ArgonTestMatch"/>.</summary>
    private static readonly Point EnemyStart = new(100, 100);

    /// <summary>A corner far from both starts that nobody sees.</summary>
    private static readonly Point HiddenCorner = new(120, 8);

    /// <summary>Under fog the enemy start is unknown at first; without fog its starting units mark it occupied.</summary>
    [Fact]
    public void EnemyStartIsUnknownUnderFogAndOccupiedWithoutFog()
    {
        EnemyStartPosition fogged = Assert.Single(Model(Create(fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight)).EnemyStarts);
        EnemyStartPosition open = Assert.Single(Model(Create()).EnemyStarts);

        Assert.Equal(EnemyPlayerId, fogged.PlayerId);
        Assert.Equal(EnemyStart, fogged.Tile);
        Assert.Equal(StartPositionStatus.Unknown, fogged.Status);
        Assert.Null(fogged.LastSeenTick);
        Assert.Equal(StartPositionStatus.Occupied, open.Status);
        Assert.NotNull(open.LastSeenTick);
    }

    /// <summary>A visible enemy start is empty while the enemy is away from it and occupied again when it returns.</summary>
    [Fact]
    public void EnemyStartStatusFollowsTheSightings()
    {
        HeadlessMatch match = Create(fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
        MobileEntity[] enemies = [.. match.State.Map.Entities.OfType<MobileEntity>().Where(unit => unit.OwnerId == EnemyPlayerId)];
        foreach (MobileEntity enemy in enemies)
        {
            enemy.Position = AiGeometry.GetPosition(HiddenCorner);
        }

        AddVehicle(match, ArgonPlayerId, EnemyStart);
        AdvanceUntilObserved(match);

        EnemyStartPosition empty = Assert.Single(Model(match).EnemyStarts);
        Assert.Equal(StartPositionStatus.Empty, empty.Status);
        Assert.Equal(Model(match).Current!.Tick, empty.LastSeenTick);

        enemies[0].Position = AiGeometry.GetPosition(new Point(EnemyStart.X + 3, EnemyStart.Y));
        AdvanceUntilObserved(match);

        Assert.Equal(StartPositionStatus.Occupied, Assert.Single(Model(match).EnemyStarts).Status);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// A unit that vanishes from sight keeps counting toward the enemy's strength with a stale position, and is
    /// forgotten three minutes after it was last seen.
    /// </summary>
    [Fact]
    public void UnseenUnitIsMarkedStaleAndForgottenAfterThreeMinutes()
    {
        HeadlessMatch match = Create(fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
        Vehicle enemy = AddVehicle(match, EnemyPlayerId, NextToOwnUnit(match));
        AdvanceDecision(match);

        RememberedUnit seen = Remembered(match, enemy.Id)!;
        Assert.False(seen.IsPositionStale);
        Assert.Equal(Model(match).Current!.Tick, seen.LastSeenTick);
        Assert.True(Model(match).EnemyStrength.GroundUnits.AgainstGround >= CombatPower.Of(seen, againstAir: false));
        Assert.True(CombatPower.Of(seen, againstAir: false) > 0);

        // A unit moved away would drive back to its destination, so the test takes it off the map instead.
        match.State.Map.RemoveEntity(enemy);
        AdvanceDecision(match);

        RememberedUnit stale = Remembered(match, enemy.Id)!;
        Assert.True(stale.IsPositionStale);
        Assert.Equal(seen.Position, stale.Position);
        Assert.Equal(seen.LastSeenTick, stale.LastSeenTick);

        while (Model(match).Current!.Tick + Player(match).Profile.ThinkIntervalTicks - seen.LastSeenTick <=
            EnemyUnitMemory.ForgetTicks)
        {
            AdvanceDecision(match);
        }

        Assert.NotNull(Remembered(match, enemy.Id));
        AdvanceDecision(match);

        Assert.Null(Remembered(match, enemy.Id));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A unit whose destruction in combat was witnessed is forgotten at once.</summary>
    [Fact]
    public void WitnessedDestructionForgetsTheUnit()
    {
        HeadlessMatch match = Create(fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
        Vehicle enemy = AddVehicle(match, EnemyPlayerId, NextToOwnUnit(match));
        AdvanceDecision(match);
        Assert.NotNull(Remembered(match, enemy.Id));

        // Only a kill in combat counts as witnessed, so Argon's camp defense fires the last shot.
        enemy.ApplyDamage(enemy.HitPoints - 1);
        for (int decision = 0; decision < 50 && !enemy.IsDestroyed; decision++)
        {
            AdvanceDecision(match);
        }

        Assert.True(enemy.IsDestroyed);
        AdvanceUntilObserved(match);

        Assert.Contains(enemy.Id, Model(match).Current!.ObservedDestroyedEntityIds);
        Assert.Null(Remembered(match, enemy.Id));
    }

    /// <summary>Armed structures count in the terrain region they stand in, and armed units by their kind.</summary>
    [Fact]
    public void StrengthCountsStructuresPerRegionAndUnitsByKind()
    {
        HeadlessMatch match = Create();
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(
            CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids).GuardTowerDefinitionId);
        Point towerTile = new(EnemyStart.X, EnemyStart.Y - 8);
        var tower = new Tower(AiGeometry.GetPosition(towerTile), definition.MaximumHitPoints,
            EnemyPlayerId, definition.Id, definition.SpriteId, (TowerKind)(definition.Id - 103))
        {
            State = StructureState.Operational,
        };
        match.State.Map.AddEntity(tower);
        AdvanceDecision(match);

        WorldModel model = Model(match);
        EnemyStrengthEstimate strength = model.EnemyStrength;
        RememberedStructure remembered = Assert.Single(model.EnemyStructures, structure => structure.Id == tower.Id);
        int regionId = model.Regions!.GetRegionId(towerTile.X, towerTile.Y);
        int towerPower = CombatPower.Of(CombatDefinitionCatalog.Get(definition.Id), remembered.HitPoints, againstAir: false);

        Assert.True(regionId > 0);
        Assert.True(towerPower > 0);
        Assert.Equal(towerPower, strength.GetStructures(regionId).AgainstGround);
        Assert.Equal(strength.GetStructures(regionId), strength.Structures);
        Assert.Equal(default, strength.GetStructures(regionId + 1));
        Assert.Equal(model.EnemyUnits.Where(unit => unit.Kind != ProductionProductKind.Aircraft)
            .Sum(unit => CombatPower.Of(unit, againstAir: false)), strength.GroundUnits.AgainstGround);
        Assert.True(strength.GroundUnits.AgainstGround > 0);
        Assert.Equal(default, strength.Aircraft);
    }

    /// <summary>
    /// Every region gets spread sample tiles, and each sample remembers the last decision in which it was visible.
    /// </summary>
    [Fact]
    public void ExplorationRemembersWhenEachSampleWasVisible()
    {
        HeadlessMatch match = Create(fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight, cliff: true);
        AdvanceDecision(match);

        WorldModel model = Model(match);
        ExplorationMap exploration = model.Exploration!;
        int tick = model.Current!.Tick;
        Assert.Equal(model.Regions!.Regions.Count, exploration.RegionCount);
        Assert.True(exploration.RegionCount >= 2);

        int visibleSamples = 0;
        int unseenSamples = 0;
        foreach (var region in model.Regions.Regions)
        {
            IReadOnlyList<Point> samples = exploration.GetSamples(region.Id);
            Assert.InRange(samples.Count, 1, ExplorationMap.SamplesPerRegion);
            Assert.Equal(region.CenterTile, samples[0]);
            Assert.Equal(samples.Count, samples.Distinct().Count());
            for (int index = 0; index < samples.Count; index++)
            {
                Assert.Equal(region.Id, model.Regions.GetRegionId(samples[index].X, samples[index].Y));
                bool isVisible = match.State.FogOfWar.GetTileState(ArgonPlayerId, samples[index].X, samples[index].Y) ==
                    FogOfWarTileState.Visible;
                int? lastSeen = exploration.GetLastSeenTick(region.Id, index);
                Assert.Equal(isVisible, lastSeen == tick);
                visibleSamples += isVisible ? 1 : 0;
                unseenSamples += lastSeen is null ? 1 : 0;
            }

            bool hasUnseenSample = Enumerable.Range(0, samples.Count)
                .Any(index => exploration.GetLastSeenTick(region.Id, index) is null);
            Assert.Equal(hasUnseenSample, exploration.GetLastSeenTick(region.Id) is null);
        }

        Assert.True(visibleSamples > 0);
        Assert.True(unseenSamples > 0);
    }

    /// <summary>Without fog every region is seen in every decision.</summary>
    [Fact]
    public void WithoutFogEveryRegionIsSeen()
    {
        HeadlessMatch match = Create(cliff: true);
        AdvanceDecision(match);

        WorldModel model = Model(match);
        Assert.All(model.Regions!.Regions, region =>
            Assert.Equal(model.Current!.Tick, model.Exploration!.GetLastSeenTick(region.Id)));
    }

    /// <summary>
    /// Advances until Argon has decided on a state in which the game has processed a change made by the test.
    /// </summary>
    /// <remarks>
    /// Argon decides at the start of a think interval, before that interval's ticks. A change of an entity is
    /// visible to that decision at once, but the sight and the destructions it causes are processed during the
    /// following ticks, so only the next decision sees them.
    /// </remarks>
    private static void AdvanceUntilObserved(HeadlessMatch match)
    {
        AdvanceDecision(match);
        AdvanceDecision(match);
    }

    /// <summary>Gets Argon's world model.</summary>
    private static WorldModel Model(HeadlessMatch match) => Player(match).Commander.WorldModel;

    /// <summary>Gets the remembered enemy unit with an identifier, or null.</summary>
    private static RememberedUnit? Remembered(HeadlessMatch match, Guid id) =>
        Model(match).EnemyUnits.SingleOrDefault(unit => unit.Id == id);

    /// <summary>Finds a tile three tiles beside Argon's first unit, which Argon sees.</summary>
    private static Point NextToOwnUnit(HeadlessMatch match)
    {
        Point tile = AiGeometry.GetTile(match.State.Map.Entities.OfType<MobileEntity>()
            .Where(unit => unit.OwnerId == ArgonPlayerId)
            .OrderBy(unit => unit.Id)
            .First().Position);
        return new Point(tile.X + 3, tile.Y);
    }

    /// <summary>Adds a light assault vehicle of the Remnants for a player.</summary>
    private static Vehicle AddVehicle(HeadlessMatch match, int ownerId, Point tile)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(
            CampBuildingSet.Resolve(GameSpriteFaction.Remnants).LightAssaultVehicleDefinitionId);
        var vehicle = new Vehicle(AiGeometry.GetPosition(tile), definition.MaximumHitPoints,
            ownerId, definition.DefinitionId, definition.SpriteId);
        match.State.Map.AddEntity(vehicle);
        return vehicle;
    }
}
