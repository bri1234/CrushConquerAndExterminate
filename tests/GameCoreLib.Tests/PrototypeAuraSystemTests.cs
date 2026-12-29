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

using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the temporary effects the modular aura assemblies radiate.
/// </summary>
public sealed class PrototypeAuraSystemTests
{
    /// <summary>The module-table index of the Ashborn berserker assembly.</summary>
    private const int BerserkerWeaponIndex = 25;

    /// <summary>The module-table index of the Mechanoids shield assembly.</summary>
    private const int ShieldWeaponIndex = 26;

    /// <summary>The module-table index of the Remnants jammer assembly.</summary>
    private const int JammerWeaponIndex = 21;

    /// <summary>The module-table index of the Remnants radar assembly.</summary>
    private const int RadarWeaponIndex = 9;

    /// <summary>
    /// Verifies that the berserker assembly raises the damage of everything in range.
    /// </summary>
    [Fact]
    public void BerserkerRaisesTheDamageBonusInRange()
    {
        var map = CreateMap();
        MobileEntity carrier = AddPrototype(map, 137, BerserkerWeaponIndex, tileX: 5, tileY: 5);
        Infantry near = AddInfantry(map, tileX: 7, tileY: 5);
        Infantry far = AddInfantry(map, tileX: 12, tileY: 5);

        new PrototypeAuraSystem(map).AdvanceTick();

        Assert.Equal(PrototypeAuraSystem.BerserkerBonus, carrier.TemporaryAttackBonus);
        Assert.Equal(PrototypeAuraSystem.BerserkerBonus, near.TemporaryAttackBonus);
        Assert.Equal(0, far.TemporaryAttackBonus);
    }

    /// <summary>
    /// Verifies that two overlapping berserker auras stop at the documented limit.
    /// </summary>
    [Fact]
    public void OverlappingBerserkerAurasStopAtTheLimit()
    {
        var map = CreateMap();
        AddPrototype(map, 137, BerserkerWeaponIndex, tileX: 5, tileY: 5);
        AddPrototype(map, 137, BerserkerWeaponIndex, tileX: 6, tileY: 5);
        AddPrototype(map, 137, BerserkerWeaponIndex, tileX: 7, tileY: 5);
        Infantry victim = AddInfantry(map, tileX: 6, tileY: 6);

        new PrototypeAuraSystem(map).AdvanceTick();

        Assert.Equal(PrototypeAuraSystem.BerserkerBonusLimit, victim.TemporaryAttackBonus);
    }

    /// <summary>
    /// Verifies that the shield assembly and the armour module share one armour value.
    /// </summary>
    [Fact]
    public void ShieldAndArmorModuleAddIntoTheSameArmorValue()
    {
        var map = CreateMap();
        MobileEntity shield = AddPrototype(map, 141, ShieldWeaponIndex, tileX: 5, tileY: 5);
        MobileEntity armored = AddPrototype(
            map,
            141,
            RadarWeaponIndex + 2,
            tileX: 6,
            tileY: 5,
            PrototypeSupportModules.Armor);

        new PrototypeAuraSystem(map).AdvanceTick();

        Assert.Equal(PrototypeAuraSystem.ShieldBonus, shield.TemporaryArmorBonus);
        Assert.Equal(
            PrototypeAuraSystem.ArmorModuleBonus + PrototypeAuraSystem.ShieldBonus,
            armored.TemporaryArmorBonus);
    }

    /// <summary>
    /// Verifies that carriers apply in identifier order, whatever order the map holds them in.
    /// </summary>
    /// <remarks>
    /// The armour module adds without a limit and the shield up to one, so the order decides the
    /// result and has to be the same on every machine of a lockstep match.
    /// </remarks>
    /// <param name="armorCarrierId">The last identifier digit of the armour carrier.</param>
    /// <param name="expectedArmor">The expected armour value of the armour carrier.</param>
    [Theory]
    [InlineData(1, PrototypeAuraSystem.ShieldBonusLimit)]
    [InlineData(9, PrototypeAuraSystem.ShieldBonusLimit + PrototypeAuraSystem.ArmorModuleBonus)]
    public void CarriersApplyInIdentifierOrder(int armorCarrierId, int expectedArmor)
    {
        var map = CreateMap();
        AddPrototype(map, 141, ShieldWeaponIndex, tileX: 5, tileY: 5, entityId: IdOf(5));
        AddPrototype(map, 141, ShieldWeaponIndex, tileX: 5, tileY: 6, entityId: IdOf(6));
        MobileEntity armored = AddPrototype(
            map,
            141,
            RadarWeaponIndex + 2,
            tileX: 6,
            tileY: 5,
            PrototypeSupportModules.Armor,
            IdOf(armorCarrierId));

        new PrototypeAuraSystem(map).AdvanceTick();

        Assert.Equal(expectedArmor, armored.TemporaryArmorBonus);
    }

