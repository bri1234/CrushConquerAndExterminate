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

using ImportedTerrainAttribute = GameAssetFormatsLib.TerrainAttribute;

namespace GameCoreLib.Enums;

/// <summary>
/// Provides gameplay queries and import conversion for terrain attributes.
/// </summary>
public static class TerrainAttributeExtensions
{
    /// <summary>
    /// Determines whether the simulation sets the NoGo runtime flag for the terrain attribute.
    /// </summary>
    public static bool IsNoGo(this TerrainAttribute terrainAttribute) =>
        terrainAttribute is TerrainAttribute.NoGo
            or TerrainAttribute.Impassable
            or TerrainAttribute.CliffSouth
            or TerrainAttribute.CliffNorth
            or TerrainAttribute.CliffWest
            or TerrainAttribute.CliffEast
            or TerrainAttribute.CliffNorthWest
            or TerrainAttribute.CliffNorthEast
            or TerrainAttribute.CliffSouthWest
            or TerrainAttribute.CliffSouthEast;

    /// <summary>
    /// Determines whether the simulation sets the NoBuild runtime flag for the terrain attribute.
    /// </summary>
    public static bool IsNoBuild(this TerrainAttribute terrainAttribute) =>
        terrainAttribute is TerrainAttribute.NoBuild
            or TerrainAttribute.Trees
            or TerrainAttribute.InfantryOnly
            or TerrainAttribute.Swamp
            or TerrainAttribute.ShallowWater
            or TerrainAttribute.MediumWater
            or TerrainAttribute.DeepWater
            or TerrainAttribute.Underground;

    /// <summary>
    /// Determines whether the simulation sets the additional Impassable runtime flag for the terrain attribute.
    /// </summary>
    public static bool IsImpassable(this TerrainAttribute terrainAttribute) =>
        terrainAttribute == TerrainAttribute.Impassable;

    /// <summary>Determines whether the runtime terrain flags permit one building-footprint cell.</summary>
    /// <param name="terrainAttribute">The terrain attribute to evaluate.</param>
    /// <param name="isOccupiedCell">
    /// Whether the footprint mask assigns full building occupancy instead of generic reservation.
    /// </param>
    /// <returns>Whether construction is permitted on the terrain.</returns>
    public static bool AllowsBuilding(
        this TerrainAttribute terrainAttribute,
        bool isOccupiedCell) =>
        !terrainAttribute.IsNoBuild() &&
        (!isOccupiedCell || !terrainAttribute.IsNoGo());

    /// <summary>
    /// Converts an imported MAPD terrain attribute to its shared gameplay equivalent.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The imported value is not a defined terrain attribute.
    /// </exception>
    public static TerrainAttribute ToShared(this ImportedTerrainAttribute terrainAttribute) =>
        terrainAttribute switch
        {
            ImportedTerrainAttribute.Open => TerrainAttribute.Open,
            ImportedTerrainAttribute.NoGo => TerrainAttribute.NoGo,
            ImportedTerrainAttribute.NoBuild => TerrainAttribute.NoBuild,
            ImportedTerrainAttribute.Impassable => TerrainAttribute.Impassable,
            ImportedTerrainAttribute.Trees => TerrainAttribute.Trees,
            ImportedTerrainAttribute.InfantryOnly => TerrainAttribute.InfantryOnly,
            ImportedTerrainAttribute.Road => TerrainAttribute.Road,
            ImportedTerrainAttribute.Swamp => TerrainAttribute.Swamp,
            ImportedTerrainAttribute.ShallowWater => TerrainAttribute.ShallowWater,
            ImportedTerrainAttribute.MediumWater => TerrainAttribute.MediumWater,
            ImportedTerrainAttribute.DeepWater => TerrainAttribute.DeepWater,
            ImportedTerrainAttribute.CliffSouth => TerrainAttribute.CliffSouth,
            ImportedTerrainAttribute.CliffNorth => TerrainAttribute.CliffNorth,
            ImportedTerrainAttribute.CliffWest => TerrainAttribute.CliffWest,
            ImportedTerrainAttribute.CliffEast => TerrainAttribute.CliffEast,
            ImportedTerrainAttribute.CliffNorthWest => TerrainAttribute.CliffNorthWest,
            ImportedTerrainAttribute.CliffNorthEast => TerrainAttribute.CliffNorthEast,
            ImportedTerrainAttribute.CliffSouthWest => TerrainAttribute.CliffSouthWest,
            ImportedTerrainAttribute.CliffSouthEast => TerrainAttribute.CliffSouthEast,
            ImportedTerrainAttribute.DownhillSouth => TerrainAttribute.DownhillSouth,
            ImportedTerrainAttribute.DownhillNorth => TerrainAttribute.DownhillNorth,
            ImportedTerrainAttribute.DownhillWest => TerrainAttribute.DownhillWest,
            ImportedTerrainAttribute.DownhillEast => TerrainAttribute.DownhillEast,
            ImportedTerrainAttribute.DownhillNorthWest => TerrainAttribute.DownhillNorthWest,
            ImportedTerrainAttribute.DownhillNorthEast => TerrainAttribute.DownhillNorthEast,
            ImportedTerrainAttribute.DownhillSouthWest => TerrainAttribute.DownhillSouthWest,
            ImportedTerrainAttribute.DownhillSouthEast => TerrainAttribute.DownhillSouthEast,
            ImportedTerrainAttribute.DownhillRoadSouth => TerrainAttribute.DownhillRoadSouth,
            ImportedTerrainAttribute.DownhillRoadNorth => TerrainAttribute.DownhillRoadNorth,
            ImportedTerrainAttribute.DownhillRoadWest => TerrainAttribute.DownhillRoadWest,
            ImportedTerrainAttribute.DownhillRoadEast => TerrainAttribute.DownhillRoadEast,
            ImportedTerrainAttribute.DownhillRoadNorthWest => TerrainAttribute.DownhillRoadNorthWest,
            ImportedTerrainAttribute.DownhillRoadNorthEast => TerrainAttribute.DownhillRoadNorthEast,
            ImportedTerrainAttribute.DownhillRoadSouthWest => TerrainAttribute.DownhillRoadSouthWest,
            ImportedTerrainAttribute.DownhillRoadSouthEast => TerrainAttribute.DownhillRoadSouthEast,
            ImportedTerrainAttribute.Underground => TerrainAttribute.Underground,
            _ => throw new ArgumentOutOfRangeException(
                nameof(terrainAttribute),
                terrainAttribute,
                "Unknown imported terrain attribute."),
        };
}
