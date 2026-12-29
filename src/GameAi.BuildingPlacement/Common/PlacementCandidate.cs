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

namespace GameAi.BuildingPlacement.Common;

/// <summary>Describes one tile position considered by the placement planner.</summary>
public readonly record struct PlacementCandidate
{
    /// <summary>Gets the candidate's tile position.</summary>
    public Point Position
    {
        get;
    }

    /// <summary>Gets the candidate's rating in the inclusive unit interval.</summary>
    public double Rating
    {
        get;
    }

    /// <summary>Creates one validated placement candidate.</summary>
    /// <param name="position">The candidate's tile position.</param>
    /// <param name="rating">The rating from zero through one.</param>
    public PlacementCandidate(Point position, double rating)
    {
        if (!double.IsFinite(rating) || rating is < 0.0 or > 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(rating));
        }

        Position = position;
        Rating = rating;
    }
}
