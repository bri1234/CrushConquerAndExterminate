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
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameRecordingLib.Records;
using Microsoft.Xna.Framework;

namespace GameReviewLib.Triggers;

/// <summary>The damage a player dealt and took, and how much of it the other side could not answer.</summary>
/// <param name="Dealt">The damage the player dealt to enemies whose tiles were recorded.</param>
/// <param name="DealtUnanswerable">The part of it dealt from a tile the target could not shoot back to.</param>
/// <param name="Taken">The damage enemies dealt to the player whose tiles were recorded.</param>
/// <param name="TakenUnanswerable">The part of it taken from a tile the player's unit could not shoot back to.</param>
internal sealed record UnanswerableDamageTotals(long Dealt, long DealtUnanswerable, long Taken, long TakenUnanswerable);

/// <summary>Measures the damage dealt from positions the target could not answer because of the terrain.</summary>
/// <remarks>
/// A cliff tile lets shots pass in some directions only (<see cref="LineOfSight"/>), so a unit above an edge hits
/// targets below it that cannot hit back. A hit counts as unanswerable when the terrain lets the shot pass from the
/// attacker's tile to the target's tile but not back. Structures and walls are left out: they change during the match,
/// and the terrain is what a unit can choose its position by. A hit whose shot the terrain does not let pass either way,
/// such as indirect fire, counts as neither. Recordings without the tiles of the damage measure nothing.
/// </remarks>
internal static class UnanswerableDamage
{
    /// <summary>Measures one player's damage.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The totals, or <see langword="null"/> when the recording has no damage tiles.</returns>
    internal static UnanswerableDamageTotals? Measure(ReviewContext context)
    {
        DamageEvent[] damage = [.. context.Events<DamageEvent>()
            .Where(hit => hit.AttackerTile is not null && hit.TargetTile is not null && hit.AttackerOwner is not null)];
        if (damage.Length == 0)
        {
            return null;
        }

        var sight = new LineOfSight(CreateTerrainMap(context.Recording.Terrain));
        long dealt = 0;
        long dealtUnanswerable = 0;
        long taken = 0;
        long takenUnanswerable = 0;
        foreach (DamageEvent hit in damage)
        {
            bool isDealt = hit.AttackerOwner == context.PlayerId && context.EnemyPlayerIds.Contains(hit.TargetOwner);
            bool isTaken = hit.TargetOwner == context.PlayerId && context.EnemyPlayerIds.Contains(hit.AttackerOwner!.Value);
            if (!isDealt && !isTaken)
            {
                continue;
            }

            bool isUnanswerable = IsUnanswerable(sight, hit.AttackerTile!.Value, hit.TargetTile!.Value);
            if (isDealt)
            {
                dealt += hit.Amount;
                dealtUnanswerable += isUnanswerable ? hit.Amount : 0;
            }
            else
            {
                taken += hit.Amount;
                takenUnanswerable += isUnanswerable ? hit.Amount : 0;
            }
        }

        return new UnanswerableDamageTotals(dealt, dealtUnanswerable, taken, takenUnanswerable);
    }

    /// <summary>Checks whether the terrain lets a shot pass from the attacker to the target but not back.</summary>
    /// <param name="sight">The line of sight over the terrain alone.</param>
    /// <param name="attacker">The attacker's tile.</param>
    /// <param name="target">The target's tile.</param>
    /// <returns>Whether the target could not answer from its tile.</returns>
    internal static bool IsUnanswerable(LineOfSight sight, Point attacker, Point target)
    {
        FixedVector2 from = TileCenter(attacker);
        FixedVector2 to = TileCenter(target);
        return sight.IsClear(from, to, WeaponFlags.None) && !sight.IsClear(to, from, WeaponFlags.None);
    }

    /// <summary>Creates a map with the recorded terrain and nothing on it.</summary>
    /// <param name="terrain">The recorded terrain.</param>
    /// <returns>The map.</returns>
    private static GameMap CreateTerrainMap(TerrainRecord terrain)
    {
        var map = new GameMap(terrain.Width, terrain.Height);
        for (int row = 0; row < terrain.Height; row++)
        {
            for (int column = 0; column < terrain.Width; column++)
            {
                map.Tiles[column, row].Terrain = (TerrainAttribute)terrain.Terrain[row][column];
            }
        }

        return map;
    }

    /// <summary>Gets the world position at the center of a tile.</summary>
    /// <param name="tile">The tile.</param>
    /// <returns>The position.</returns>
    private static FixedVector2 TileCenter(Point tile) =>
        FixedVector2.FromPixels(tile.X * MapTile.WidthInPixels + MapTile.WidthInPixels / 2,
            tile.Y * MapTile.HeightInPixels + MapTile.HeightInPixels / 2);
}
