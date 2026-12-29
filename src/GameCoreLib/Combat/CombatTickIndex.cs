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

using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map;

namespace GameCoreLib.Combat;

/// <summary>
/// Indexes the immutable positions observed by one combat tick.
/// </summary>
/// <remarks>
/// Combat runs after movement. Entities may die during combat, but no entity changes its
/// position until the next movement tick, so one spatial snapshot can be shared by target
/// acquisition, line of sight, and area damage. Callers still validate that indexed entities
/// are alive before using them.
/// <para>
/// Only the per-tile lookup of damageable entities is needed in almost every tick. The tables of
/// splash occupancy, fences, and shot-blocking structures are built on their first use, from the
/// entities and tiles recorded when the index was created, so they describe the same moment.
/// </para>
/// </remarks>
internal sealed class CombatTickIndex
{
    private readonly Dictionary<Point, List<DamageableEntity>> _damageableByTile = [];
    private readonly List<DamageableTile> _damageableTiles = [];
    private readonly List<IndexedEntity> _indexedEntities = [];
    private Dictionary<Point, List<DamageableEntity>>? _groundSplashByTile;
    private Dictionary<Point, Fence>? _fenceByTile;
    private Dictionary<Point, StructureEntity>? _blockingStructureByTile;

    /// <summary>
    /// Builds an index from the positions at the beginning of one combat tick.
    /// </summary>
    /// <param name="map">The map whose combat state is indexed.</param>
    internal CombatTickIndex(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);

        foreach (DamageableEntity entity in map.Entities
            .OfType<DamageableEntity>()
            .Where(entity => !entity.IsDestroyed && entity is not MobileEntity { IsLoaded: true })
            .OrderBy(entity => entity.Id))
        {
            Point tile = CombatGeometry.ToTile(entity.Position);
            if (!_damageableByTile.TryGetValue(tile, out List<DamageableEntity>? bucket))
            {
                bucket = [];
                _damageableByTile.Add(tile, bucket);
            }

            bucket.Add(entity);
            _indexedEntities.Add(new IndexedEntity(entity, tile));
        }

        foreach ((Point tile, List<DamageableEntity> bucket) in _damageableByTile)
        {
            _damageableTiles.Add(new DamageableTile(tile, bucket));
        }

