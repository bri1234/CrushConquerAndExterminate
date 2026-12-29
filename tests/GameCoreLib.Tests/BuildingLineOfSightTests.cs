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
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies how occupied tiles block shots.</summary>
public sealed class BuildingLineOfSightTests
{
    /// <summary>The Remnants machine gunner: 176 pixels of range, no dead zone.</summary>
    private const int GunnerDefinitionId = 6;

    /// <summary>The Remnants barracks: a three-by-three footprint whose last row is free.</summary>
    private const int BarracksDefinitionId = 75;

    /// <summary>The Remnants guard cannon: a tower, and therefore shot through.</summary>
    private const int GuardCannonDefinitionId = 103;

    /// <summary>The artillery module, the one weapon family that ignores the line of sight.</summary>
    private const int ArtilleryWeaponId = 72;

    /// <summary>
    /// Stops a shot whose line crosses an occupied footprint cell.
    /// </summary>
    [Fact]
    public void ABuildingBetweenShooterAndTargetBlocksTheShot()
    {
        var map = new GameMap(60, 60);
        map.AssignRandomSeed(1);
        Infantry attacker = AddGunner(map, ownerId: 1, tileX: 5, tileY: 10);
        Infantry victim = AddGunner(map, ownerId: 2, tileX: 9, tileY: 10);
        AddBuilding(map, BarracksDefinitionId, ownerId: 2, tileX: 7, tileY: 10);

        Assert.Equal(AttackReadiness.BlockedLineOfSight, Evaluate(map, attacker, victim));
    }

    /// <summary>
    /// Lets a shot pass over the reserved cells the footprint mask leaves free.
    /// </summary>
    [Fact]
    public void AReservedFootprintCellDoesNotBlockTheShot()
    {
        var map = new GameMap(60, 60);
        map.AssignRandomSeed(1);
        Infantry attacker = AddGunner(map, ownerId: 1, tileX: 5, tileY: 12);
        Infantry victim = AddGunner(map, ownerId: 2, tileX: 9, tileY: 12);
        AddBuilding(map, BarracksDefinitionId, ownerId: 2, tileX: 7, tileY: 10);

        Assert.Equal(AttackReadiness.Ready, Evaluate(map, attacker, victim));
    }

    /// <summary>
    /// Keeps a large building attackable although its own footprint lies in the way.
    /// </summary>
    [Fact]
    public void TheTargetBuildingDoesNotBlockTheShotAtItself()
    {
        var map = new GameMap(60, 60);
        map.AssignRandomSeed(1);
        Infantry attacker = AddGunner(map, ownerId: 1, tileX: 4, tileY: 10);
        StructureEntity barracks = AddBuilding(map, BarracksDefinitionId, ownerId: 2, tileX: 7, tileY: 10);

        Assert.Equal(AttackReadiness.Ready, Evaluate(map, attacker, barracks));
    }

    /// <summary>
    /// Lets shots pass through a defence tower, which carries the shoot-through flag.
    /// </summary>
    [Fact]
    public void ADefenceTowerDoesNotBlockTheShot()
    {
        var map = new GameMap(60, 60);
        map.AssignRandomSeed(1);
        Assert.True(CombatDefinitionCatalog.Get(GuardCannonDefinitionId).IsShootThrough);

        Infantry attacker = AddGunner(map, ownerId: 1, tileX: 5, tileY: 10);
        Infantry victim = AddGunner(map, ownerId: 2, tileX: 9, tileY: 10);
        AddBuilding(map, GuardCannonDefinitionId, ownerId: 1, tileX: 7, tileY: 10);

        Assert.Equal(AttackReadiness.Ready, Evaluate(map, attacker, victim));
    }

    /// <summary>
    /// Lets a unit standing in the line of fire pass the shot.
    /// </summary>
    [Fact]
    public void AUnitInTheLineOfFireDoesNotBlockTheShot()
    {
        var map = new GameMap(60, 60);
        map.AssignRandomSeed(1);
        Infantry attacker = AddGunner(map, ownerId: 1, tileX: 5, tileY: 10);
        Infantry victim = AddGunner(map, ownerId: 2, tileX: 9, tileY: 10);
        AddGunner(map, ownerId: 2, tileX: 7, tileY: 10);

        Assert.Equal(AttackReadiness.Ready, Evaluate(map, attacker, victim));
    }

