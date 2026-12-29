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

namespace GameCoreLib.LevelFiles.Documents;

/// <summary>
/// Contains the serializable map, start-position, and entity data stored in <c>level.json</c>.
/// </summary>
internal sealed class LevelDocument
{
    /// <summary>
    /// Gets or sets the map width in tiles.
    /// </summary>
    public int WidthInTiles
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the map height in tiles.
    /// </summary>
    public int HeightInTiles
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the map tiles in row-major order.
    /// </summary>
    public TileDocument[]? Tiles
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the player start positions.
    /// </summary>
    public StartPositionDocument[]? StartPositions
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the player definitions used by entity ownership and palette selection.
    /// </summary>
    public PlayerDocument[]? Players
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the entities placed on the map.
    /// </summary>
    public EntityDocument[]? Entities
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the rational 30-Hz production scheduler remainder when production is active.
    /// </summary>
    public int? ProductionStepAccumulator
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets all active and paused production orders, or <see langword="null"/> for a map without runtime production.
    /// </summary>
    public ProductionOrderDocument[]? ProductionOrders
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the prototype designs saved on the vehicle factories.
    /// </summary>
    public PrototypeDesignDocument[]? PrototypeDesigns
    {
        get; set;
    }
}
