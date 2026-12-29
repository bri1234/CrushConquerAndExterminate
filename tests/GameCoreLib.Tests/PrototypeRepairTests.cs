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
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the repair assembly of a modular vehicle.
/// </summary>
public sealed class PrototypeRepairTests
{
    /// <summary>The module-table index of the Remnants repair assembly.</summary>
    private const int RepairWeaponIndex = 6;

    /// <summary>The module-table index of the Remnants radar assembly.</summary>
    private const int RadarWeaponIndex = 9;

    /// <summary>The small Remnants prototype chassis.</summary>
    private const int ChassisDefinitionId = 133;

    /// <summary>
    /// Verifies that exactly the three repair assemblies can repair, and stay unarmed.
    /// </summary>
    [Fact]
    public void OnlyTheRepairAssembliesCanRepair()
    {
        var map = CreateMap();
        foreach (PrototypeWeaponDefinition weapon in PrototypeWeaponCatalog.All)
        {
            int definitionId = 133 +
                (weapon.WeaponIndex % PrototypeModuleCatalog.FactionVariantCount);
            MobileEntity unit = AddPrototype(map, definitionId, weapon.WeaponIndex, 1, 1);

            Assert.Equal(
                weapon.Role == PrototypeWeaponRole.Repair,
                PrototypeRepairSystem.IsRepairer(unit));
            Assert.True(CombatLoadoutResolver.TryResolve(unit, out CombatDefinition? loadout));
            Assert.Equal(weapon.Role == PrototypeWeaponRole.Weapon, loadout.IsArmed);
        }
    }

    /// <summary>Idle repairers help a nearby stationary ally without overriding a move order.</summary>
    [Fact]
    public void AutomaticRepairRespectsMoveOrdersAndDistance()
    {
        var map = CreateMap();
        MobileEntity repairer = AddPrototype(map, ChassisDefinitionId, RepairWeaponIndex, 5, 5);
        MobileEntity near = AddPrototype(map, ChassisDefinitionId, RadarWeaponIndex, 6, 5);
        MobileEntity far = AddPrototype(map, ChassisDefinitionId, RadarWeaponIndex, 12, 5);
        near.ApplyDamage(6);
        far.ApplyDamage(50);
        AimAt(repairer, near);
        var repairs = new PrototypeRepairSystem(map);

        repairer.AssignDestination(far.Position);
        repairs.AdvanceTick();
        Assert.Null(repairer.PendingActionKind);
        Assert.Equal(far.Position, repairer.Destination);

        repairer.CancelActionAndMovement();
        repairs.AdvanceTick();
        Assert.Equal(near.MaximumHitPoints, near.HitPoints);
        repairs.AdvanceTick();
        repairs.AdvanceTick();
        Assert.Null(repairer.PendingActionKind);
    }

    /// <summary>
    /// Verifies that a damaged neighbour gains exactly the repair rate per tick.
    /// </summary>
    [Fact]
    public void AdjacentTargetGainsTheRepairRatePerTick()
    {
        var map = CreateMap();
        MobileEntity repairer = AddPrototype(map, ChassisDefinitionId, RepairWeaponIndex, 5, 5);
        MobileEntity target = AddPrototype(map, ChassisDefinitionId, RadarWeaponIndex, 6, 5);
        target.ApplyDamage(100);
        Order(repairer, target);
        AimAt(repairer, target);
        var repairs = new PrototypeRepairSystem(map);

        int before = target.HitPoints;
        repairs.AdvanceTick();
        Assert.Equal(before + PrototypeRepairSystem.RepairPerTick, target.HitPoints);

        repairs.AdvanceTick();
        Assert.Equal(before + (2 * PrototypeRepairSystem.RepairPerTick), target.HitPoints);
        Assert.True(repairer.FiringTicks > 0);
    }

    /// <summary>
    /// Verifies that repairing stops at the maximum and gives the order up.
    /// </summary>
    [Fact]
    public void RepairStopsAtFullHitPoints()
    {
        var map = CreateMap();
        MobileEntity repairer = AddPrototype(map, ChassisDefinitionId, RepairWeaponIndex, 5, 5);
        MobileEntity target = AddPrototype(map, ChassisDefinitionId, RadarWeaponIndex, 6, 5);
        target.ApplyDamage(4);
        Order(repairer, target);
        AimAt(repairer, target);
        var repairs = new PrototypeRepairSystem(map);

        repairs.AdvanceTick();
        Assert.Equal(target.MaximumHitPoints, target.HitPoints);

        repairs.AdvanceTick();
        Assert.Null(repairer.PendingActionKind);
    }

    /// <summary>
    /// Verifies that a distant target is approached instead of repaired.
    /// </summary>
    [Fact]
    public void DistantTargetIsApproachedInsteadOfRepaired()
    {
        var map = CreateMap();
        MobileEntity repairer = AddPrototype(map, ChassisDefinitionId, RepairWeaponIndex, 5, 5);
        MobileEntity target = AddPrototype(map, ChassisDefinitionId, RadarWeaponIndex, 12, 5);
        target.ApplyDamage(100);
        Order(repairer, target);

        int before = target.HitPoints;
        new PrototypeRepairSystem(map).AdvanceTick();

        Assert.Equal(before, target.HitPoints);
        Assert.Equal(UnitActionKind.RepairUnit, repairer.PendingActionKind);
        Assert.Equal(target.Position, repairer.Destination);
    }

