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

using GameCoreLib.Docking;

namespace GameCoreLib.Ai.Support;

/// <summary>
/// Tells a computer player where units drive into structures such as power stations.
/// </summary>
/// <remarks>
/// A tanker shuttles between the approach tiles of an oil extractor and a power station, so a
/// planner that wants short tanker routes measures the route between exactly these tiles.
/// </remarks>
public static class AiDocking
{
    /// <summary>Gets the tile a unit has to reach before it drives into a structure.</summary>
    /// <param name="buildingDefinitionId">The docking structure's building-definition identifier.</param>
    /// <param name="anchorTile">The structure's anchor tile.</param>
    /// <param name="approachTile">Receives the approach anchor tile.</param>
    /// <returns>Whether the definition has a docking entrance.</returns>
    public static bool TryGetApproachTile(
        int buildingDefinitionId,
        Point anchorTile,
        out Point approachTile)
    {
        if (!DockingProfileCatalog.TryGet(buildingDefinitionId, out DockingProfile profile))
        {
            approachTile = default;
            return false;
        }

        approachTile = new Point(
            checked(anchorTile.X + profile.ApproachTileOffset.X),
            checked(anchorTile.Y + profile.ApproachTileOffset.Y));
        return true;
    }
}
