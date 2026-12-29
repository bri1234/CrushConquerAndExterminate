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

using GameCoreLib.Ai.Support;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Numerics;
using GameRecordingLib.Records;

namespace GameRecordingLib;

/// <summary>Builds the content of <c>terrain.json</c> and the start positions of <c>setup.json</c>.</summary>
internal static class TerrainExporter
{
    /// <summary>Describes the terrain, its regions and chokepoints, the oil sources, and the starts.</summary>
    /// <param name="match">The prepared match.</param>
    /// <returns>The terrain record.</returns>
    internal static TerrainRecord Create(HeadlessMatch match)
    {
        GameMap map = match.State.Map;
        RegionMap regions = RegionMap.Create(map);
        var terrain = new int[map.HeightInTiles][];
        var regionIds = new int[map.HeightInTiles][];
        for (int y = 0; y < map.HeightInTiles; y++)
        {
            terrain[y] = new int[map.WidthInTiles];
            regionIds[y] = new int[map.WidthInTiles];
            for (int x = 0; x < map.WidthInTiles; x++)
            {
                terrain[y][x] = (int)map.Tiles[x, y].Terrain;
                regionIds[y][x] = regions.GetRegionId(x, y);
            }
        }

        return new TerrainRecord(
            map.WidthInTiles,
            map.HeightInTiles,
            Enum.GetValues<TerrainAttribute>().Distinct().ToDictionary(value => (int)value, value => RecordingJson.EnumName(value)),
            terrain,
            regionIds,
            regions.Regions,
            regions.Chokepoints
                .Select(chokepoint => new ChokepointRecord(chokepoint.Id, chokepoint.FirstRegionId,
                    chokepoint.SecondRegionId, chokepoint.CenterTile, chokepoint.Width, chokepoint.Tiles))
                .ToArray(),
            map.Entities
                .OfType<OilPatch>()
                .OrderBy(oilPatch => oilPatch.Id)
                .Select(oilPatch => new OilPatchRecord(oilPatch.Id, EntityFacts.Tile(oilPatch),
                    oilPatch.GetFootprintBounds(), oilPatch.OilContent, oilPatch.IsOilUnlimited))
                .ToArray(),
            StartPositions(match));
    }

    /// <summary>Gets the start tile of every player.</summary>
    /// <param name="match">The prepared match.</param>
    /// <returns>The start positions ordered by player slot.</returns>
    internal static IReadOnlyList<StartPositionRecord> StartPositions(HeadlessMatch match) =>
        match.StartPositions
            .OrderBy(entry => entry.Key)
            .Select(entry => new StartPositionRecord(entry.Key,
                AiGeometry.GetTile(FixedVector2.FromPixels(entry.Value.PosX, entry.Value.PosY))))
            .ToArray();
}