    /// <summary>
    /// Verifies that the jammer assembly and the stealth module hide from the minimap.
    /// </summary>
    [Fact]
    public void JammerAndStealthHideFromTheEnemyMinimap()
    {
        var map = CreateMap();
        MobileEntity jammer = AddPrototype(map, 133, JammerWeaponIndex, tileX: 5, tileY: 5);
        Infantry near = AddInfantry(map, tileX: 7, tileY: 5);
        Infantry far = AddInfantry(map, tileX: 12, tileY: 5);
        MobileEntity stealth = AddPrototype(
            map,
            133,
            RadarWeaponIndex,
            tileX: 20,
            tileY: 20,
            PrototypeSupportModules.Stealth);

        new PrototypeAuraSystem(map).AdvanceTick();

        Assert.True(jammer.IsHiddenFromEnemyMinimap);
        Assert.True(near.IsHiddenFromEnemyMinimap);
        Assert.False(far.IsHiddenFromEnemyMinimap);
        Assert.True(stealth.IsHiddenFromEnemyMinimap);
    }

    /// <summary>
    /// Verifies that the effects are rebuilt rather than accumulated across ticks.
    /// </summary>
    [Fact]
    public void EffectsAreClearedWhenTheCarrierIsGone()
    {
        var map = CreateMap();
        MobileEntity carrier = AddPrototype(map, 141, ShieldWeaponIndex, tileX: 5, tileY: 5);
        Infantry near = AddInfantry(map, tileX: 6, tileY: 5);
        var auras = new PrototypeAuraSystem(map);

        auras.AdvanceTick();
        Assert.Equal(PrototypeAuraSystem.ShieldBonus, near.TemporaryArmorBonus);

        carrier.ApplyDamage(carrier.HitPoints);
        auras.AdvanceTick();

        Assert.Equal(0, near.TemporaryArmorBonus);
    }

    /// <summary>
    /// Verifies that the shield reduction reaches the damage calculation.
    /// </summary>
    [Fact]
    public void ShieldReducesIncomingDamage()
    {
        var map = CreateMap();
        Infantry victim = AddInfantry(map, tileX: 6, tileY: 5);
        CombatDefinition definition = CombatDefinitionCatalog.Get(victim.DefinitionId);
        int bare = DamageResolver.GetArmorPercent(map.CombatBalance, victim, definition);

        AddPrototype(map, 141, ShieldWeaponIndex, tileX: 5, tileY: 5);
        new PrototypeAuraSystem(map).AdvanceTick();

        Assert.Equal(bare + 20, DamageResolver.GetArmorPercent(map.CombatBalance, victim, definition));
    }

    /// <summary>Creates an empty open map.</summary>
    /// <returns>The prepared map.</returns>
    private static GameMap CreateMap()
    {
        var map = new GameMap(40, 40);
        map.AssignRandomSeed(20260901);
        return map;
    }

    /// <summary>Adds one assembled modular vehicle at a tile position.</summary>
    /// <param name="map">The map receiving the vehicle.</param>
    /// <param name="definitionId">The chassis entity definition.</param>
    /// <param name="weaponIndex">The module-table index of the upper assembly.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <param name="modules">The mounted support modules.</param>
    /// <param name="entityId">The vehicle's identifier, or null for a new one.</param>
    /// <returns>The added vehicle.</returns>
    private static MobileEntity AddPrototype(
        GameMap map,
        int definitionId,
        int weaponIndex,
        int tileX,
        int tileY,
        PrototypeSupportModules modules = PrototypeSupportModules.None,
        Guid? entityId = null)
    {
        var configuration = new PrototypeConfiguration(
            PrototypeChassisResolver.GetChassisSize(definitionId),
            weaponIndex,
            modules);
        MobileEntity unit = UnitFactory.Create(
            UnitDefinitionCatalog.Get(definitionId),
            TilePosition(tileX, tileY),
            ownerId: 1,
            entityId ?? Guid.NewGuid(),
            armorUpgradeLevel: 0,
            configuration.ToConfigurationWord());
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Creates an identifier that sorts by one number.</summary>
    /// <param name="number">The sort position.</param>
    /// <returns>The identifier.</returns>
    private static Guid IdOf(int number) => new(number, 0, 0, new byte[8]);

    /// <summary>Adds one machine gunner at a tile position.</summary>
    /// <param name="map">The map receiving the unit.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The added unit.</returns>
    private static Infantry AddInfantry(GameMap map, int tileX, int tileY)
    {
        var unit = new Infantry(
            TilePosition(tileX, tileY),
            maximumHitPoints: 450,
            ownerId: 2,
            definitionId: 6,
            spriteId: 212);
        unit.RestorePersistentState(Guid.NewGuid());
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
