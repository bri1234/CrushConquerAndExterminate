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

using GameCoreLib.Entity;
using GameCoreLib.Navigation;
using GameCoreLib.Production.Prototypes;

namespace GameCoreLib.Production;

/// <summary>
/// Creates completed mobile entities from validated unit definitions.
/// </summary>
internal static class UnitFactory
{
    /// <summary>
    /// Creates a completed unit and restores its deterministic runtime identity.
    /// </summary>
    /// <param name="definition">The runtime definition of the produced unit.</param>
    /// <param name="position">The spawn position in world pixels.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="entityId">The deterministic entity identifier.</param>
    /// <param name="armorUpgradeLevel">The captured weapons upgrade level.</param>
    /// <param name="prototypeConfigurationWord">
    /// The configuration word of a modular prototype, or zero for a regular unit.
    /// </param>
    internal static MobileEntity Create(
        UnitDefinition definition,
        FixedVector2 position,
        int ownerId,
        Guid entityId,
        int armorUpgradeLevel,
        int prototypeConfigurationWord = 0)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (entityId == Guid.Empty)
        {
            throw new ArgumentException("The unit identifier must not be empty.", nameof(entityId));
        }

        MobileEntity unit = definition.Kind switch
        {
            ProductionProductKind.Infantry => new Infantry(
                position,
                definition.MaximumHitPoints,
                ownerId,
                definition.DefinitionId,
                definition.SpriteId),
            ProductionProductKind.Vehicle => new Vehicle(
                position,
                definition.MaximumHitPoints,
                ownerId,
                definition.DefinitionId,
                definition.SpriteId),
            ProductionProductKind.Aircraft => new Aircraft(
                position,
                definition.MaximumHitPoints,
                ownerId,
                definition.DefinitionId,
                definition.SpriteId),
            _ => throw new InvalidOperationException(
                $"Unit definition {definition.DefinitionId} has unsupported kind {definition.Kind}."),
        };
        unit.RestorePersistentState(entityId);
        unit.RestoreProductionState(armorUpgradeLevel, prototypeConfigurationWord);
        if (unit is Aircraft)
        {
            // A new aircraft is parked and therefore faces a landing approach.
            unit.ApplyRotation(AircraftFlightRules.SouthEastLandingAngle);
        }

        int? secondarySpriteId = definition.SecondarySpriteId;
        if (prototypeConfigurationWord != 0)
        {
            if (!PrototypeRuntimeResolver.TryResolve(
                    definition.DefinitionId,
                    prototypeConfigurationWord,
                    out _,
                    out PrototypeWeaponDefinition? weapon))
            {
                throw new InvalidOperationException(
                    $"Prototype definition {definition.DefinitionId} and configuration word " +
                    $"0x{prototypeConfigurationWord:X4} do not match.");
            }

            secondarySpriteId = weapon.SpriteId;
        }

        if (secondarySpriteId is int resolvedSecondarySpriteId)
        {
            unit.SecondarySprite = new SecondarySpriteState(resolvedSecondarySpriteId)
            {
                Direction = unit.Direction,
                Angle = unit.BodyAngle,
            };
        }

        return unit;
    }
}
