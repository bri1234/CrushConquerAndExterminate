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

using GameCoreLib.Ai;
using GameCoreLib.Enums;
using GameCoreLib.Multiplayer;

namespace GameAi.BuildingPlacement.Common;

/// <summary>Owns the detached map information copied during one AI decision.</summary>
public sealed class PlacementMapSnapshot
{
    private readonly AiMapSnapshot _snapshot;

    /// <summary>Gets the map width in tiles.</summary>
    public int WidthInTiles
    {
        get;
    }

    /// <summary>Gets the map height in tiles.</summary>
    public int HeightInTiles
    {
        get;
    }

    /// <summary>Gets the mobile units currently present on the map.</summary>
    public IReadOnlyList<AiMobileObservation> MobileUnits => _snapshot.MobileUnits;

    /// <summary>Gets the structures included in the snapshot.</summary>
    public IReadOnlyList<AiStructureObservation> Structures => _snapshot.Structures;

    /// <summary>Gets the oil sources included in the snapshot.</summary>
    public IReadOnlyList<AiOilPatchObservation> OilPatches => _snapshot.OilPatches;

    /// <summary>Gets the technology bunkers present on the map.</summary>
    public IReadOnlyList<AiTechBunkerObservation> TechBunkers => _snapshot.TechBunkers;

    /// <summary>Copies all placement-relevant state from one active world view.</summary>
    /// <param name="snapshot">The immutable AI map snapshot to retain.</param>
    private PlacementMapSnapshot(AiMapSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _snapshot = snapshot;
        WidthInTiles = snapshot.MapView.WidthInTiles;
        HeightInTiles = snapshot.MapView.HeightInTiles;
    }

    /// <summary>Creates a detached snapshot from one active world view.</summary>
    /// <param name="world">The world view valid for the current decision.</param>
    /// <param name="ignoreFogOfWar">Whether hidden map information is included.</param>
    /// <returns>The copied placement map.</returns>
    public static PlacementMapSnapshot Create(AiWorldView world, bool ignoreFogOfWar)
    {
        ArgumentNullException.ThrowIfNull(world);
        return new PlacementMapSnapshot(world.CreateMapSnapshot(ignoreFogOfWar));
    }

    /// <summary>Gets the terrain at one tile.</summary>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <returns>The copied terrain attribute.</returns>
    public TerrainAttribute GetTerrain(int column, int row)
    {
        ValidateCoordinates(column, row);
        return _snapshot.MapView.GetTerrain(column, row);
    }

    /// <summary>Gets the visibility at one tile.</summary>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <returns>The copied visibility state.</returns>
    public FogOfWarTileState GetVisibility(int column, int row)
    {
        ValidateCoordinates(column, row);
        return _snapshot.MapView.GetVisibility(column, row);
    }

    /// <summary>Validates one tile coordinate before indexing the copied map.</summary>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    private void ValidateCoordinates(int column, int row)
    {
        if ((uint)column >= (uint)WidthInTiles || (uint)row >= (uint)HeightInTiles)
        {
            throw new ArgumentOutOfRangeException(
                nameof(column),
                $"Tile ({column}, {row}) lies outside the map.");
        }
    }
}
