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

using GameCoreLib.Actions;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the integration between attack decisions, movement, and crushing.
/// </summary>
public sealed class CombatMovementIntegrationTests
{
    private const int GunnerDefinitionId = 6;
    private const int GrenadierDefinitionId = 9;
    private const int TankDefinitionId = 54;
    private const int HeadquartersDefinitionId = 72;

    /// <summary>
    /// Refreshes an attack destination when the ordered target moves.
    /// </summary>
    [Fact]
    public void OrderedAttackerTracksTheCurrentTargetPosition()
    {
        LockstepGameState state = CreateState();
        Infantry attacker = AddInfantry(state.Map, GunnerDefinitionId, 1, 3, 5);
        Infantry target = AddInfantry(state.Map, GunnerDefinitionId, 2, 18, 5);
        attacker.AssignAction(UnitActionKind.Attack, target.Id, target.Position);
        FixedVector2 originalTarget = target.Position;
        target.ApplyMovement(TilePosition(18, 10), FixedVector2.Zero, target.BodyAngle);
        target.AssignAction(UnitActionKind.RepairBuilding, attacker.Id, target.Position);

        state.ApplyTick(1, []);

        Assert.NotEqual(originalTarget, attacker.Destination);
        Assert.Equal(target.Id, attacker.TargetEntityId);
    }

    /// <summary>
    /// Keeps the route of an attacker whose target moves by no more than two tiles.
    /// </summary>
    [Fact]
    public void AttackerKeepsItsRouteWhileTheTargetStaysNearby()
    {
        LockstepGameState state = CreateState();
        Infantry attacker = AddInfantry(state.Map, GunnerDefinitionId, 1, 3, 5);
        Infantry target = AddInfantry(state.Map, GunnerDefinitionId, 2, 18, 5);
        attacker.AssignAction(UnitActionKind.Attack, target.Id, target.Position);
        FixedVector2[] route = [TilePosition(4, 5), TilePosition(5, 5), TilePosition(6, 5)];
        attacker.SetNavigationPath(route);

        attacker.UpdateActionDestination(TilePosition(20, 7));

        Assert.Equal(TilePosition(20, 7), attacker.Destination);
        Assert.Equal(route, attacker.NavigationPath);
    }

    /// <summary>
    /// Drops the route of an attacker whose target moves farther than two tiles.
    /// </summary>
    [Fact]
    public void AttackerDropsItsRouteWhenTheTargetMovesAway()
    {
        LockstepGameState state = CreateState();
        Infantry attacker = AddInfantry(state.Map, GunnerDefinitionId, 1, 3, 5);
        Infantry target = AddInfantry(state.Map, GunnerDefinitionId, 2, 18, 5);
        attacker.AssignAction(UnitActionKind.Attack, target.Id, target.Position);
        attacker.SetNavigationPath([TilePosition(4, 5), TilePosition(5, 5), TilePosition(6, 5)]);

        attacker.UpdateActionDestination(TilePosition(21, 5));

        Assert.Equal(TilePosition(21, 5), attacker.Destination);
        Assert.Empty(attacker.NavigationPath);
    }

    /// <summary>
    /// Holds an ordered attacker in place once its target is ready to fire at.
    /// </summary>
    [Fact]
    public void OrderedAttackerStopsInsideWeaponRange()
    {
        LockstepGameState state = CreateState();
        Infantry attacker = AddInfantry(state.Map, GunnerDefinitionId, 1, 5, 5);
        Infantry target = AddInfantry(state.Map, GunnerDefinitionId, 2, 8, 5);
        attacker.AssignAction(UnitActionKind.Attack, target.Id, target.Position);
        target.AssignAction(UnitActionKind.RepairBuilding, attacker.Id, target.Position);
        FixedVector2 start = attacker.Position;

        state.ApplyTick(1, []);

        Assert.Equal(start, attacker.Position);
        Assert.Equal(start, attacker.Destination);
        Assert.Equal(target.Id, attacker.TargetEntityId);
        Assert.True(attacker.ShotSequence > 0);
    }

