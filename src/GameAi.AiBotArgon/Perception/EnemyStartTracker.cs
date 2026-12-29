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
using GameCoreLib.Ai.Support;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Perception;

/// <summary>Keeps the status of every enemy start position from what was seen near it.</summary>
/// <remarks>
/// The start positions come from the lobby, where a human reads them off the map preview; which of them
/// belongs to an enemy is asked in every update, because a death match can dissolve alliances.
/// <para>
/// Only the start tile itself decides whether a start counts as empty. A camp built farther from it than
/// the sight of the observer can therefore turn an empty start back into an occupied one later.
/// </para>
/// </remarks>
/// <param name="startPositions">The start position of every participant by player identifier.</param>
internal sealed class EnemyStartTracker(IReadOnlyDictionary<int, StartPosition> startPositions)
{
    /// <summary>The distance within which a structure or unit of the enemy marks its start as occupied.</summary>
    internal const int OccupiedRadiusInTiles = 15;

    private readonly Dictionary<int, EnemyStartPosition> _starts = [];

    /// <summary>Gets the start position of every current enemy, ordered by player identifier.</summary>
    internal IReadOnlyList<EnemyStartPosition> Starts { get; private set; } = [];

    /// <summary>Updates the status of every enemy start from the visible tiles and the remembered enemies.</summary>
    /// <param name="world">The world view of the current decision, which is not retained.</param>
    /// <param name="structures">The remembered enemy structures.</param>
    /// <param name="units">The remembered enemy units.</param>
    internal void Update(AiWorldView world, AiMapView map, IReadOnlyCollection<RememberedStructure> structures,
        IReadOnlyCollection<RememberedUnit> units)
    {
        foreach ((int playerId, StartPosition position) in startPositions.OrderBy(entry => entry.Key))
        {
            if (!world.IsEnemy(playerId))
            {
                _starts.Remove(playerId);
                continue;
            }

            FixedVector2 center = FixedVector2.FromPixels(position.PosX, position.PosY);
            _starts.TryGetValue(playerId, out EnemyStartPosition? previous);
            bool isVisible = WorldModel.IsTileVisible(map, center);
            StartPositionStatus status = IsOccupied(playerId, center, structures, units)
                ? StartPositionStatus.Occupied
                : isVisible ? StartPositionStatus.Empty : previous?.Status ?? StartPositionStatus.Unknown;
            _starts[playerId] = new EnemyStartPosition(playerId, AiGeometry.GetTile(center), status,
                isVisible ? world.CurrentTick : previous?.LastSeenTick);
        }

        Starts = [.. _starts.Values.OrderBy(start => start.PlayerId)];
    }

    /// <summary>Checks whether a structure of the player, or a unit of it at a current position, is near its start.</summary>
    /// <param name="playerId">The enemy player.</param>
    /// <param name="center">The start position.</param>
    /// <param name="structures">The remembered enemy structures.</param>
    /// <param name="units">The remembered enemy units.</param>
    /// <returns>True when the start shows evidence of the player.</returns>
    private static bool IsOccupied(int playerId, FixedVector2 center,
        IReadOnlyCollection<RememberedStructure> structures, IReadOnlyCollection<RememberedUnit> units)
    {
        const int radiusSquared = OccupiedRadiusInTiles * OccupiedRadiusInTiles;
        return structures.Any(structure => structure.OwnerId == playerId &&
                AiGeometry.GetSquaredTileDistance(structure.Position, center) <= radiusSquared) ||
            units.Any(unit => unit.OwnerId == playerId && !unit.IsPositionStale &&
                AiGeometry.GetSquaredTileDistance(unit.Position, center) <= radiusSquared);
    }
}
