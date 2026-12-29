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

namespace GameCoreLib.Ai;

/// <summary>
/// Contains detached map and entity observations collected during one AI decision.
/// </summary>
public sealed class AiMapSnapshot
{
    /// <summary>Gets the copied terrain and effective tile visibility.</summary>
    public AiMapView MapView
    {
        get;
    }

    /// <summary>Gets the living on-map mobile units included in this snapshot.</summary>
    public IReadOnlyList<AiMobileObservation> MobileUnits
    {
        get;
    }

    /// <summary>Gets the living structures included in this snapshot.</summary>
    public IReadOnlyList<AiStructureObservation> Structures
    {
        get;
    }

    /// <summary>Gets the oil sources included in this snapshot.</summary>
    public IReadOnlyList<AiOilPatchObservation> OilPatches
    {
        get;
    }

    /// <summary>Gets the technology bunkers included in this snapshot.</summary>
    public IReadOnlyList<AiTechBunkerObservation> TechBunkers
    {
        get;
    }

    /// <summary>Gets whether fog of war was ignored while collecting this snapshot.</summary>
    public bool IgnoresFogOfWar
    {
        get;
    }

    /// <summary>Creates an immutable map snapshot from materialized observations.</summary>
    /// <param name="mapView">The detached terrain and visibility view.</param>
    /// <param name="mobileUnits">The mobile units to retain.</param>
    /// <param name="structures">The structures to retain.</param>
    /// <param name="oilPatches">The oil sources to retain.</param>
    /// <param name="techBunkers">The technology bunkers to retain.</param>
    /// <param name="ignoresFogOfWar">Whether collection ignored fog of war.</param>
    internal AiMapSnapshot(
        AiMapView mapView,
        IEnumerable<AiMobileObservation> mobileUnits,
        IEnumerable<AiStructureObservation> structures,
        IEnumerable<AiOilPatchObservation> oilPatches,
        IEnumerable<AiTechBunkerObservation> techBunkers,
        bool ignoresFogOfWar)
    {
        ArgumentNullException.ThrowIfNull(mapView);
        ArgumentNullException.ThrowIfNull(mobileUnits);
        ArgumentNullException.ThrowIfNull(structures);
        ArgumentNullException.ThrowIfNull(oilPatches);
        ArgumentNullException.ThrowIfNull(techBunkers);
        MapView = mapView;
        MobileUnits = Array.AsReadOnly(mobileUnits.ToArray());
        Structures = Array.AsReadOnly(structures.ToArray());
        OilPatches = Array.AsReadOnly(oilPatches.ToArray());
        TechBunkers = Array.AsReadOnly(techBunkers.ToArray());
        IgnoresFogOfWar = ignoresFogOfWar;
    }
}
