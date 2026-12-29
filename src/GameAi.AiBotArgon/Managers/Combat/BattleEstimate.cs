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


using GameAi.AiBotArgon.Perception;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Combat;

/// <summary>Gathers the enemies around a squad for the comparison of <see cref="CombatForce"/>.</summary>
/// <remarks>
/// The enemy side counts the known armed units and the remembered armed structures within
/// <see cref="SquadTargeting.AwarenessRadiusInTiles"/> of the squad's center; a tower out of sight still shoots,
/// and enemies that do not fire yet join the fight within seconds.
/// </remarks>
internal static class BattleEstimate
{
    /// <summary>Gathers the enemies around a tile.</summary>
    /// <param name="model">The world model with the known units and the remembered structures.</param>
    /// <param name="center">The squad's center.</param>
    /// <returns>The armed enemies within the awareness radius.</returns>
    internal static CombatForce EnemiesAround(WorldModel model, Point center)
    {
        const int radiusSquared = SquadTargeting.AwarenessRadiusInTiles * SquadTargeting.AwarenessRadiusInTiles;
        var enemies = new CombatForce();
        foreach (AiMobileObservation unit in (model.Current?.KnownEnemyUnits ?? [])
                     .Where(unit => SquadTargeting.SquaredDistance(AiGeometry.GetTile(unit.Position), center) <= radiusSquared))
        {
            enemies.Add(unit);
        }

        foreach (RememberedStructure structure in model.EnemyStructures
                     .Where(structure => SquadTargeting.SquaredDistance(AiGeometry.GetTile(structure.Position), center) <= radiusSquared))
        {
            enemies.Add(structure);
        }

        return enemies;
    }
}
