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

using GameCoreLib.Ai;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Map;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;

namespace GameAi.AiBotHelium.Knowledge;

/// <summary>Resolves combat capabilities from entity definitions.</summary>
internal static class DefinitionTraits
{
    /// <summary>Gets whether a definition has an attack channel (definition flag 2).</summary>
    /// <param name="definitionId">The entity-definition identifier.</param>
    /// <returns>Whether the definition is armed.</returns>
    public static bool IsArmed(int definitionId) =>
        CombatDefinitionCatalog.TryGet(definitionId, out CombatDefinition? definition) && definition.IsArmed;

    /// <summary>Gets whether an observed unit has an attack channel, counting the weapon of a modular vehicle.</summary>
    /// <param name="unit">The observed unit.</param>
    /// <returns>Whether the unit is armed.</returns>
    public static bool IsArmed(AiMobileObservation unit) =>
        CombatLoadoutResolver.TryResolve(unit.DefinitionId, unit.PrototypeConfigurationWord, out CombatDefinition? definition) &&
        definition.IsArmed;

    /// <summary>Checks whether a mobile unit contributes to the combat inventory.</summary>
    /// <param name="unit">The observed unit.</param>
    /// <returns>Whether this unit advances production rotation and counts toward the quota.</returns>
    public static bool CountsAsCombatUnit(AiMobileObservation unit) =>
        IsArmed(unit) || PrototypeChassisResolver.IsChassisDefinition(unit.DefinitionId);

    /// <summary>Gets whether one of a definition's weapons can attack aircraft.</summary>
    /// <param name="definitionId">The entity-definition identifier.</param>
    /// <returns>Whether the definition has anti-air capability.</returns>
    public static bool CanAttackAircraft(int definitionId) =>
        CombatDefinitionCatalog.TryGet(definitionId, out CombatDefinition? definition) && CanAttackAircraft(definition);

    /// <summary>Gets whether an observed modular vehicle carries an anti-air weapon.</summary>
    /// <param name="unit">The observed unit.</param>
    /// <returns>Whether the unit is a modular vehicle with anti-air capability.</returns>
    public static bool IsAntiAirPrototype(AiMobileObservation unit) =>
        unit.PrototypeConfigurationWord != 0 &&
        CombatLoadoutResolver.TryResolve(unit.DefinitionId, unit.PrototypeConfigurationWord, out CombatDefinition? definition) &&
        CanAttackAircraft(definition);

    /// <summary>Gets whether a definition flies.</summary>
    /// <param name="definitionId">The entity-definition identifier.</param>
    /// <returns>Whether the definition is an aircraft.</returns>
    public static bool IsAircraft(int definitionId) =>
        UnitDefinitionCatalog.TryGet(definitionId, out UnitDefinition? unit) &&
        unit.MovementType == UnitMovementType.Air;

    /// <summary>Gets the damage class of a definition.</summary>
    /// <param name="definitionId">The entity-definition identifier.</param>
    /// <param name="fallback">The class of a definition without combat values.</param>
    /// <returns>The target class.</returns>
    public static DamageClass GetTargetClass(int definitionId, DamageClass fallback) =>
        CombatDefinitionCatalog.TryGet(definitionId, out CombatDefinition? definition)
            ? definition.TargetClass
            : fallback;

    /// <summary>Gets whether a definition is a wall or an energy barrier (entity kind 6).</summary>
    /// <param name="definitionId">The entity-definition identifier.</param>
    /// <returns>Whether the definition is a fence.</returns>
    public static bool IsFence(int definitionId) =>
        BuildingDefinitionCatalog.TryGet(definitionId, out BuildingDefinition? building) &&
        building.Family is BuildingFamily.Wall or BuildingFamily.Barrier;

    /// <summary>Gets the longest anti-air tower range in whole tiles across all factions.</summary>
    public static int LargestAntiAirTowerRangeInTiles
    {
        get;
    } = BuildingDefinitionCatalog.All
        .Where(building => building.Family == BuildingFamily.Tower && CanAttackAircraft(building.Id))
        .Select(building => CombatDefinitionCatalog.Get(building.Id).MaximumRangeInPixels / MapTile.WidthInPixels)
        .DefaultIfEmpty(0)
        .Max();

    /// <summary>Gets whether one of a combat definition's weapons can attack aircraft.</summary>
    /// <param name="definition">The combat values.</param>
    /// <returns>Whether the definition has anti-air capability.</returns>
    private static bool CanAttackAircraft(CombatDefinition definition) =>
        CombatDefinitionCatalog.GetWeapons(definition).Any(weapon => weapon.Flags.HasFlag(WeaponFlags.CanTargetAir));
}
