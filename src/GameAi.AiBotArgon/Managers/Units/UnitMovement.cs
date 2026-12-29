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

using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;

namespace GameAi.AiBotArgon.Managers.Units;

/// <summary>Names the fighters whose movement rules decide where the army can go.</summary>
/// <remarks>
/// Ground vehicles pass land only, infantry also medium water and trees, amphibious vehicles also deep water. Every
/// faction has two amphibious vehicles. On MLTI_15 they are the only units that reach the enemy's island: a ground
/// vehicle reaches 1207 tiles from Argon's start there, an amphibious one 16445, the enemy start among them.
/// </remarks>
internal static class UnitMovement
{
    /// <summary>Gets the cheapest ground vehicle among a faction's fighters, which passes land only.</summary>
    /// <param name="faction">The faction.</param>
    /// <returns>The definition, or null when the faction has none.</returns>
    internal static int? GroundDefinitionId(GameSpriteFaction faction) => Cheapest(faction, UnitMovementType.Ground);

    /// <summary>Gets the cheapest amphibious vehicle among a faction's fighters, which also crosses deep water.</summary>
    /// <param name="faction">The faction.</param>
    /// <returns>The definition, or null when the faction has none.</returns>
    internal static int? AmphibiousDefinitionId(GameSpriteFaction faction) =>
        Cheapest(faction, UnitMovementType.Amphibious);

    /// <summary>Checks whether a unit definition crosses deep water.</summary>
    /// <param name="definitionId">The unit definition.</param>
    /// <returns>True for an amphibious unit.</returns>
    internal static bool IsAmphibious(int definitionId) =>
        UnitDefinitionCatalog.TryGet(definitionId, out UnitDefinition? unit) &&
        unit.MovementType == UnitMovementType.Amphibious;

    /// <summary>Gets the cheapest fighter of a faction with a movement type, then the lowest identifier.</summary>
    private static int? Cheapest(GameSpriteFaction faction, UnitMovementType movementType) =>
        UnitChoice.Fighters(faction)
            .Where(product => UnitDefinitionCatalog.TryGet(product.DefinitionId, out UnitDefinition? unit) &&
                unit.MovementType == movementType)
            .OrderBy(product => product.Cost)
            .ThenBy(product => product.DefinitionId)
            .Select(product => (int?)product.DefinitionId)
            .FirstOrDefault();
}
