/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies which target an armed entity picks when it has no order.
/// </summary>
public sealed class TargetAcquisitionTests
{
    /// <summary>The Remnants machine gunner: a six-tile search window for its partial range.</summary>
    private const int GunnerDefinitionId = 6;

    /// <summary>The Remnants guard cannon.</summary>
    private const int GuardCannonDefinitionId = 103;

    /// <summary>The Remnants flak tower.</summary>
    private const int FlakTowerDefinitionId = 109;

    /// <summary>The Remnants fighter.</summary>
    private const int FighterDefinitionId = 124;

    /// <summary>
    /// Searches no further than the smaller of sight range and weapon range.
    /// </summary>
    [Fact]
    public void AcquisitionRangeIsTheSmallerOfSightAndWeaponRange()
    {
        CombatDefinition gunner = CombatDefinitionCatalog.Get(GunnerDefinitionId);

        Assert.Equal(12, gunner.SightRangeInTiles);
        Assert.Equal(176, gunner.MaximumRangeInPixels);
        Assert.Equal(6, gunner.TargetAcquisitionRangeInTiles);
    }

    /// <summary>
    /// Searches the partially covered outer tile when the exact pixel distance is in range.
    /// </summary>
    [Fact]
    public void PartialWeaponRangeIncludesTheOuterTile()
    {
        var map = CreateMap();
        Infantry defender = AddUnit(map, GunnerDefinitionId, ownerId: 1, tileX: 10, tileY: 10);
        Infantry target = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 16, tileY: 10);
        defender.ApplyMovement(
            FixedVector2.FromPixels(351, 336),
            FixedVector2.Zero,
            defender.BodyAngle);
        target.ApplyMovement(
            FixedVector2.FromPixels(512, 336),
            FixedVector2.Zero,
            target.BodyAngle);

