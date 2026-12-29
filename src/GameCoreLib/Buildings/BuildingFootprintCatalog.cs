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

namespace GameCoreLib.Buildings;

/// <summary>Provides the building tile rectangles compiled with the core library.</summary>
internal static class BuildingFootprintCatalog
{
    private static readonly IReadOnlyDictionary<int, BuildingFootprint> Footprints =
        BuildingFootprintData.Create();

    /// <summary>
    /// Gets the footprint belonging to one regular building definition.
    /// </summary>
    /// <param name="definitionId">The regular building-definition identifier.</param>
    /// <returns>The matching footprint.</returns>
    internal static BuildingFootprint Get(int definitionId) => Footprints[definitionId];
}