    /// <summary>
    /// Sends an ordered attacker towards a distant building although a structure stands on the
    /// straight line, because a blocker only takes the shot once the target is within range.
    /// </summary>
    [Fact]
    public void DistantTargetBehindABuildingStillDrawsTheAttacker()
    {
        var map = new GameMap(48, 48);
        Building target = AddBuilding(map, ownerId: 2, tileX: 40, tileY: 10);
        AddBuilding(map, ownerId: 1, tileX: 10, tileY: 10);
        Infantry attacker = AddInfantry(map, GunnerDefinitionId, 1, 4, 11);
        attacker.AssignAction(UnitActionKind.Attack, target.Id, target.Position);

        CombatDefinition definition = CombatDefinitionCatalog.Get(GunnerDefinitionId);
        WeaponDefinition weapon = WeaponCatalog.Get(definition.WeaponIds[0]);
        var evaluator = new AttackEvaluator(new LineOfSight(map));
        Assert.True(evaluator.TryRedirectToBlocker(attacker, weapon, AttackTarget.FromEntity(target), out _));

        new CombatMovementController(map).PrepareTick();

        Assert.NotEqual(attacker.Position, attacker.Destination);
        Assert.Equal(target.Id, attacker.TargetEntityId);
    }

    /// <summary>
    /// Cancels both action and route when an ordered target disappears.
    /// </summary>
    [Fact]
    public void MissingAttackTargetCancelsCombatMovement()
    {
        LockstepGameState state = CreateState();
        Infantry attacker = AddInfantry(state.Map, GunnerDefinitionId, 1, 5, 5);
        Infantry target = AddInfantry(state.Map, GunnerDefinitionId, 2, 12, 5);
        attacker.AssignAction(UnitActionKind.Attack, target.Id, target.Position);
        state.Map.RemoveEntity(target);

        state.ApplyTick(1, []);

        Assert.Null(attacker.PendingActionKind);
        Assert.Null(attacker.TargetEntityId);
        Assert.Equal(attacker.Position, attacker.Destination);
        Assert.Equal(FixedVector2.Zero, attacker.Velocity);
    }

    /// <summary>
    /// Selects a retreat destination when a target stands inside the weapon dead zone.
    /// </summary>
    [Fact]
    public void AttackerBacksOutOfItsMinimumRange()
    {
        LockstepGameState state = CreateState();
        Infantry attacker = AddInfantry(state.Map, GrenadierDefinitionId, 1, 5, 5);
        Infantry target = AddInfantry(state.Map, GunnerDefinitionId, 2, 6, 5);
        target.ApplyMovement(
            FixedVector2.FromPixels((5 * 32) + 16, 5 * 32),
            FixedVector2.Zero,
            target.BodyAngle);
        attacker.AssignAction(UnitActionKind.Attack, target.Id, target.Position);
        target.AssignAction(UnitActionKind.RepairBuilding, attacker.Id, target.Position);
        int before = CombatGeometry.DistanceInPixels(attacker.Position, target.Position);

        state.ApplyTick(1, []);

        int destinationDistance = CombatGeometry.DistanceInPixels(
            attacker.Destination,
            target.Position);
        Assert.True(destinationDistance > before);
        Assert.Equal(target.Id, attacker.TargetEntityId);
    }

    /// <summary>
    /// Assigns separate passable firing positions to a group attacking one building.
    /// </summary>
    [Fact]
    public void BuildingAttackGroupReceivesDistinctFiringPositions()
    {
        var map = new GameMap(48, 48);
        Building target = AddBuilding(map, ownerId: 2, tileX: 34, tileY: 24);
        Vehicle[] attackers = AddVehicleGroup(map, count: 24);
        foreach (Vehicle attacker in attackers)
        {
            attacker.AssignAction(UnitActionKind.Attack, target.Id, target.Position);
        }

        new CombatMovementController(map).PrepareTick();

        var navigationMap = new UnitNavigationMap(map);
        var evaluator = new AttackEvaluator(new LineOfSight(map));
        CombatDefinition combatDefinition = CombatDefinitionCatalog.Get(TankDefinitionId);
        WeaponDefinition[] weapons = combatDefinition.WeaponIds.Select(WeaponCatalog.Get).ToArray();
        var occupiedApproachCells = new HashSet<Point>();
        foreach (Vehicle attacker in attackers)
        {
            Assert.NotEqual(target.Position, attacker.Destination);
            UnitDefinition unitDefinition = UnitDefinitionCatalog.Get(attacker.DefinitionId);
            Point destinationCell = UnitNavigationGrid.GetCell(attacker.Destination);
            Assert.True(navigationMap.IsCellPassable(unitDefinition, destinationCell));
            Assert.Contains(weapons, weapon =>
                evaluator.EvaluateFromPosition(
                    attacker.Destination,
                    attacker.OwnerId,
                    combatDefinition,
                    weapon,
                    AttackTarget.FromEntity(target)) == AttackReadiness.Ready);
            foreach ((Point cell, int _) in
                UnitOccupancyFootprint.EnumerateTiles(unitDefinition, destinationCell, 0))
            {
                Assert.True(
                    occupiedApproachCells.Add(cell),
                    $"Approach cell {cell} was assigned to more than one vehicle.");
            }
        }
    }

