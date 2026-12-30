/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.Combat;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies the air raids of milestone A9: aircraft attack the oil economy away from anti-air.</summary>
public sealed class AirRaidTests
{
    /// <summary>The player of the passive opponent in <see cref="ArgonTestMatch"/>.</summary>
    private const int EnemyPlayerId = ArgonPlayerId + 1;

    /// <summary>The Remnants' bomber.</summary>
    private const int BomberId = 127;

    /// <summary>An outlying enemy power station, far from the enemy's start.</summary>
    private static readonly Point StationTile = new(70, 90);

    /// <summary>Two bombers fly to an outlying enemy power station and destroy it.</summary>
    [Fact]
    public void BombersDestroyAnOutlyingPowerStation()
    {
        var collector = new DecisionCollector();
        HeadlessMatch match = Create(HeadlessStartingForce.DeployedBase, observer: collector);
        AdvanceDecision(match);
        StructureEntity station = AddStructure(match, Enemy.PowerStationDefinitionId, StationTile);
        AddBombers(match);

        for (int decision = 0; decision < 600 && station.HitPoints > 0; decision++)
        {
            AdvanceDecision(match);
        }

        Assert.True(station.HitPoints <= 0, "The bombers did not destroy the power station.");
        Assert.Equal(StationTile, (Point)collector.Combat("StartRaid").First().Values["target"]!);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Bombers attack past a construction site and leave as soon as the same tower can fire.</summary>
    [Fact]
    public void BombersIgnoreAntiAirUntilConstructionFinishes()
    {
        var collector = new DecisionCollector();
        HeadlessMatch match = Create(HeadlessStartingForce.DeployedBase, observer: collector);
        AdvanceDecision(match);
        StructureEntity station = AddStructure(match, Enemy.PowerStationDefinitionId, StationTile);
        StructureEntity tower = AddStructure(match, Enemy.AntiAirTowerDefinitionId, StationTile + new Point(4, 0));
        tower.EnterState(StructureState.Constructing, Fixed64.FromRaw(Fixed64.OneRaw / 2));
        tower.SetProductionManaged(true);
        AddBombers(match);

        for (int decision = 0; decision < 300 && station.HitPoints == station.MaximumHitPoints; decision++)
        {
            AdvanceDecision(match);
        }

        Assert.True(station.HitPoints < station.MaximumHitPoints);
        Assert.Empty(collector.Combat("EndRaid"));

        tower.AdvanceConstructionProgress(Fixed64.FromInt32(1));
        tower.SetProductionManaged(false);
        tower.EnterState(StructureState.Operational, Fixed64.FromInt32(1));
        AdvanceDecision(match);

        Assert.Single(collector.Combat("EndRaid"));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// An anti-air tower beside the power station keeps the raids away from it: none takes a target within the
    /// anti-air radius, and the station stays unharmed.
    /// </summary>
    [Fact]
    public void NoRaidTakesATargetNearAntiAir()
    {
        var collector = new DecisionCollector();
        HeadlessMatch match = Create(HeadlessStartingForce.DeployedBase, observer: collector);
        AdvanceDecision(match);
        StructureEntity station = AddStructure(match, Enemy.PowerStationDefinitionId, StationTile);
        Point towerTile = StationTile + new Point(4, 0);
        AddStructure(match, Enemy.AntiAirTowerDefinitionId, towerTile);
        AddBombers(match);

        for (int decision = 0; decision < 300; decision++)
        {
            AdvanceDecision(match);
        }

        Assert.All(collector.Combat("StartRaid"), record =>
        {
            var target = (Point)record.Values["target"]!;
            Assert.True(Math.Max(Math.Abs(target.X - towerTile.X), Math.Abs(target.Y - towerTile.Y)) >
                AirRaid.AntiAirRadiusInTiles, $"A raid took {target}.");
        });
        Assert.Equal(station.MaximumHitPoints, station.HitPoints);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// An anti-air tower halfway between the waiting bombers and the power station keeps the raids off the station,
    /// although the station itself lies far from the tower.
    /// </summary>
    [Fact]
    public void NoRaidFliesPastAntiAir()
    {
        var collector = new DecisionCollector();
        HeadlessMatch match = Create(HeadlessStartingForce.DeployedBase, observer: collector);
        AdvanceDecision(match);
        StructureEntity station = AddStructure(match, Enemy.PowerStationDefinitionId, StationTile);
        AddStructure(match, Enemy.AntiAirTowerDefinitionId, new Point(48, 52));
        AddBombers(match);

        for (int decision = 0; decision < 300; decision++)
        {
            AdvanceDecision(match);
        }

        Assert.DoesNotContain(collector.Combat("StartRaid"), record => (Point)record.Values["target"]! == StationTile);
        Assert.Equal(station.MaximumHitPoints, station.HitPoints);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// Bombers waiting beside the headquarters move to a parking tile away from the camp's buildings, where a landed
    /// aircraft blocks no vehicle that leaves the camp. An anti-air tower at the enemy start leaves them no target.
    /// </summary>
    [Fact]
    public void WaitingBombersParkAwayFromTheCampBuildings()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.DeployedBase);
        AdvanceDecision(match);
        AddStructure(match, Enemy.AntiAirTowerDefinitionId, new Point(100, 100));
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        Building headquarters = match.State.Map.Entities.OfType<Building>().Single(building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == camp.HeadquartersDefinitionId);
        Rectangle beside = Bounds(headquarters);
        AddBombers(match, [new Point(beside.Left, beside.Bottom + 1), new Point(beside.Left + 3, beside.Bottom + 1)]);

        for (int decision = 0; decision < 300; decision++)
        {
            AdvanceDecision(match);
        }

        StructureEntity[] structures = [.. match.State.Map.Entities.OfType<StructureEntity>()
            .Where(structure => structure.OwnerId == ArgonPlayerId && !structure.IsDestroyed)];
        foreach (Aircraft bomber in match.State.Map.Entities.OfType<Aircraft>()
            .Where(aircraft => aircraft.OwnerId == ArgonPlayerId))
        {
            Point tile = AiGeometry.GetTile(bomber.Position);
            int clearance = structures.Min(structure => Distance(Bounds(structure), tile));
            Assert.True(clearance >= 2, $"A bomber waits at {tile}, {clearance} tiles from a camp building.");
        }

        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Gets the tiles a structure covers.</summary>
    private static Rectangle Bounds(StructureEntity structure)
    {
        Point anchor = AiGeometry.GetTile(structure.Position);
        return BuildingDefinitionCatalog.Get(structure.DefinitionId).Footprint.GetTileBounds(anchor.X, anchor.Y);
    }

    /// <summary>Gets the Chebyshev distance from a tile to the nearest tile of a rectangle, zero inside it.</summary>
    private static int Distance(Rectangle bounds, Point tile) =>
        Math.Max(Math.Max(bounds.Left - tile.X, tile.X - (bounds.Right - 1)),
            Math.Max(Math.Max(bounds.Top - tile.Y, tile.Y - (bounds.Bottom - 1)), 0));

    /// <summary>Gets the camp buildings of the passive opponent.</summary>
    private static CampBuildingSet Enemy => CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids);

    /// <summary>Adds an operational enemy structure with its anchor on a tile.</summary>
    private static StructureEntity AddStructure(HeadlessMatch match, int definitionId, Point tile)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        StructureEntity structure = StructureFactory.Create(definition,
            definition.Footprint.GetAnchorPosition(tile.X, tile.Y), EnemyPlayerId);
        match.State.Map.AddEntity(structure);
        return structure;
    }

    /// <summary>Parks two of Argon's bombers next to its camp.</summary>
    private static void AddBombers(HeadlessMatch match) => AddBombers(match, [new Point(24, 12), new Point(27, 12)]);

    /// <summary>Parks Argon's bombers on some tiles.</summary>
    private static void AddBombers(HeadlessMatch match, IReadOnlyList<Point> tiles)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(BomberId);
        for (int index = 0; index < tiles.Count; index++)
        {
            var bomber = new Aircraft(AiGeometry.GetPosition(tiles[index]),
                definition.MaximumHitPoints, ArgonPlayerId, BomberId, definition.SpriteId);
            bomber.RestorePersistentState(new Guid(index, 0, 0, [0x07, 0, 0, 0, 0, 0, 0, 0xF1]));
            match.State.Map.AddEntity(bomber);
        }
    }
}
