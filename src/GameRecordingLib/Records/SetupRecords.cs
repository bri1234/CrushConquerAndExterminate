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

using GameCoreLib.Headless;
using GameCoreLib.Map.Analysis;
using Microsoft.Xna.Framework;

namespace GameRecordingLib.Records;

/// <summary>The content of <c>setup.json</c>: everything needed to repeat the recorded match.</summary>
/// <param name="FormatVersion">The version of the recording format.</param>
/// <param name="Revision">The source revision that produced the recording, when known.</param>
/// <param name="CreatedUtc">The time the recording started.</param>
/// <param name="SampleIntervalTicks">The ticks between two time-series samples.</param>
/// <param name="Match">The reproduction metadata of the match.</param>
/// <param name="StartPositions">The start tile of every player.</param>
public sealed record SetupRecord(int FormatVersion, string? Revision, DateTime CreatedUtc,
    int SampleIntervalTicks, HeadlessMatchMetadata Match, IReadOnlyList<StartPositionRecord> StartPositions);

/// <summary>The start tile of one player.</summary>
public sealed record StartPositionRecord(int PlayerId, Point Tile);

/// <summary>The content of <c>terrain.json</c>: the static map and its analysis.</summary>
/// <param name="TerrainNames">The name of every terrain code used in <paramref name="Terrain"/>.</param>
/// <param name="Terrain">The terrain code of every tile, row by row.</param>
/// <param name="RegionIds">The region of every tile, row by row; zero where no region applies.</param>
public sealed record TerrainRecord(
    int Width,
    int Height,
    IReadOnlyDictionary<int, string> TerrainNames,
    int[][] Terrain,
    int[][] RegionIds,
    IReadOnlyList<TerrainRegion> Regions,
    IReadOnlyList<ChokepointRecord> Chokepoints,
    IReadOnlyList<OilPatchRecord> OilPatches,
    IReadOnlyList<StartPositionRecord> StartPositions);

/// <summary>A narrow passage between two regions.</summary>
public sealed record ChokepointRecord(int Id, int FirstRegionId, int SecondRegionId, Point CenterTile, int Width,
    IReadOnlyList<Point> Tiles);

/// <summary>An oil source at the start of the match.</summary>
public sealed record OilPatchRecord(Guid Id, Point Tile, Rectangle Footprint, int Oil, bool Unlimited);
