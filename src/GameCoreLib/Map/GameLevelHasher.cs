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

using GameCoreLib.Multiplayer;

namespace GameCoreLib.Map;

/// <summary>
/// Calculates a stable hash over the playable content of one level.
/// </summary>
/// <remarks>
/// A level name identifies a map for a person; this hash identifies it for a rerun. It covers
/// exactly what a match is played on - size, terrain, and start positions - so that two runs
/// carrying the same value were played on the same ground, whatever the file was called.
/// </remarks>
public static class GameLevelHasher
{
    /// <summary>
    /// Calculates the hash of one level.
    /// </summary>
    /// <param name="level">The level to hash.</param>
    /// <returns>The first 64 bits of the SHA-256 digest over its canonical form.</returns>
    public static ulong Compute(GameLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        using var buffer = new MemoryStream();
        using (var writer = new BinaryWriter(buffer, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            GameMap map = level.Map;
            writer.Write(map.WidthInTiles);
            writer.Write(map.HeightInTiles);
            for (int row = 0; row < map.HeightInTiles; row++)
            {
                for (int column = 0; column < map.WidthInTiles; column++)
                {
                    MapTile tile = map.Tiles[column, row];
                    writer.Write((int)tile.Terrain);
                    writer.Write(tile.TerrainTileId);
                    writer.Write(tile.OverlayTileId ?? -1);
                }
            }

            writer.Write(level.StartPositions.Count);
            foreach (StartPosition startPosition in level.StartPositions)
            {
                writer.Write(startPosition.PosX);
                writer.Write(startPosition.PosY);
            }
        }

        return GameStateHasher.ComputeFromSnapshot(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
    }
}
