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

using GameCoreLib.Entity;
using GameCoreLib.Navigation;

namespace GameCoreLib.Ai.Support;

/// <summary>
/// The tile-grid distance helpers computer players use to pick the closest of something.
/// </summary>
/// <remarks>
/// Distances are measured in whole map tiles rather than pixels. That is precise enough for every
/// decision a computer player makes, and it keeps the arithmetic in integers.
/// </remarks>
public static class AiGeometry
{
    /// <summary>
    /// Gets the map cell a world position belongs to.
    /// </summary>
    /// <param name="position">The world position in pixels.</param>
    /// <returns>The containing map cell.</returns>
    public static Point GetCell(FixedVector2 position) => UnitNavigationGrid.GetCell(position);

    /// <summary>
    /// Gets the map tile a world position lies inside.
    /// </summary>
    /// <remarks>
    /// This is not <see cref="GetCell"/>. A navigation cell is the <em>nearest</em> one, because a
    /// unit standing between two cells belongs to the closer of them; a tile is the one a position
    /// is <em>inside</em>, which is how building placement and terrain rules resolve a position.
    /// A computer player stamping footprints onto a grid of its own needs the second rule, and
    /// getting the two confused shifts a footprint by one tile.
    /// <para>
    /// An infantry unit in the upper or left quadrant of row or column zero stands a quarter tile
    /// beyond the map edge (see <see cref="UnitSubCell"/>), so a negative coordinate counts as
    /// tile zero rather than failing.
    /// </para>
    /// </remarks>
    /// <param name="position">The world position in pixels.</param>
    /// <returns>The containing tile, which may lie outside the map for a far position.</returns>
    public static Point GetTile(FixedVector2 position) =>
        UnitNavigationGrid.GetContainingCell(new FixedVector2(
            position.X.RawValue < 0 ? Fixed64.Zero : position.X,
            position.Y.RawValue < 0 ? Fixed64.Zero : position.Y));

    /// <summary>
    /// Gets the exact world position one map cell anchors at.
    /// </summary>
    /// <remarks>
    /// This is the step every tile-based analysis needs before it can act: a computer player
    /// scores candidates on a grid of its own but moves, builds, and attacks in world pixels.
    /// Because <see cref="GetCell"/> resolves to the <em>nearest</em> cell, a position sent
    /// through both snaps to its cell anchor rather than surviving unchanged.
    /// </remarks>
    /// <param name="cell">The map cell to convert.</param>
    /// <returns>The cell's world anchor in pixels.</returns>
    public static FixedVector2 GetPosition(Point cell) =>
        UnitNavigationGrid.GetWorldPosition(cell);

    /// <summary>
    /// Gets the square tile footprint a mobile unit occupies at one anchor cell.
    /// </summary>
    /// <remarks>
    /// A building footprint is answered by <see cref="Buildings.BuildingFootprint.GetTileBounds"/>,
    /// which is public; the unit rule was not, so a computer player stamping both onto a grid of
    /// its own had to guess where a unit anchor sits inside its own footprint. It sits in the
    /// middle, which is why an odd size extends further right and down than left and up.
    /// </remarks>
    /// <param name="anchor">The unit's anchor cell.</param>
    /// <param name="sizeInTiles">The positive footprint width and height in tiles.</param>
    /// <returns>The occupied tile bounds.</returns>
    public static Rectangle GetFootprintBounds(Point anchor, int sizeInTiles) =>
        UnitNavigationGrid.GetFootprintBounds(anchor, sizeInTiles);

    /// <summary>
    /// Gets the squared distance between two world positions in map tiles.
    /// </summary>
    /// <param name="first">The first world position.</param>
    /// <param name="second">The second world position.</param>
    /// <returns>The squared tile distance, suitable for comparisons.</returns>
    public static int GetSquaredTileDistance(FixedVector2 first, FixedVector2 second)
    {
        Point firstCell = GetCell(first);
        Point secondCell = GetCell(second);
        int deltaX = firstCell.X - secondCell.X;
        int deltaY = firstCell.Y - secondCell.Y;
        return deltaX * deltaX + deltaY * deltaY;
    }

    /// <summary>
    /// Finds the observed object closest to a world position.
    /// </summary>
    /// <typeparam name="TObservation">The searched observation type.</typeparam>
    /// <param name="observations">The candidates to search.</param>
    /// <param name="origin">The world position to measure from.</param>
    /// <returns>The closest candidate, or <see langword="null"/> when there is none.</returns>
    /// <remarks>
    /// Equally distant candidates are decided by identifier, so that repeated searches in an
    /// unchanged situation keep returning the same object instead of oscillating.
    /// </remarks>
    public static TObservation? FindNearest<TObservation>(
        IEnumerable<TObservation> observations,
        FixedVector2 origin)
        where TObservation : class, IAiObservation
    {
        ArgumentNullException.ThrowIfNull(observations);
        return observations
            .OrderBy(observation => GetSquaredTileDistance(observation.Position, origin))
            .ThenBy(observation => observation.Id)
            .FirstOrDefault();
    }
}
