/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;

namespace GameCoreLib.Multiplayer;

/// <summary>
/// Resolves the effective fog-of-war sight range of one gameplay entity.
/// </summary>
public static class SightRangeResolver
{
    /// <summary>The extended sight range supplied by a radar vehicle.</summary>
    public const int RadarSightRangeInTiles = 20;

    /// <summary>The extra sight a sufficiently upgraded weapons building supplies.</summary>
    public const int WeaponsBuildingSightBonusInTiles = 20;

    /// <summary>The upgrade level at which a weapons building extends its own sight.</summary>
    public const int WeaponsBuildingSightUpgradeLevel = 3;

    /// <summary>
    /// Gets the circular sight radius supplied by one living unit or structure.
    /// </summary>
    /// <param name="entity">The prospective sight source.</param>
    /// <returns>The non-negative sight radius in map tiles.</returns>
    public static int GetSightRangeInTiles(GameEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return entity switch
        {
            MobileEntity unit => GetSightRangeInTiles(
                unit.DefinitionId,
                unit.PrototypeConfigurationWord,
                0),
            Building building => GetSightRangeInTiles(
                building.DefinitionId,
                0,
                building.UpgradeLevel),
            StructureEntity structure => GetSightRangeInTiles(structure.DefinitionId, 0, 0),
            _ => 0,
        };
    }

    /// <summary>
    /// Gets the circular sight radius one definition supplies in a given configuration.
    /// </summary>
    /// <remarks>
    /// Sight is not the plain combat-definition value: a radar assembly replaces it and an
    /// upgraded weapons building extends it. A computer player reading the world through
    /// immutable observations holds a definition identifier rather than a living entity, so the
    /// rule has to be answerable from one.
    /// </remarks>
    /// <param name="definitionId">The stable unit- or building-definition identifier.</param>
    /// <param name="prototypeConfigurationWord">The modular configuration word, or zero.</param>
    /// <param name="upgradeLevel">The building upgrade level, or zero for a unit.</param>
    /// <returns>The non-negative sight radius in map tiles.</returns>
    public static int GetSightRangeInTiles(
        int definitionId,
        int prototypeConfigurationWord,
        int upgradeLevel)
    {
        int baseRange = CombatLoadoutResolver.TryResolve(
            definitionId,
            prototypeConfigurationWord,
            out CombatDefinition? definition)
            ? definition.SightRangeInTiles
            : 0;
        if (upgradeLevel >= WeaponsBuildingSightUpgradeLevel &&
            UpgradeEffectResolver.IsFactionWideWeaponsBuilding(definitionId))
        {
            return checked(baseRange + WeaponsBuildingSightBonusInTiles);
        }

        return IsRadarVehicle(definitionId, prototypeConfigurationWord)
            ? Math.Max(baseRange, RadarSightRangeInTiles)
            : baseRange;
    }

    /// <summary>
    /// Determines whether a modular configuration carries one of the faction radar assemblies.
    /// </summary>
    /// <param name="definitionId">The stable unit-definition identifier.</param>
    /// <param name="prototypeConfigurationWord">The modular configuration word, or zero.</param>
    /// <returns>Whether the combination carries radar.</returns>
    public static bool IsRadarVehicle(int definitionId, int prototypeConfigurationWord) =>
        CombatLoadoutResolver.TryGetUpperAssembly(
            definitionId,
            prototypeConfigurationWord,
            out PrototypeWeaponDefinition? weapon) &&
        weapon.Role == PrototypeWeaponRole.Radar;

}
