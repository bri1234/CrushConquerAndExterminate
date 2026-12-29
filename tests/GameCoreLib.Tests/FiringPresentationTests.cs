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
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the simulation state that decides how a shot is drawn: how long a shooter counts
/// as firing, and which way its weapon points while it does.
/// </summary>
public sealed class FiringPresentationTests
{
    /// <summary>The Remnants machine gunner, a single-barrelled infantry unit.</summary>
    private const int GunnerDefinitionId = 6;

    /// <summary>The Remnants guard cannon, a tower with a rotating head.</summary>
    private const int GuardCannonDefinitionId = 103;

    /// <summary>The Mechanoids Plasma Fortress, whose dome carries two barrels.</summary>
    private const int PlasmaFortressDefinitionId = 69;

    /// <summary>
    /// Marks a shooter as firing for the length of its firing animation and counts it down.
    /// </summary>
    [Fact]
    public void FiringLastsAsLongAsTheFiringAnimation()
    {
        var map = CreateMap();
        Infantry attacker = AddUnit(map, GunnerDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 8, tileY: 5);
        attacker.AssignAction(UnitActionKind.Attack, victim.Id, victim.Position);
        var combat = new CombatSystem(map);

        Assert.False(attacker.IsFiring);

        combat.AdvanceTick();

        int expected = MuzzleCatalog.GetFiringDurationTicks(GunnerDefinitionId, channelIndex: 0);
        Assert.True(expected > 0);
        Assert.Equal(expected, attacker.FiringTicks);
        Assert.True(attacker.IsFiring);

        // Without a target the shooter fires no more shots, so the counter runs out.
        map.RemoveEntity(victim);
        for (int tick = 0; tick < expected; tick++)
        {
            Assert.True(attacker.IsFiring);
            combat.AdvanceTick();
        }

        Assert.False(attacker.IsFiring);
    }

    /// <summary>
    /// Carries the firing state through a snapshot without changing the state hash.
    /// </summary>
    [Fact]
    public void TheFiringStateSurvivesASnapshotRoundTrip()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 20260828);
        var map = CreateMap();
        state.AttachGameplayMap(map);
        Infantry attacker = AddUnit(map, GunnerDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 8, tileY: 5);
        victim.AssignAction(UnitActionKind.RepairBuilding, attacker.Id, victim.Position);
        attacker.AssignAction(UnitActionKind.Attack, victim.Id, victim.Position);

        new CombatSystem(map).AdvanceTick();
        victim.CancelActionAndMovement();

        Assert.True(attacker.IsFiring);
        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        Infantry restoredAttacker = Assert.Single(
            restored.Map.Entities.OfType<Infantry>(),
            unit => unit.Id == attacker.Id);

        Assert.Equal(attacker.FiringTicks, restoredAttacker.FiringTicks);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>
    /// Gives a defensive tower a weapon mount that has to swing round before it fires.
    /// </summary>
    [Fact]
    public void ATowerTurnsItsHeadBeforeItFires()
    {
        var map = CreateMap();
        Tower tower = AddTower(map, ownerId: 1, tileX: 5, tileY: 5);
        AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 5, tileY: 11);
        SecondarySpriteState head = Assert.IsType<SecondarySpriteState>(tower.SecondarySprite);
        var combat = new CombatSystem(map);

        // The head starts pointing north and the target stands due south, so it needs several
        // ticks of rotation before the first shot.
        Assert.Equal(0x00, head.Angle);

        combat.AdvanceTick();

        Assert.Equal(0u, tower.ShotSequence);
        Assert.NotEqual(0x00, head.Angle);

        for (int tick = 0; tick < 16 && tower.ShotSequence == 0; tick++)
        {
            combat.AdvanceTick();
        }

        Assert.Equal(1u, tower.ShotSequence);
        Assert.Equal(0x80, head.Angle);
        Assert.Equal(8, head.Direction);
        Assert.True(tower.IsFiring);
    }

    /// <summary>
    /// Turns a standing unit towards its target without moving it and without delaying the shot.
    /// </summary>
    [Fact]
    public void AStandingUnitTurnsTowardsItsTargetWhileFiring()
    {
        var map = CreateMap();
        Infantry attacker = AddUnit(map, GunnerDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 5, tileY: 8);
        attacker.AssignAction(UnitActionKind.Attack, victim.Id, victim.Position);
        FixedVector2 position = attacker.Position;

        new CombatSystem(map).AdvanceTick();

        // Firing can start on the same tick as turning.
        Assert.Equal(1u, attacker.ShotSequence);
        Assert.Equal(position, attacker.Position);
        // Due south is 0x80; the unit has started turning clockwise towards it.
        Assert.InRange(attacker.BodyAngle, 0x01, 0x80);
    }

    /// <summary>
    /// Leaves the heading of a moving unit to its path instead of aiming with it.
    /// </summary>
    [Fact]
    public void AMovingUnitKeepsTheHeadingOfItsPath()
    {
        var map = CreateMap();
        Infantry attacker = AddUnit(map, GunnerDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 5, tileY: 8);
        attacker.AssignAction(UnitActionKind.Attack, victim.Id, victim.Position);
        attacker.ApplyMovement(
            attacker.Position,
            FixedVector2.FromPixels(1, 0),
            bodyAngle: 0x40);

        new CombatSystem(map).AdvanceTick();

        Assert.Equal(0x40, attacker.BodyAngle);
    }

    /// <summary>
    /// Reports one firing duration per channel for every definition that has muzzles.
    /// </summary>
    [Fact]
    public void EveryRecoveredChannelHasAPositiveFiringDuration()
    {
        Assert.True(MuzzleCatalog.GetFiringDurationTicks(PlasmaFortressDefinitionId, 0) > 0);
        Assert.True(MuzzleCatalog.GetFiringDurationTicks(GuardCannonDefinitionId, 0) > 0);

        // A definition without recovered geometry still needs a usable duration.
        Assert.True(MuzzleCatalog.GetFiringDurationTicks(definitionId: -1, channelIndex: 0) > 0);
    }

    /// <summary>Creates an open test map with a fixed random seed.</summary>
    /// <returns>The prepared map.</returns>
    private static GameMap CreateMap()
    {
        var map = new GameMap(40, 40);
        map.AssignRandomSeed(20260828);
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
        var unit = new Infantry(
            TilePosition(tileX, tileY),
            maximumHitPoints: 450,
            ownerId,
            definitionId,
            spriteId: 212);
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Adds one operational guard cannon at a tile position.</summary>
    /// <param name="map">The map receiving the tower.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The added tower.</returns>
    private static Tower AddTower(GameMap map, int ownerId, int tileX, int tileY)
    {
        var tower = (Tower)StructureFactory.Create(
            BuildingDefinitionCatalog.Get(GuardCannonDefinitionId),
            TilePosition(tileX, tileY),
            ownerId);
        tower.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        map.AddEntity(tower);
        return tower;
    }

    /// <summary>Gets the centre of one tile in world pixels.</summary>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The tile centre.</returns>
    private static FixedVector2 TilePosition(int tileX, int tileY) =>
        FixedVector2.FromPixels(
            (tileX * MapTile.WidthInPixels) + (MapTile.WidthInPixels / 2),
            (tileY * MapTile.HeightInPixels) + (MapTile.HeightInPixels / 2));
}