        Assert.Equal(161, CombatGeometry.DistanceInPixels(defender.Position, target.Position));
        Assert.Equal(target.Id, Select(map, defender)?.Id);
    }

    /// <summary>
    /// Picks the nearest enemy inside the window and nothing outside it.
    /// </summary>
    [Fact]
    public void TheNearestReachableEnemyIsChosen()
    {
        var map = CreateMap();
        Infantry defender = AddUnit(map, GunnerDefinitionId, ownerId: 1, tileX: 10, tileY: 10);
        Infantry far = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 14, tileY: 10);
        Infantry near = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 12, tileY: 10);
        AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 30, tileY: 10);

        Assert.Equal(near.Id, Select(map, defender)?.Id);

        map.RemoveEntity(near);
        Assert.Equal(far.Id, Select(map, defender)?.Id);
    }

    /// <summary>
    /// Falls back to a defensive tower only when no enemy mobile unit is within reach.
    /// </summary>
    [Fact]
    public void MobileUnitsOutrankTowersRegardlessOfDistance()
    {
        var map = CreateMap();
        Infantry defender = AddUnit(map, GunnerDefinitionId, ownerId: 1, tileX: 10, tileY: 10);
        StructureEntity tower = AddTower(map, ownerId: 2, tileX: 11, tileY: 10);
        Infantry distantUnit = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 13, tileY: 10);

        Assert.Equal(distantUnit.Id, Select(map, defender)?.Id);

        map.RemoveEntity(distantUnit);
        Assert.Equal(tower.Id, Select(map, defender)?.Id);
    }

    /// <summary>
    /// Requires an explicit player order before a mobile unit attacks a regular building.
    /// </summary>
    [Fact]
    public void RegularBuildingsAreNotAutomaticTargets()
    {
        var map = CreateMap();
        Infantry defender = AddUnit(map, GunnerDefinitionId, ownerId: 1, tileX: 10, tileY: 10);
        AddBuilding(map, ownerId: 2, tileX: 11, tileY: 10);

        Assert.Null(Select(map, defender));
    }

    /// <summary>
    /// Prevents an aircraft from selecting a target without an explicit player order.
    /// </summary>
    [Fact]
    public void AircraftDoNotAcquireTargetsAutomatically()
    {
        var map = CreateMap();
        Aircraft attacker = AddAircraft(map, ownerId: 1, tileX: 10, tileY: 10);
        AddAircraft(map, ownerId: 2, tileX: 13, tileY: 10);

        Assert.Null(Select(map, attacker));
    }

    /// <summary>
    /// Keeps aircraft eligible as automatic targets for weapons that can engage them.
    /// </summary>
    [Fact]
    public void AirDefenceCanAcquireAircraftAutomatically()
    {
        var map = CreateMap();
        StructureEntity tower = AddTower(
            map,
            ownerId: 1,
            tileX: 10,
            tileY: 10,
            definitionId: FlakTowerDefinitionId);
        Aircraft target = AddAircraft(map, ownerId: 2, tileX: 13, tileY: 10);

        Assert.Equal(target.Id, Select(map, tower)?.Id);
    }

    /// <summary>
    /// Never picks a friendly, a neutral, or a destroyed entity.
    /// </summary>
    [Fact]
    public void OnlyLivingEnemiesAreConsidered()
    {
        var map = CreateMap();
        Infantry defender = AddUnit(map, GunnerDefinitionId, ownerId: 1, tileX: 10, tileY: 10);
        AddUnit(map, GunnerDefinitionId, ownerId: 1, tileX: 11, tileY: 10);
        AddUnit(map, GunnerDefinitionId, ownerId: 0, tileX: 12, tileY: 10);
        Infantry dead = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 12, tileY: 11);
        dead.ApplyDamage(dead.MaximumHitPoints);

        Assert.Null(Select(map, defender));
    }

    /// <summary>
    /// Skips a target whose line of sight is blocked, even when it is the nearest.
    /// </summary>
    [Fact]
    public void BlockedTargetsAreSkippedInFavourOfVisibleOnes()
    {
        var map = CreateMap();
        Infantry defender = AddUnit(map, GunnerDefinitionId, ownerId: 1, tileX: 10, tileY: 10);
        AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 13, tileY: 10);
        Infantry visible = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 10, tileY: 14);
        for (int column = 11; column <= 12; column++)
        {
            map.Tiles[column, 10].Terrain = TerrainAttribute.Impassable;
        }

        Assert.Equal(visible.Id, Select(map, defender)?.Id);
    }

    /// <summary>
    /// Resolves an exact distance tie the same way no matter how the entities are stored.
    /// </summary>
    [Fact]
    public void TiesAreBrokenReproducibly()
    {
        var first = new Guid("aaaaaaaa-0000-0000-0000-000000000001");
        var second = new Guid("bbbbbbbb-0000-0000-0000-000000000002");

        Assert.Equal(first, RunTie(first, second, reversed: false));
        Assert.Equal(first, RunTie(first, second, reversed: true));
    }

    /// <summary>
    /// Places two equally distant enemies and reports which one is chosen.
    /// </summary>
    /// <param name="firstId">The identifier of the first candidate.</param>
    /// <param name="secondId">The identifier of the second candidate.</param>
    /// <param name="reversed">Whether the candidates are added in reverse order.</param>
    /// <returns>The chosen candidate's identifier.</returns>
    private static Guid RunTie(Guid firstId, Guid secondId, bool reversed)
    {
        var map = CreateMap();
        Infantry defender = AddUnit(map, GunnerDefinitionId, ownerId: 1, tileX: 10, tileY: 10);
        Infantry left = CreateUnit(GunnerDefinitionId, ownerId: 2, tileX: 8, tileY: 10, id: firstId);
        Infantry right = CreateUnit(GunnerDefinitionId, ownerId: 2, tileX: 12, tileY: 10, id: secondId);
        foreach (Infantry unit in reversed ? [right, left] : new[] { left, right })
        {
            map.AddEntity(unit);
        }

        return Select(map, defender)!.Id;
    }

    /// <summary>Runs the acquisition search for one attacker.</summary>
    /// <param name="map">The map holding the candidates.</param>
    /// <param name="attacker">The entity looking for a target.</param>
    /// <returns>The chosen target, or <see langword="null"/>.</returns>
    private static GameEntity? Select(GameMap map, DamageableEntity attacker)
    {
        int definitionId = attacker switch
        {
            MobileEntity unit => unit.DefinitionId,
            Tower tower => tower.DefinitionId,
            _ => throw new ArgumentException("The attacker has no combat definition.", nameof(attacker)),
        };
        CombatDefinition definition = CombatDefinitionCatalog.Get(definitionId);
        var evaluator = new AttackEvaluator(new LineOfSight(map));
        return new TargetAcquisition(map, evaluator).Select(
            attacker,
            definition,
            WeaponCatalog.Get(definition.WeaponIds[0]));
    }

    /// <summary>Creates an empty open map with a fixed seed.</summary>
    /// <returns>The prepared map.</returns>
    private static GameMap CreateMap()
    {
        var map = new GameMap(40, 40);
        map.AssignRandomSeed(7);
        return map;
    }

    /// <summary>Adds one infantry unit at a tile position.</summary>
    /// <param name="map">The map receiving the unit.</param>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The added unit.</returns>
    private static Infantry AddUnit(GameMap map, int definitionId, int ownerId, int tileX, int tileY)
    {
        Infantry unit = CreateUnit(definitionId, ownerId, tileX, tileY, Guid.NewGuid());
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Creates one infantry unit with a fixed identifier.</summary>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <param name="id">The deterministic entity identifier.</param>
    /// <returns>The created unit.</returns>
    private static Infantry CreateUnit(int definitionId, int ownerId, int tileX, int tileY, Guid id)
    {
        var unit = new Infantry(
            TilePosition(tileX, tileY),
            maximumHitPoints: 450,
            ownerId,
            definitionId,
            spriteId: 212);
        unit.RestorePersistentState(id);
        return unit;
    }

    /// <summary>Adds one operational guard cannon at a tile position.</summary>
    /// <param name="map">The map receiving the tower.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The added tower.</returns>
    private static StructureEntity AddTower(GameMap map, int ownerId, int tileX, int tileY)
    {
        return AddTower(map, ownerId, tileX, tileY, GuardCannonDefinitionId);
    }

    /// <summary>Adds one operational defensive tower at a tile position.</summary>
    /// <param name="map">The map receiving the tower.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <param name="definitionId">The tower building definition.</param>
    /// <returns>The added tower.</returns>
    private static StructureEntity AddTower(
        GameMap map,
        int ownerId,
        int tileX,
        int tileY,
        int definitionId)
    {
        StructureEntity tower = StructureFactory.Create(
            BuildingDefinitionCatalog.Get(definitionId),
            TilePosition(tileX, tileY),
            ownerId);
        tower.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        map.AddEntity(tower);
        return tower;
    }

    /// <summary>Adds one operational regular building at a tile position.</summary>
    /// <param name="map">The map receiving the building.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The added building.</returns>
    private static StructureEntity AddBuilding(GameMap map, int ownerId, int tileX, int tileY)
    {
        StructureEntity building = StructureFactory.Create(
            BuildingDefinitionCatalog.Get(75),
            TilePosition(tileX, tileY),
            ownerId);
        building.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        map.AddEntity(building);
        return building;
    }

    /// <summary>Adds one airborne fighter at a tile position.</summary>
    /// <param name="map">The map receiving the aircraft.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The added aircraft.</returns>
    private static Aircraft AddAircraft(GameMap map, int ownerId, int tileX, int tileY)
    {
        var aircraft = new Aircraft(
            TilePosition(tileX, tileY),
            maximumHitPoints: 1500,
            ownerId,
            FighterDefinitionId,
            spriteId: 180)
        {
            Height = AircraftFlightRules.CruiseHeight,
        };
        aircraft.EnterFlightState(AircraftFlightState.Flying);
        map.AddEntity(aircraft);
        return aircraft;
    }

    /// <summary>Converts tile coordinates into a centred world position.</summary>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The world position at the tile centre.</returns>
    private static FixedVector2 TilePosition(int tileX, int tileY) =>
        FixedVector2.FromPixels(
            (tileX * MapTile.WidthInPixels) + (MapTile.WidthInPixels / 2),
            (tileY * MapTile.HeightInPixels) + (MapTile.HeightInPixels / 2));
}
