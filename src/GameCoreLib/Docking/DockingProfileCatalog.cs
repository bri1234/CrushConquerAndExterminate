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

namespace GameCoreLib.Docking;

/// <summary>Provides the entrances of the nine structures a unit can drive into.</summary>
internal static class DockingProfileCatalog
{
    private static readonly IReadOnlyDictionary<int, DockingProfile> Profiles =
        new Dictionary<int, DockingProfile>
        {
            // Remnants Power Station
            [84] = new(ApproachTileOffset: new Point(-2, 2), DockPixelOffset: new Point(-28, 35)),

            // Ashborn Power Plant
            [85] = new(ApproachTileOffset: new Point(-1, 2), DockPixelOffset: new Point(-20, 59)),

            // Mechanoids Power Unit
            [86] = new(ApproachTileOffset: new Point(-2, 1), DockPixelOffset: new Point(-26, 6)),

            // Remnants Drill Rig
            [87] = new(ApproachTileOffset: new Point(-2, 1), DockPixelOffset: new Point(-30, 27)),

            // Ashborn Derrick
            [88] = new(ApproachTileOffset: new Point(-1, 1), DockPixelOffset: new Point(-32, 40)),

            // Mechanoids Oilbot
            [89] = new(ApproachTileOffset: new Point(-1, 1), DockPixelOffset: new Point(-12, 25)),

            // Remnants Repair Bay
            [96] = new(ApproachTileOffset: new Point(-2, 2), DockPixelOffset: new Point(20, 14)),

            // Ashborn Healing Tent
            [97] = new(ApproachTileOffset: new Point(-3, 2), DockPixelOffset: new Point(-8, 1)),

            // Mechanoids Maintenance Depot
            [98] = new(ApproachTileOffset: new Point(-2, 2), DockPixelOffset: new Point(-8, 20)),
        };

    /// <summary>
    /// Gets the entrance profile for one structure that units drive into.
    /// </summary>
    /// <param name="structureDefinitionId">The building definition identifier.</param>
    /// <returns>The matching docking profile.</returns>
    internal static DockingProfile Get(int structureDefinitionId) =>
        Profiles[structureDefinitionId];

    /// <summary>
    /// Tries to get the entrance profile for one building definition.
    /// </summary>
    /// <param name="structureDefinitionId">The building definition identifier.</param>
    /// <param name="profile">Receives the matching docking profile.</param>
    /// <returns>Whether units can drive into the building.</returns>
    internal static bool TryGet(int structureDefinitionId, out DockingProfile profile) =>
        Profiles.TryGetValue(structureDefinitionId, out profile);
}