    /// <summary>
    /// Verifies that the assembly has to finish turning before it repairs.
    /// </summary>
    [Fact]
    public void AssemblyTurnsBeforeItRepairs()
    {
        var map = CreateMap();
        MobileEntity repairer = AddPrototype(map, ChassisDefinitionId, RepairWeaponIndex, 5, 5);
        MobileEntity target = AddPrototype(map, ChassisDefinitionId, RadarWeaponIndex, 5, 4);
        target.ApplyDamage(100);
        Order(repairer, target);

        // The assembly starts pointing south while the target stands to the north.
        repairer.SecondarySprite!.Angle = 0x80;
        int before = target.HitPoints;

        var repairs = new PrototypeRepairSystem(map);
        repairs.AdvanceTick();
        Assert.Equal(before, target.HitPoints);
        Assert.NotEqual(0x80, repairer.SecondarySprite.Angle);

        for (int tick = 0; tick < 16; tick++)
        {
            repairs.AdvanceTick();
        }

        Assert.True(target.HitPoints > before);
    }

    /// <summary>
    /// Verifies that a unit of another player is no repair target.
    /// </summary>
    [Fact]
    public void ForeignUnitIsNoRepairTarget()
    {
        var map = CreateMap();
        MobileEntity target = AddPrototype(map, ChassisDefinitionId, RadarWeaponIndex, 6, 5);
        target.ApplyDamage(100);

        Assert.True(PrototypeRepairSystem.CanBeRepaired(target, target.OwnerId));
        Assert.False(PrototypeRepairSystem.CanBeRepaired(target, target.OwnerId + 1));
    }

    /// <summary>
    /// Verifies that an undamaged unit is no repair target.
    /// </summary>
    [Fact]
    public void UndamagedUnitIsNoRepairTarget()
    {
        var map = CreateMap();
        MobileEntity target = AddPrototype(map, ChassisDefinitionId, RadarWeaponIndex, 6, 5);

        Assert.False(PrototypeRepairSystem.CanBeRepaired(target, target.OwnerId));
    }

    /// <summary>Creates an empty open map.</summary>
    /// <returns>The prepared map.</returns>
    private static GameMap CreateMap()
    {
        var map = new GameMap(40, 40);
        map.AssignRandomSeed(20260901);
        return map;
    }

    /// <summary>Orders one repairer to work on a target.</summary>
    /// <param name="repairer">The repairing vehicle.</param>
    /// <param name="target">The entity to repair.</param>
    private static void Order(MobileEntity repairer, GameEntity target) =>
        repairer.AssignAction(UnitActionKind.RepairUnit, target.Id, target.Position);

    /// <summary>Points the repair assembly at its target so it can work at once.</summary>
    /// <param name="repairer">The repairing vehicle.</param>
    /// <param name="target">The entity to repair.</param>
    private static void AimAt(MobileEntity repairer, GameEntity target)
    {
        SecondarySpriteState mount = repairer.SecondarySprite
            ?? throw new InvalidOperationException("The repairer carries no assembly.");
        mount.Angle = KkndDirectionAngle.FromVector(
            (target.Position.X - repairer.Position.X).RawValue,
            (target.Position.Y - repairer.Position.Y).RawValue,
            fallback: 0);
        mount.Direction = KkndDirectionAngle.ToSixteenDirection(mount.Angle);
    }

    /// <summary>Adds one assembled modular vehicle at a tile position.</summary>
    /// <param name="map">The map receiving the vehicle.</param>
    /// <param name="definitionId">The chassis entity definition.</param>
    /// <param name="weaponIndex">The module-table index of the upper assembly.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The added vehicle.</returns>
    private static MobileEntity AddPrototype(
        GameMap map,
        int definitionId,
        int weaponIndex,
        int tileX,
        int tileY)
    {
        var configuration = new PrototypeConfiguration(
            PrototypeChassisResolver.GetChassisSize(definitionId),
            weaponIndex);
        MobileEntity unit = UnitFactory.Create(
            UnitDefinitionCatalog.Get(definitionId),
            TilePosition(tileX, tileY),
            ownerId: 1,
            Guid.NewGuid(),
            armorUpgradeLevel: 0,
            configuration.ToConfigurationWord());
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Gets the centre of one map tile in world pixels.</summary>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The world position of the tile centre.</returns>
    private static FixedVector2 TilePosition(int tileX, int tileY) =>
        new(
            Fixed64.FromInt32(tileX * MapTile.WidthInPixels + (MapTile.WidthInPixels / 2)),
            Fixed64.FromInt32(tileY * MapTile.HeightInPixels + (MapTile.HeightInPixels / 2)));
}
