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

namespace GameCoreLib.Map.Analysis;

/// <summary>Controls when two meeting watershed basins are merged into one region.</summary>
/// <param name="MinimumRegionTileCount">
/// Basins with fewer tiles are merged into the basin they meet; enclosed pockets with fewer tiles
/// do not form a region.
/// </param>
/// <param name="MinimumRegionAltitude">
/// Basins whose highest altitude is lower are merged into the basin they meet.
/// </param>
/// <param name="MergeAltitudeRatio">
/// Basins are merged when their meeting altitude reaches this share of the lower basin peak,
/// because the passage is then barely narrower than the basins themselves.
/// </param>
/// <param name="ChokepointMergeDistance">
/// Meeting tiles of the same two regions that lie at most this many tiles apart form one
/// chokepoint, so the gaps between small obstacles count as one passage.
/// </param>
public sealed record RegionMapOptions(
    int MinimumRegionTileCount = 40,
    int MinimumRegionAltitude = 30,
    double MergeAltitudeRatio = 0.8,
    int ChokepointMergeDistance = 4)
{
    /// <summary>Gets the options used when no explicit options are supplied.</summary>
    public static RegionMapOptions Default { get; } = new();
}
