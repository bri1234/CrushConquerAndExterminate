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

namespace GameAi.AiBotHelium.Knowledge;

/// <summary>Inclusive tile bounds of the base.</summary>
/// <param name="Left">The left edge column.</param>
/// <param name="Top">The top edge row.</param>
/// <param name="Right">The right edge column.</param>
/// <param name="Bottom">The bottom edge row.</param>
internal readonly record struct BaseRectangle(int Left, int Top, int Right, int Bottom)
{
    /// <summary>The margin around the headquarters and every building that extends the rectangle.</summary>
    public const int BuildingMarginInTiles = 2;

    /// <summary>The distance from an edge up to which a building extends the rectangle.</summary>
    public const int GrowthLimitInTiles = 8;

    /// <summary>The distance from the center up to which a building always extends the rectangle.</summary>
    public const int CenterReachInTiles = 16;

    /// <summary>Gets the center tile of the base.</summary>
    public Point Center => new((Left + Right) / 2, (Top + Bottom) / 2);

    /// <summary>Creates the rectangle of a new headquarters.</summary>
    /// <param name="headquarters">The tile of the headquarters.</param>
    /// <returns>The headquarters ± 2 tiles.</returns>
    public static BaseRectangle Around(Point headquarters) => new(
        headquarters.X - BuildingMarginInTiles,
        headquarters.Y - BuildingMarginInTiles,
        headquarters.X + BuildingMarginInTiles,
        headquarters.Y + BuildingMarginInTiles);

    /// <summary>Gets whether a tile lies in the rectangle widened by a margin.</summary>
    /// <param name="tile">The tile.</param>
    /// <param name="marginInTiles">The margin added on every side.</param>
    /// <returns>Whether the tile lies inside.</returns>
    public bool Contains(Point tile, int marginInTiles = 0) =>
        tile.X >= Left - marginInTiles && tile.X <= Right + marginInTiles &&
        tile.Y >= Top - marginInTiles && tile.Y <= Bottom + marginInTiles;

    /// <summary>Extends the base bounds to include a nearby building.</summary>
    /// <param name="building">The tile of the building.</param>
    /// <returns>The extended rectangle, or this one when the building is not near.</returns>
    public BaseRectangle Extend(Point building)
    {
        Point center = Center;
        bool isNear = Contains(building, GrowthLimitInTiles) ||
            Math.Abs(building.X - center.X) <= CenterReachInTiles && Math.Abs(building.Y - center.Y) <= CenterReachInTiles;
        if (!isNear)
        {
            return this;
        }

        int left = Extends(building.X - BuildingMarginInTiles, Left, -1) ? building.X - BuildingMarginInTiles : Left;
        int right = Extends(building.X + BuildingMarginInTiles, Right, 1) ? building.X + BuildingMarginInTiles : Right;
        int top = Extends(building.Y - BuildingMarginInTiles, Top, -1) ? building.Y - BuildingMarginInTiles : Top;
        int bottom = Extends(building.Y + BuildingMarginInTiles, Bottom, 1) ? building.Y + BuildingMarginInTiles : Bottom;
        return new BaseRectangle(left, top, right, bottom);
    }

    /// <summary>Gets whether a new edge lies outside the old one by less than the growth limit.</summary>
    /// <param name="edge">The new edge.</param>
    /// <param name="current">The current edge.</param>
    /// <param name="outward">−1 for the left and top edges, 1 for the right and bottom edges.</param>
    /// <returns>Whether the edge moves.</returns>
    private static bool Extends(int edge, int current, int outward)
    {
        int distance = (edge - current) * outward;
        return distance > 0 && distance < GrowthLimitInTiles + BuildingMarginInTiles;
    }
}
