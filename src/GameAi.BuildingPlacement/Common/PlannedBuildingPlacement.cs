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

/// <summary>Describes one building position committed to a retained plan.</summary>
public readonly record struct PlannedBuildingPlacement
{
    /// <summary>Gets the stable building-definition identifier.</summary>
    public int BuildingDefinitionId
    {
        get;
    }

    /// <summary>Gets the building anchor in tile coordinates.</summary>
    public Point Position
    {
        get;
    }

    /// <summary>Gets the rating that caused this position to be selected.</summary>
    public double Rating
    {
        get;
    }

    /// <summary>Creates one validated planned building placement.</summary>
    /// <param name="buildingDefinitionId">The stable building-definition identifier.</param>
    /// <param name="position">The building anchor in tile coordinates.</param>
    /// <param name="rating">The selected candidate's rating from zero through one.</param>
    public PlannedBuildingPlacement(
        int buildingDefinitionId,
        Point position,
        double rating)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(buildingDefinitionId);
        if (!double.IsFinite(rating) || rating is < 0.0 or > 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(rating));
        }

        BuildingDefinitionId = buildingDefinitionId;
        Position = position;
        Rating = rating;
    }
}