        _damageableTiles.Sort(static (first, second) => CompareRowMajor(first.Tile, second.Tile));
    }

    /// <summary>Gets the splash candidates of every tile, building the table on first use.</summary>
    private Dictionary<Point, List<DamageableEntity>> GroundSplashByTile =>
        _groundSplashByTile ??= CreateGroundSplashIndex();

    /// <summary>Gets the living fence of every tile, building the table on first use.</summary>
    private Dictionary<Point, Fence> FenceByTile => _fenceByTile ??= CreateFenceIndex();

    /// <summary>Gets the shot-blocking structure of every tile, building the table on first use.</summary>
    private Dictionary<Point, StructureEntity> BlockingStructureByTile =>
        _blockingStructureByTile ??= CreateBlockingStructureIndex();

    /// <summary>
    /// Indexes the splash candidates of every recorded entity.
    /// </summary>
    /// <returns>The splash candidates of every occupied tile in stable entity order.</returns>
    private Dictionary<Point, List<DamageableEntity>> CreateGroundSplashIndex()
    {
        var groundSplashByTile = new Dictionary<Point, List<DamageableEntity>>();
        foreach ((DamageableEntity entity, Point tile) in _indexedEntities)
        {
            IndexGroundSplash(groundSplashByTile, entity, tile);
        }

        return groundSplashByTile;
    }

    /// <summary>
    /// Indexes the recorded fences, keeping the one with the lowest identifier on each tile.
    /// </summary>
    /// <returns>The fence of every tile that has one.</returns>
    private Dictionary<Point, Fence> CreateFenceIndex()
    {
        var fenceByTile = new Dictionary<Point, Fence>();
        foreach ((DamageableEntity entity, Point tile) in _indexedEntities)
        {
            if (entity is Fence fence)
            {
                fenceByTile.TryAdd(tile, fence);
            }
        }

        return fenceByTile;
    }

    /// <summary>Indexes structures on occupied mask cells and other entities on their anchor.</summary>
    /// <remarks>Only occupied cells contribute to splash damage. Reserved cells are excluded.</remarks>
    private static void IndexGroundSplash(
        Dictionary<Point, List<DamageableEntity>> groundSplashByTile,
        DamageableEntity entity,
        Point anchor)
    {
        if (entity is StructureEntity structure &&
            BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? definition))
        {
            BuildingFootprint footprint = definition.Footprint;
            Rectangle bounds = footprint.GetTileBounds(anchor.X, anchor.Y);
            for (int row = 0; row < footprint.HeightInTiles; row++)
            {
                for (int column = 0; column < footprint.WidthInTiles; column++)
                {
                    if (footprint.IsOccupiedCell(column, row))
                    {
                        AddGroundSplashTile(
                            groundSplashByTile,
                            new Point(bounds.X + column, bounds.Y + row),
                            entity);
                    }
                }
            }
            return;
        }
        AddGroundSplashTile(groundSplashByTile, anchor, entity);
    }

    /// <summary>Adds one candidate to a splash tile in stable entity order.</summary>
    private static void AddGroundSplashTile(
        Dictionary<Point, List<DamageableEntity>> groundSplashByTile,
        Point tile,
        DamageableEntity entity)
    {
        if (!groundSplashByTile.TryGetValue(tile, out List<DamageableEntity>? bucket))
        {
            bucket = [];
            groundSplashByTile.Add(tile, bucket);
        }
        bucket.Add(entity);
    }

    /// <summary>Enumerates ground splash occupancy, including repeated multi-cell buildings.</summary>
    /// <remarks>The impact resolver deduplicates targets before applying damage.</remarks>
    internal IEnumerable<DamageableEntity> EnumerateGroundSplash(Rectangle bounds)
    {
        for (int y = bounds.Y; y < bounds.Y + bounds.Height; y++)
        {
            for (int x = bounds.X; x < bounds.X + bounds.Width; x++)
            {
                if (GroundSplashByTile.TryGetValue(new Point(x, y), out List<DamageableEntity>? bucket))
                {
                    foreach (DamageableEntity entity in bucket)
                    {
                        yield return entity;
                    }
                }
            }
        }
    }

    /// <summary>Records every tile a structure covers with the building-occupancy flag.</summary>
    /// <returns>The blocking structure of every covered tile, the lowest identifier winning.</returns>
    private Dictionary<Point, StructureEntity> CreateBlockingStructureIndex()
    {
        var blockingStructureByTile = new Dictionary<Point, StructureEntity>();
        foreach ((DamageableEntity entity, Point anchor) in _indexedEntities)
        {
            if (entity is not StructureEntity structure ||
                structure is Fence ||
                !BuildingDefinitionCatalog.TryGet(
                    structure.DefinitionId,
                    out BuildingDefinition? definition) ||
                (CombatDefinitionCatalog.TryGet(
                        structure.DefinitionId,
                        out CombatDefinition? combat) &&
                    combat.IsShootThrough))
            {
                continue;
            }

            BuildingFootprint footprint = definition.Footprint;
            Rectangle bounds = footprint.GetTileBounds(anchor.X, anchor.Y);
            for (int relativeRow = 0; relativeRow < footprint.HeightInTiles; relativeRow++)
            {
                for (int relativeColumn = 0; relativeColumn < footprint.WidthInTiles; relativeColumn++)
                {
                    if (!footprint.IsOccupiedCell(relativeColumn, relativeRow))
                    {
                        continue;
                    }

                    blockingStructureByTile.TryAdd(
                        new Point(bounds.X + relativeColumn, bounds.Y + relativeRow),
                        structure);
                }
            }
        }

        return blockingStructureByTile;
    }

    /// <summary>
    /// Gets the indexed damageable entities occupying one tile.
    /// </summary>
    /// <param name="tile">The tile to inspect.</param>
    /// <returns>The entities ordered by identifier, or an empty list.</returns>
    internal IReadOnlyList<DamageableEntity> GetDamageable(Point tile) =>
        _damageableByTile.TryGetValue(tile, out List<DamageableEntity>? bucket)
            ? bucket
            : [];

    /// <summary>
    /// Gets the living fence occupying one tile.
    /// </summary>
    /// <param name="tile">The tile to inspect.</param>
    /// <param name="fence">Receives the fence when one is present.</param>
    /// <returns>Whether the indexed tile contains a fence.</returns>
    internal bool TryGetFence(Point tile, out Fence? fence) =>
        FenceByTile.TryGetValue(tile, out fence);

    /// <summary>
    /// Gets the structure whose footprint stops shots on one tile.
    /// </summary>
    /// <param name="tile">The tile to inspect.</param>
    /// <param name="structure">Receives the blocking structure when one covers the tile.</param>
    /// <returns>Whether an indexed structure blocks the tile.</returns>
    internal bool TryGetBlockingStructure(Point tile, out StructureEntity? structure) =>
        BlockingStructureByTile.TryGetValue(tile, out structure);

    /// <summary>
    /// Enumerates damageable entities from a square tile window.
    /// </summary>
    /// <param name="centre">The centre tile.</param>
    /// <param name="radius">The non-negative window radius.</param>
    /// <returns>Indexed candidates in stable tile and entity order.</returns>
    /// <remarks>
    /// Only occupied tiles are visited. They are kept in row-major order, which is the order a
    /// walk over every tile of the window would meet them in.
    /// </remarks>
    internal IEnumerable<DamageableEntity> EnumerateDamageable(Point centre, int radius)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(radius);
        int left = centre.X - radius;
        int right = centre.X + radius;
        int bottom = centre.Y + radius;
        for (int index = FindFirstTileInRow(centre.Y - radius); index < _damageableTiles.Count; index++)
        {
            DamageableTile occupied = _damageableTiles[index];
            if (occupied.Tile.Y > bottom)
            {
                yield break;
            }

            if (occupied.Tile.X < left || occupied.Tile.X > right)
            {
                continue;
            }

            foreach (DamageableEntity entity in occupied.Entities)
            {
                yield return entity;
            }
        }
    }

    /// <summary>
    /// Finds the first occupied tile at or below one row.
    /// </summary>
    /// <param name="row">The first row of interest.</param>
    /// <returns>The index into the row-major tile list, or its count when no tile follows.</returns>
    private int FindFirstTileInRow(int row)
    {
        int low = 0;
        int high = _damageableTiles.Count;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            if (_damageableTiles[middle].Tile.Y < row)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>
    /// Compares two tiles row by row, then column by column.
    /// </summary>
    /// <param name="first">The first tile.</param>
    /// <param name="second">The second tile.</param>
    /// <returns>A negative, zero, or positive ordering result.</returns>
    private static int CompareRowMajor(Point first, Point second)
    {
        int row = first.Y.CompareTo(second.Y);
        return row != 0 ? row : first.X.CompareTo(second.X);
    }

    /// <summary>
    /// Contains the damageable entities of one occupied tile.
    /// </summary>
    /// <param name="Tile">The occupied tile.</param>
    /// <param name="Entities">The entities on the tile ordered by identifier.</param>
    private readonly record struct DamageableTile(Point Tile, List<DamageableEntity> Entities);

    /// <summary>
    /// Records one indexed entity with the tile it stood on when the index was created.
    /// </summary>
    /// <param name="Entity">The living damageable entity.</param>
    /// <param name="Tile">The tile of its position.</param>
    private readonly record struct IndexedEntity(DamageableEntity Entity, Point Tile);
}