    /// <summary>
    /// Fires the artillery module over a building that stops every other weapon.
    /// </summary>
    [Fact]
    public void ArtilleryShootsOverABuilding()
    {
        var map = new GameMap(60, 60);
        map.AssignRandomSeed(1);
        Infantry attacker = AddGunner(map, ownerId: 1, tileX: 5, tileY: 10);
        Infantry victim = AddGunner(map, ownerId: 2, tileX: 9, tileY: 10);
        AddBuilding(map, BarracksDefinitionId, ownerId: 2, tileX: 7, tileY: 10);

        var lineOfSight = new LineOfSight(map);
        WeaponDefinition gunner = WeaponCatalog.Get(
            CombatDefinitionCatalog.Get(GunnerDefinitionId).WeaponIds[0]);
        WeaponDefinition artillery = WeaponCatalog.Get(ArtilleryWeaponId);

        Assert.True(artillery.Flags.HasFlag(WeaponFlags.SkipLineOfSight));
        Assert.False(
            lineOfSight.IsClear(attacker.Position, victim.Position, gunner.Flags, victim));
        Assert.True(
            lineOfSight.IsClear(attacker.Position, victim.Position, artillery.Flags, victim));
    }

    /// <summary>
    /// Redirects a shot onto the building in the way instead of dropping the attack.
    /// </summary>
    [Fact]
    public void ARedirectingWeaponHitsTheBuildingInTheWay()
    {
        var map = new GameMap(60, 60);
        map.AssignRandomSeed(1);
        Infantry attacker = AddGunner(map, ownerId: 1, tileX: 5, tileY: 10);
        Infantry victim = AddGunner(map, ownerId: 2, tileX: 9, tileY: 10);
        StructureEntity barracks = AddBuilding(map, BarracksDefinitionId, ownerId: 2, tileX: 7, tileY: 10);

        CombatDefinition definition = CombatDefinitionCatalog.Get(GunnerDefinitionId);
        WeaponDefinition weapon = WeaponCatalog.Get(definition.WeaponIds[0]);
        Assert.True(weapon.Flags.HasFlag(WeaponFlags.RedirectToBlocker));

        var evaluator = new AttackEvaluator(new LineOfSight(map));
        Assert.True(evaluator.TryRedirectToBlocker(
            attacker,
            weapon,
            AttackTarget.FromEntity(victim),
            out DamageableEntity? blocker));
        Assert.Same(barracks, blocker);
    }

    /// <summary>
    /// Evaluates the machine gunner's attack on one target.
    /// </summary>
    /// <param name="map">The map holding both entities.</param>
    /// <param name="attacker">The firing unit.</param>
    /// <param name="target">The intended target.</param>
    /// <returns>The readiness the evaluator reports.</returns>
    private static AttackReadiness Evaluate(GameMap map, GameEntity attacker, GameEntity target)
    {
        CombatDefinition definition = CombatDefinitionCatalog.Get(GunnerDefinitionId);
        WeaponDefinition weapon = WeaponCatalog.Get(definition.WeaponIds[0]);
        var evaluator = new AttackEvaluator(new LineOfSight(map));
        return evaluator.Evaluate(attacker, definition, weapon, target);
    }

    /// <summary>
    /// Adds one machine gunner at the centre of a tile.
    /// </summary>
    /// <param name="map">The destination map.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="tileX">The tile column.</param>
    /// <param name="tileY">The tile row.</param>
    /// <returns>The added unit.</returns>
    private static Infantry AddGunner(GameMap map, int ownerId, int tileX, int tileY)
    {
        var unit = new Infantry(
            TileCentre(tileX, tileY),
            maximumHitPoints: 450,
            ownerId,
            GunnerDefinitionId,
            spriteId: 212);
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>
    /// Adds one operational building anchored at a tile.
    /// </summary>
    /// <param name="map">The destination map.</param>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="tileX">The anchor tile column.</param>
    /// <param name="tileY">The anchor tile row.</param>
    /// <returns>The added structure.</returns>
    private static StructureEntity AddBuilding(
        GameMap map,
        int definitionId,
        int ownerId,
        int tileX,
        int tileY)
    {
        StructureEntity structure = StructureFactory.Create(
            BuildingDefinitionCatalog.Get(definitionId),
            TileCentre(tileX, tileY),
            ownerId);
        map.AddEntity(structure);
        return structure;
    }

    /// <summary>Gets the world position at the centre of one tile.</summary>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The centred world position.</returns>
    private static FixedVector2 TileCentre(int tileX, int tileY) =>
        FixedVector2.FromPixels(
            (tileX * MapTile.WidthInPixels) + (MapTile.WidthInPixels / 2),
            (tileY * MapTile.HeightInPixels) + (MapTile.HeightInPixels / 2));
}
