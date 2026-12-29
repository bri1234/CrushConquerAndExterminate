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

namespace GameAi.AiBotArgon.Managers.CampDefense;

/// <summary>A visible enemy unit or armed structure that defenders may attack.</summary>
/// <param name="Id">The target's identifier.</param>
/// <param name="Tile">The target's tile.</param>
/// <param name="AreaId">The camp area whose threat contains the target.</param>
/// <param name="HitPoints">The target's remaining hit points.</param>
/// <param name="Unit">The observed unit, when the target is mobile.</param>
/// <param name="Structure">The observed structure, when the target is a building.</param>
internal readonly record struct CampTarget(Guid Id, Point Tile, int AreaId, int HitPoints,
    AiMobileObservation? Unit, AiStructureObservation? Structure)
{
    /// <summary>Lists the visible targets of all current threats.</summary>
    internal static Dictionary<Guid, CampTarget> FindTargets(IReadOnlyDictionary<int, CampSectorThreat> threats)
    {
        var targets = new Dictionary<Guid, CampTarget>();
        foreach ((int areaId, CampSectorThreat threat) in threats)
        {
            foreach (AiMobileObservation enemy in threat.VisibleEnemies)
            {
                targets.TryAdd(enemy.Id, new CampTarget(enemy.Id, AiGeometry.GetCell(enemy.Position),
                    areaId, enemy.HitPoints, enemy, null));
            }

            foreach (AiStructureObservation structure in threat.VisibleStructures)
            {
                targets.TryAdd(structure.Id, new CampTarget(structure.Id,
                    AiGeometry.GetTile(structure.Position), areaId, structure.HitPoints, null, structure));
            }
        }

        return targets;
    }

    /// <summary>Estimates direct weapon damage of a defender against a target.</summary>
    internal int DamageFrom(AiMobileObservation defender) =>
        Unit is { } enemy
            ? CombatPower.DamageAgainst(defender, enemy)
            : CombatPower.DamageAgainst(defender, Structure!);
}
