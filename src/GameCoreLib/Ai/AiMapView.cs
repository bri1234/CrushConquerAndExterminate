/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;

namespace GameCoreLib.Ai;

/// <summary>
/// Provides an immutable terrain and visibility snapshot without entities or map mutators.
/// </summary>
public sealed class AiMapView
{
    // One byte per tile, row-major: a copy of the largest maps stays below the large object heap, which a copy made
    // for every decision would otherwise fill until a full collection stalls the match.
    private readonly byte[] _terrain;
    private readonly byte[] _visibility;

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

    /// <summary>Gets the map width in world pixels.</summary>
    public int WidthInPixels => checked(WidthInTiles * MapTile.WidthInPixels);

    /// <summary>Gets the map height in world pixels.</summary>
    public int HeightInPixels => checked(HeightInTiles * MapTile.HeightInPixels);

    /// <summary>
    /// Copies terrain and visibility from the authoritative state.
    /// </summary>
    /// <param name="map">The gameplay map whose static terrain is copied.</param>
    /// <param name="fogOfWar">The current visibility state.</param>
    /// <param name="playerId">The observing player identifier.</param>
    /// <param name="ignoreFogOfWar">Whether every copied tile is treated as visible.</param>
    internal AiMapView(
        GameMap map,
        FogOfWarState fogOfWar,
        int playerId,
        bool ignoreFogOfWar = false)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(fogOfWar);
        WidthInTiles = map.WidthInTiles;
        HeightInTiles = map.HeightInTiles;
        _terrain = new byte[WidthInTiles * HeightInTiles];
        _visibility = new byte[WidthInTiles * HeightInTiles];
        for (int row = 0; row < HeightInTiles; row++)
        {
            for (int column = 0; column < WidthInTiles; column++)
            {
                int index = row * WidthInTiles + column;
                _terrain[index] = (byte)map.Tiles[column, row].Terrain;
                _visibility[index] = (byte)(ignoreFogOfWar
                    ? FogOfWarTileState.Visible
                    : fogOfWar.GetTileState(playerId, column, row));
            }
        }
    }

    /// <summary>Determines whether a tile coordinate lies inside the map.</summary>
    /// <param name="column">The zero-based column.</param>
    /// <param name="row">The zero-based row.</param>
    /// <returns>Whether the coordinate is valid.</returns>
    public bool IsInside(int column, int row) =>
        (uint)column < (uint)WidthInTiles && (uint)row < (uint)HeightInTiles;

    /// <summary>Gets the static terrain behavior of one tile.</summary>
    /// <param name="column">The zero-based column.</param>
    /// <param name="row">The zero-based row.</param>
    /// <returns>The copied terrain attribute.</returns>
    public TerrainAttribute GetTerrain(int column, int row)
    {
        ValidateCoordinates(column, row);
        return (TerrainAttribute)_terrain[row * WidthInTiles + column];
    }

    /// <summary>Gets the observing player's visibility state for one tile.</summary>
    /// <param name="column">The zero-based column.</param>
    /// <param name="row">The zero-based row.</param>
    /// <returns>The copied fog-of-war state.</returns>
    public FogOfWarTileState GetVisibility(int column, int row)
    {
        ValidateCoordinates(column, row);
        return (FogOfWarTileState)_visibility[row * WidthInTiles + column];
    }

    /// <summary>Validates one tile coordinate.</summary>
    /// <param name="column">The zero-based column.</param>
    /// <param name="row">The zero-based row.</param>
    private void ValidateCoordinates(int column, int row)
    {
        if (!IsInside(column, row))
        {
            throw new ArgumentOutOfRangeException(
                nameof(column),
                $"Tile ({column}, {row}) lies outside the map.");
        }
    }
}
