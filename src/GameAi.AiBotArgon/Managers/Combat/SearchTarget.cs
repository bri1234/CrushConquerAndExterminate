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

namespace GameAi.AiBotArgon.Managers.Combat;

/// <summary>What a search squad looks for.</summary>
internal enum SearchTargetKind
{
    /// <summary>An enemy unit remembered at a current position.</summary>
    Hunt,

    /// <summary>The least recently seen sample of a terrain region.</summary>
    Region,
}

/// <summary>Where a search squad drives and what it wants to see there.</summary>
/// <param name="Kind">Whether the squad hunts a known enemy or searches a region.</param>
/// <param name="Tile">The reachable tile the squad drives to.</param>
/// <param name="LookTile">The tile the squad wants to see: the hunted enemy's tile or the region's sample.</param>
/// <param name="RegionId">The region of the look tile, or zero outside every region.</param>
/// <param name="UnitId">The hunted enemy unit, or null for a region.</param>
internal sealed record SearchTarget(SearchTargetKind Kind, Point Tile, Point LookTile, int RegionId, Guid? UnitId);
