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

namespace GameCoreLib.Map.Analysis;

/// <summary>Describes one narrow passage connecting two regions.</summary>
public sealed class Chokepoint
{
    /// <summary>Gets the positive chokepoint identifier.</summary>
    public int Id
    {
        get;
    }

    /// <summary>Gets the lower identifier of the two connected regions.</summary>
    public int FirstRegionId
    {
        get;
    }

    /// <summary>Gets the higher identifier of the two connected regions.</summary>
    public int SecondRegionId
    {
        get;
    }

    /// <summary>Gets the passage tile farthest from any obstacle.</summary>
    public Point CenterTile
    {
        get;
    }

    /// <summary>Gets the tiles where both regions meet, in row-major order.</summary>
    public IReadOnlyList<Point> Tiles
    {
        get;
    }

    /// <summary>Gets the number of passage tiles, which approximates the passable width in tiles.</summary>
    public int Width => Tiles.Count;

    /// <summary>Creates one chokepoint by copying its passage tiles.</summary>
    /// <param name="id">The positive chokepoint identifier.</param>
    /// <param name="firstRegionId">The lower connected region identifier.</param>
    /// <param name="secondRegionId">The higher connected region identifier.</param>
    /// <param name="centerTile">The passage tile farthest from any obstacle.</param>
    /// <param name="tiles">The passage tiles in row-major order.</param>
    internal Chokepoint(
        int id,
        int firstRegionId,
        int secondRegionId,
        Point centerTile,
        IEnumerable<Point> tiles)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        Id = id;
        FirstRegionId = firstRegionId;
        SecondRegionId = secondRegionId;
        CenterTile = centerTile;
        Tiles = Array.AsReadOnly(tiles.ToArray());
    }

    /// <summary>Gets the region on the opposite side of the passage.</summary>
    /// <param name="regionId">One of the two connected region identifiers.</param>
    /// <returns>The other connected region identifier.</returns>
    public int GetOtherRegionId(int regionId)
    {
        if (regionId == FirstRegionId)
        {
            return SecondRegionId;
        }

        if (regionId == SecondRegionId)
        {
            return FirstRegionId;
        }

        throw new ArgumentOutOfRangeException(
            nameof(regionId),
            $"Region {regionId} is not connected by chokepoint {Id}.");
    }
}
