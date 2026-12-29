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
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Strategy;

/// <summary>Finds where the army works with the allies: the allied army in the field and an allied camp under attack.</summary>
/// <remarks>
/// <list type="bullet">
/// <item><description><b>Allied army:</b> at least <see cref="MinimumArmyUnits"/> armed allied ground units farther than
/// <see cref="CampRadiusInTiles"/> from every allied structure. Their mean tile is where the allies fight; with
/// <c>AllyWin</c> the strategy attacks, among the places its army beats, the one nearest to it.</description></item>
/// <item><description><b>Allied camp under attack:</b> the allied structure with the strongest armed enemy ground units
/// remembered at a current position within <see cref="ThreatRadiusInTiles"/>. The place is the structure, which stays
/// put while the attackers move, so that an approval does not lapse.</description></item>
/// </list>
/// Allies are never targets: every place comes from the remembered enemy structures and units.
/// </remarks>
internal static class AllySupport
{
    /// <summary>The distance from every allied structure beyond which an allied unit counts as out in the field.</summary>
    internal const int CampRadiusInTiles = 20;

    /// <summary>The fewest allied units in the field that count as an army.</summary>
    internal const int MinimumArmyUnits = 4;

    /// <summary>The distance from an allied structure within which an armed enemy attacks it.</summary>
    internal const int ThreatRadiusInTiles = 15;

    /// <summary>Gets the mean tile of the allied army in the field.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <returns>The tile, or null without an allied army in the field.</returns>
    internal static Point? FindAlliedArmy(AiWorldView world)
    {
        Point[] structures = [.. world.AlliedStructureObservations.Select(structure =>
            AiGeometry.GetTile(structure.Position))];
        Point[] field = [.. world.AlliedUnitObservations
            .Where(unit => !unit.IsAirborne && CombatPower.Of(unit, againstAir: false) > 0)
            .Select(unit => AiGeometry.GetTile(unit.Position))
            .Where(tile => structures.All(structure => Distance(tile, structure) > CampRadiusInTiles))];
        return field.Length < MinimumArmyUnits
            ? null
            : new Point((int)field.Average(tile => tile.X), (int)field.Average(tile => tile.Y));
    }

    /// <summary>Finds the allied structure under the strongest attack.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="home">The own headquarters tile, from which the distance counts.</param>
    /// <param name="army">The own army.</param>
    /// <param name="armyPower">The strength of the army, on whose scale the attackers are rated.</param>
    /// <returns>
    /// The place: the structure's tile, the strongest attacking enemy as owner, the price of the attackers as value
    /// and their strength as defense; or null while no allied structure is attacked.
    /// </returns>
    internal static AttackCandidate? FindAllyUnderAttack(DecisionContext context, Point home, CombatForce army, int armyPower)
    {
        RememberedUnit[] attackers = [.. context.WorldModel.EnemyUnits.Where(unit => !unit.IsPositionStale &&
            unit.Kind != ProductionProductKind.Aircraft && CombatPower.Of(unit, againstAir: false) > 0)];
        AttackCandidate? best = null;
        int bestPower = 0;
        foreach (AiStructureObservation structure in context.World.AlliedStructureObservations.OrderBy(structure =>
                     structure.Id))
        {
            Point tile = AiGeometry.GetTile(structure.Position);
            RememberedUnit[] near = [.. attackers.Where(unit =>
                Distance(AiGeometry.GetTile(unit.Position), tile) <= ThreatRadiusInTiles)];
            int power = near.Sum(unit => CombatPower.Of(unit, againstAir: false));
            if (power > bestPower)
            {
                bestPower = power;
                var attackersForce = new CombatForce();
                foreach (RememberedUnit attacker in near)
                {
                    attackersForce.Add(attacker);
                }

                int value = near.Sum(unit =>
                    ProductionDefinitionCatalog.TryGet(unit.DefinitionId, out ProductionDefinition? product)
                        ? product.Cost
                        : 1);
                int owner = near.GroupBy(unit => unit.OwnerId)
                    .OrderByDescending(group => group.Sum(unit => CombatPower.Of(unit, againstAir: false)))
                    .ThenBy(group => group.Key)
                    .First().Key;
                int defense = AttackDecision.Rate(army, armyPower, attackersForce);
                best = new AttackCandidate(tile, owner, value, defense, Distance(tile, home));
            }
        }

        return best;
    }

    /// <summary>Gets the Chebyshev distance between two tiles.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));
}
