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

using GameAi.AiBotArgon.Managers.Units;
using GameAi.AiBotArgon.Perception;
using GameCoreLib.Ai.Support;
using GameCoreLib.Combat;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Combat;

/// <summary>Combines observed enemy units and defenses for production and technology decisions.</summary>
internal static class ArmyThreats
{
    /// <summary>Gets the enemy types seen in the match and the remembered armed structures at the goal, if any.</summary>
    /// <param name="model">The world model with the enemy types and structures.</param>
    /// <param name="goal">The army's attack target or rally, or null.</param>
    /// <returns>The enemies the army prepares for.</returns>
    internal static EnemyKind[] ExpectedEnemies(WorldModel model, Point? goal) =>
        [.. UnitChoice.SeenEnemies(model), .. TowersAt(model.EnemyStructures, goal)];

    /// <summary>Finds armed structures the squad must clear in stable identifier order.</summary>
    internal static IEnumerable<EnemyKind> TowersAt(IEnumerable<RememberedStructure> structures, Point? goal)
    {
        const int radiusSquared = Squad.ClearRadiusInTiles * Squad.ClearRadiusInTiles;
        foreach (RememberedStructure structure in structures.OrderBy(structure => structure.Id))
        {
            if (goal is Point tile && CombatDefinitionCatalog.TryGet(structure.DefinitionId, out CombatDefinition? combat) &&
                combat.IsArmed && combat.HasUsableRange &&
                SquadTargeting.SquaredDistance(AiGeometry.GetTile(structure.Position), tile) <= radiusSquared)
            {
                yield return new EnemyKind(combat, false, 1);
            }
        }
    }
}