    /// <summary>
    /// Keeps every calculated group route while a stationary building remains the target.
    /// </summary>
    [Fact]
    public void BuildingAttackGroupKeepsItsRoutesBetweenTicks()
    {
        var map = new GameMap(48, 48);
        Building target = AddBuilding(map, ownerId: 2, tileX: 34, tileY: 24);
        Vehicle[] attackers = AddVehicleGroup(map, count: 8);
        foreach (Vehicle attacker in attackers)
        {
            attacker.AssignAction(UnitActionKind.Attack, target.Id, target.Position);
        }

        new CombatMovementController(map).PrepareTick();
        new UnitMovementSystem(map).AdvanceTick();
        Dictionary<Guid, FixedVector2> destinations = attackers.ToDictionary(
            attacker => attacker.Id,
            attacker => attacker.Destination);
        Dictionary<Guid, FixedVector2[]> routes = attackers.ToDictionary(
            attacker => attacker.Id,
            attacker => attacker.NavigationPath.ToArray());
        Assert.All(routes.Values, route => Assert.NotEmpty(route));

        new CombatMovementController(map).PrepareTick();

        foreach (Vehicle attacker in attackers)
        {
            Assert.Equal(destinations[attacker.Id], attacker.Destination);
            Assert.Equal(routes[attacker.Id], attacker.NavigationPath);
        }
    }

    /// <summary>
    /// Lets every member of a vehicle group reach and fire at an ordered building target.
    /// </summary>
    [Fact]
    public void EveryBuildingAttackGroupMemberEventuallyFires()
    {
        LockstepGameState state = CreateState();
        Building target = AddBuilding(state.Map, ownerId: 2, tileX: 30, tileY: 20);
        Vehicle[] attackers = AddVehicleGroup(state.Map, count: 8);
        foreach (Vehicle attacker in attackers)
        {
            attacker.AssignAction(UnitActionKind.Attack, target.Id, target.Position);
        }

        int tick = 0;
        while (tick < 600 && attackers.Any(attacker => attacker.ShotSequence == 0))
        {
            state.ApplyTick(++tick, []);
        }

        Assert.All(attackers, attacker => Assert.True(
            attacker.ShotSequence > 0,
            $"Vehicle {attacker.Id} did not fire within {tick} ticks."));
    }

    /// <summary>
    /// Lets a whole-tile vehicle enter a tile occupied only by crushable enemy infantry.
    /// </summary>
    [Fact]
    public void VehicleMovementCanReachEnemyInfantryForCrushing()
    {
        var map = new GameMap(20, 20);
        map.AssignRandomSeed(20260823);
        Vehicle vehicle = AddVehicle(map, ownerId: 1, tileX: 5, tileY: 5);
        Infantry victim = AddInfantry(map, GunnerDefinitionId, 2, 6, 5);
        FixedVector2 victimStart = victim.Position;
        vehicle.AssignDestination(TilePosition(8, 5));

        for (int tick = 0; tick < 100 &&
            CombatGeometry.ToTile(vehicle.Position).X < 6; tick++)
        {
            new UnitMovementSystem(map).AdvanceTick();
            new CombatSystem(map).AdvanceTick();
        }

        Assert.True(CombatGeometry.ToTile(vehicle.Position).X >= 6);
        Assert.True(victim.IsDestroyed || victim.Position != victimStart);
    }

