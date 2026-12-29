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


using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Scout;

/// <summary>Why the scout drives to a target.</summary>
internal enum ScoutTargetKind
{
    /// <summary>An enemy start position nobody has seen yet.</summary>
    EnemyStart,

    /// <summary>A point at the edge of an occupied enemy start, from which the camp is looked at again.</summary>
    EnemyCamp,

    /// <summary>A free oil source the enemy will probably take next.</summary>
    Expansion,

    /// <summary>The least recently seen sample tile of a terrain region.</summary>
    Region,
}

/// <summary>One destination of the scout.</summary>
/// <param name="Kind">Why the scout drives there.</param>
/// <param name="Tile">The reachable tile the scout drives to.</param>
/// <param name="LookTile">The tile the scout has to see; the target is reached once it is visible.</param>
/// <param name="PlayerId">The enemy whose start or camp the target belongs to, if any.</param>
internal sealed record ScoutTarget(ScoutTargetKind Kind, Point Tile, Point LookTile, int? PlayerId = null);
