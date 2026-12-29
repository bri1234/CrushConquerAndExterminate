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

/// <summary>
/// Describes the terrain, occupancy, and oil-distance result for one tile of a prospective building footprint.
/// </summary>
/// <param name="Column">The zero-based map column.</param>
/// <param name="Row">The zero-based map row.</param>
/// <param name="IsTerrainBuildable">Whether the terrain flags permit this footprint cell.</param>
/// <param name="IsUnoccupied">Whether no building or grounded mobile entity occupies this footprint cell.</param>
/// <param name="IsOutsideOilExclusion">Whether no applicable oil reservation blocks this footprint cell.</param>
public readonly record struct BuildingPlacementTile(
    int Column,
    int Row,
    bool IsTerrainBuildable,
    bool IsUnoccupied,
    bool IsOutsideOilExclusion)
{
    /// <summary>Gets whether terrain, entity occupancy, and oil-patch distance permit placement on this tile.</summary>
    public bool CanPlace => IsTerrainBuildable && IsUnoccupied && IsOutsideOilExclusion;
}

/// <summary>
/// Contains the complete result of evaluating one prospective building placement.
/// </summary>
public sealed class BuildingPlacementEvaluation
{
    /// <summary>Gets whether map-wide placement rules not attributable to individual tiles are satisfied.</summary>
    public bool MeetsPlacementWideRules
    {
        get;
    }

    /// <summary>Gets whether map bounds, occupancy, oil, and optional range rules are satisfied.</summary>
    public bool MeetsNonTerrainRules =>
        MeetsPlacementWideRules &&
        Tiles.All(tile => tile.IsUnoccupied && tile.IsOutsideOilExclusion);

    /// <summary>Gets the row-major tile results for the complete building footprint.</summary>
    public IReadOnlyList<BuildingPlacementTile> Tiles
    {
        get;
    }

    /// <summary>Gets whether every terrain and non-terrain placement rule is satisfied.</summary>
    public bool CanPlace => MeetsPlacementWideRules && Tiles.All(tile => tile.CanPlace);

    /// <summary>
    /// Creates an immutable placement evaluation.
    /// </summary>
    /// <param name="meetsPlacementWideRules">Whether every non-tile-specific placement rule is satisfied.</param>
    /// <param name="tiles">The row-major terrain and occupancy results for the footprint.</param>
    internal BuildingPlacementEvaluation(
        bool meetsPlacementWideRules,
        IEnumerable<BuildingPlacementTile> tiles)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        MeetsPlacementWideRules = meetsPlacementWideRules;
        Tiles = Array.AsReadOnly(tiles.ToArray());
    }
}