    /// <summary>
    /// Ignores armour when an infantry unit has no place to evade a vehicle.
    /// </summary>
    [Fact]
    public void CrushingIgnoresInfantryArmor()
    {
        var map = new GameMap(5, 5);
        map.AssignRandomSeed(17);
        for (int y = 0; y < map.HeightInTiles; y++)
        {
            for (int x = 0; x < map.WidthInTiles; x++)
            {
                map.Tiles[x, y].Terrain = TerrainAttribute.Impassable;
            }
        }

        Vehicle vehicle = AddVehicle(map, ownerId: 1, tileX: 2, tileY: 2);
        vehicle.ApplyMovement(vehicle.Position, FixedVector2.FromPixels(1, 0), vehicle.BodyAngle);
        Infantry victim = AddInfantry(map, GunnerDefinitionId, 2, 2, 2);
        victim.RestoreProductionState(UpgradeEffectResolver.MaximumUpgradeLevel);

        int crushed = new CrushSystem(map, new DamageResolver(map)).AdvanceTick();

        Assert.Equal(1, crushed);
        Assert.True(victim.IsDestroyed);
        Assert.Contains(victim, map.Entities);
        Assert.Equal(DestructionPhase.Pending, victim.DestructionPhase);
    }

    private static LockstepGameState CreateState()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 20260823);
        state.AttachGameplayMap(new GameMap(40, 40));
        return state;
    }

    private static Infantry AddInfantry(
        GameMap map,
        int definitionId,
        int ownerId,
        int tileX,
        int tileY)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        var unit = new Infantry(
            TilePosition(tileX, tileY),
            definition.MaximumHitPoints,
            ownerId,
            definitionId,
            definition.SpriteId);
        AddWithStableId(map, unit);
        return unit;
    }

    private static Vehicle AddVehicle(GameMap map, int ownerId, int tileX, int tileY)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(TankDefinitionId);
        var vehicle = new Vehicle(
            TilePosition(tileX, tileY),
            definition.MaximumHitPoints,
            ownerId,
            definition.DefinitionId,
            definition.SpriteId);
        AddWithStableId(map, vehicle);
        return vehicle;
    }

    /// <summary>
    /// Adds a deterministic formation of player-one tanks to the map.
    /// </summary>
    /// <param name="map">The map receiving the vehicles.</param>
    /// <param name="count">The positive number of vehicles.</param>
    /// <returns>The created vehicles.</returns>
    private static Vehicle[] AddVehicleGroup(GameMap map, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        var vehicles = new Vehicle[count];
        for (int index = 0; index < count; index++)
        {
            vehicles[index] = AddVehicle(
                map,
                ownerId: 1,
                tileX: 4 + index,
                tileY: 6 + index % 2);
        }

        return vehicles;
    }

    /// <summary>
    /// Adds one operational headquarters building to the map.
    /// </summary>
    /// <param name="map">The map receiving the building.</param>
    /// <param name="ownerId">The building owner.</param>
    /// <param name="tileX">The anchor tile column.</param>
    /// <param name="tileY">The anchor tile row.</param>
    /// <returns>The created building.</returns>
    private static Building AddBuilding(GameMap map, int ownerId, int tileX, int tileY)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(HeadquartersDefinitionId);
        var building = new Building(
            TilePosition(tileX, tileY),
            definition.MaximumHitPoints,
            ownerId,
            definition.Id,
            definition.SpriteId);
        AddWithStableId(map, building);
        return building;
    }

    /// <summary>
    /// Adds an entity under an identifier that depends only on how many entities came before it.
    /// </summary>
    /// <remarks>
    /// The identifier seeds the entity's random stream when it is added, so a random identifier
    /// would make every run roll different shot scatter and leave the outcome to chance.
    /// </remarks>
    /// <param name="map">The map receiving the entity.</param>
    /// <param name="entity">The entity to add.</param>
    private static void AddWithStableId(GameMap map, GameEntity entity)
    {
        entity.RestorePersistentState(new Guid($"00000000-0000-0000-0000-{map.Entities.Count + 1:D12}"));
        map.AddEntity(entity);
    }

    private static FixedVector2 TilePosition(int x, int y) =>
        FixedVector2.FromPixels(x * MapTile.WidthInPixels, y * MapTile.HeightInPixels);
}
