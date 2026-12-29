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

using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Navigation;
using System.Diagnostics.CodeAnalysis;

namespace GameCoreLib.Map;

/// <summary>
/// Stores the gameplay data of a tile-based map.
/// </summary>
public sealed class GameMap
{
    /// <summary>Width of the scenery outside the camera in a multiplayer match.</summary>
    public const int HiddenBorderTiles = 2;

    /// <summary>Only match maps reserve the hidden border. Editor grids use the full extent.</summary>
    internal bool HasHiddenBorder { get; set; }

    private readonly List<GameEntity> _entities = [];
    private readonly Dictionary<Guid, GameEntity> _entitiesById = [];
    private readonly IReadOnlyList<GameEntity> _readOnlyEntities;
    private bool _hasRandomSeed;

    /// <summary>Gets the revision of terrain-independent static navigation obstacles.</summary>
    internal long NavigationRevision
    {
        get; private set;
    }

    /// <summary>
    /// Gets the cache of static navigation data, or <see langword="null"/> while the terrain may still change.
    /// </summary>
    internal NavigationSnapshotCache? NavigationCache
    {
        get; private set;
    }

    /// <summary>
    /// Gets the map width in tiles.
    /// </summary>
    public int WidthInTiles
    {
        get;
    }

    /// <summary>
    /// Gets the map height in tiles.
    /// </summary>
    public int HeightInTiles
    {
        get;
    }

    /// <summary>
    /// Gets the map width in pixels.
    /// </summary>
    public int WidthInPixels
    {
        get;
    }

    /// <summary>
    /// Gets the map height in pixels.
    /// </summary>
    public int HeightInPixels
    {
        get;
    }

    /// <summary>
    /// Gets the map tiles indexed by column and row.
    /// </summary>
    public MapTile[,] Tiles
    {
        get;
    }

    /// <summary>
    /// Gets all gameplay entities placed on the map.
    /// </summary>
    public IReadOnlyList<GameEntity> Entities => _readOnlyEntities;

    /// <summary>
    /// Gets the match seed from which per-entity random streams are derived.
    /// </summary>
    public int RandomSeed
    {
        get; private set;
    }

    /// <summary>
    /// Gets the armour and damage values the match on this map is played with.
    /// </summary>
    public CombatBalance CombatBalance
    {
        get; private set;
    } = CombatBalance.Default;

    /// <summary>
    /// Assigns the combat balance of the game state this map belongs to.
    /// </summary>
    /// <param name="combatBalance">The armour and damage values of the match.</param>
    internal void AssignCombatBalance(CombatBalance combatBalance)
    {
        ArgumentNullException.ThrowIfNull(combatBalance);
        CombatBalance = combatBalance;
    }

    /// <summary>
    /// Assigns the match seed of the game state this map belongs to.
    /// </summary>
    /// <param name="randomSeed">The shared deterministic seed of the match.</param>
    /// <remarks>
    /// Entities that a level file placed before a match existed are seeded here, so that the
    /// same map played twice does not repeat its combat rolls. Entities that already carry a
    /// stream keep it, so restoring a snapshot cannot rewind an ongoing match.
    /// </remarks>
    internal void AssignRandomSeed(int randomSeed)
    {
        RandomSeed = randomSeed;
        _hasRandomSeed = true;
        foreach (GameEntity entity in _entities)
        {
            SeedRandomStream(entity);
        }
    }

    /// <summary>
    /// Adds an entity while preserving unique non-empty identifiers.
    /// </summary>
    /// <param name="entity">The entity to add.</param>
    public void AddEntity(GameEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (entity.Id == Guid.Empty || _entitiesById.ContainsKey(entity.Id))
        {
            throw new InvalidOperationException(
                $"Entity identifier {entity.Id} must be non-empty and unique.");
        }

        SeedRandomStream(entity);
        _entities.Add(entity);
        _entitiesById.Add(entity.Id, entity);
        RegisterNavigationChange(entity);
    }

    /// <summary>
    /// Finds an entity by its stable identifier.
    /// </summary>
    /// <param name="id">The non-empty entity identifier.</param>
    /// <param name="entity">Receives the matching entity when it exists.</param>
    /// <returns>Whether the map contains the entity.</returns>
    public bool TryGetEntity(Guid id, [NotNullWhen(true)] out GameEntity? entity) =>
        _entitiesById.TryGetValue(id, out entity);

    /// <summary>
    /// Replaces an existing entity while retaining its collection position.
    /// </summary>
    /// <param name="existing">The entity to replace.</param>
    /// <param name="replacement">The replacement entity.</param>
    public void ReplaceEntity(GameEntity existing, GameEntity replacement)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(replacement);
        int index = _entities.IndexOf(existing);
        if (index < 0)
        {
            throw new KeyNotFoundException($"Entity {existing.Id} is not part of the map.");
        }

        if (replacement.Id == Guid.Empty ||
            replacement.Id != existing.Id && _entitiesById.ContainsKey(replacement.Id))
        {
            throw new InvalidOperationException(
                $"Entity identifier {replacement.Id} must be non-empty and unique.");
        }

        SeedRandomStream(replacement);
        _entities[index] = replacement;
        _entitiesById.Remove(existing.Id);
        _entitiesById.Add(replacement.Id, replacement);
        if (IsNavigationObstacle(existing) || IsNavigationObstacle(replacement))
        {
            NavigationRevision = checked(NavigationRevision + 1);
        }
    }

    /// <summary>
    /// Removes one entity from the map.
    /// </summary>
    /// <param name="entity">The entity to remove.</param>
    /// <returns>Whether the entity was present.</returns>
    public bool RemoveEntity(GameEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        bool removed = _entities.Remove(entity);
        if (removed)
        {
            _entitiesById.Remove(entity.Id);
            RegisterNavigationChange(entity);
        }

        return removed;
    }

    /// <summary>
    /// Removes all entities matching a predicate.
    /// </summary>
    /// <param name="predicate">The removal condition.</param>
    /// <returns>The number of removed entities.</returns>
    public int RemoveEntities(Predicate<GameEntity> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        bool removedNavigationObstacle = false;
        var removedEntities = new List<GameEntity>();
        int removed = _entities.RemoveAll(entity =>
        {
            bool shouldRemove = predicate(entity);
            if (shouldRemove)
            {
                removedEntities.Add(entity);
            }

            removedNavigationObstacle |= shouldRemove && IsNavigationObstacle(entity);
            return shouldRemove;
        });
        foreach (GameEntity entity in removedEntities)
        {
            _entitiesById.Remove(entity.Id);
        }
        if (removedNavigationObstacle)
        {
            NavigationRevision = checked(NavigationRevision + 1);
        }

        return removed;
    }

    /// <summary>
    /// Creates a map with the specified tile dimensions.
    /// </summary>
    public GameMap(int widthInTiles, int heightInTiles)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(widthInTiles);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(heightInTiles);

        WidthInTiles = widthInTiles;
        HeightInTiles = heightInTiles;
        WidthInPixels = checked(widthInTiles * MapTile.WidthInPixels);
        HeightInPixels = checked(heightInTiles * MapTile.HeightInPixels);
        Tiles = new MapTile[widthInTiles, heightInTiles];
        _readOnlyEntities = _entities.AsReadOnly();
    }

    /// <summary>
    /// Copies the terrain of an equally sized map into this map.
    /// </summary>
    /// <param name="source">The map holding the terrain to copy.</param>
    /// <remarks>
    /// Terrain is fixed for the duration of a match: it is written when a level is imported or
    /// read and never again. A map rebuilt from a state snapshot therefore carries no terrain of
    /// its own and takes it from the level both peers already loaded, which keeps the snapshot
    /// free of data that never changes.
    /// </remarks>
    public void CopyTerrainFrom(GameMap source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.WidthInTiles != WidthInTiles || source.HeightInTiles != HeightInTiles)
        {
            throw new ArgumentException(
                $"The terrain source measures {source.WidthInTiles}x{source.HeightInTiles} tiles, " +
                $"but this map measures {WidthInTiles}x{HeightInTiles} tiles.",
                nameof(source));
        }

        for (int row = 0; row < HeightInTiles; row++)
        {
            for (int column = 0; column < WidthInTiles; column++)
            {
                Tiles[column, row] = source.Tiles[column, row];
            }
        }

        if (NavigationCache is not null)
        {
            // Navigation data cached before the copy describes the old terrain.
            NavigationCache = new NavigationSnapshotCache();
        }
    }

    /// <summary>
    /// Lets navigation reuse its static data from tick to tick.
    /// </summary>
    /// <remarks>
    /// Only a gameplay map may enable the cache: the cache assumes that the terrain no longer
    /// changes, while the map generator and the editor keep painting terrain into their maps.
    /// </remarks>
    internal void EnableNavigationCache() => NavigationCache ??= new NavigationSnapshotCache();

    /// <summary>
    /// Seeds the random stream of one entity that does not have one yet.
    /// </summary>
    /// <param name="entity">The entity to seed.</param>
    /// <remarks>
    /// Nothing happens while the map has no match seed. A map opened in the editor or read
    /// from a level file therefore keeps unseeded entities until it joins a match.
    /// </remarks>
    private void SeedRandomStream(GameEntity entity)
    {
        if (_hasRandomSeed && entity.RandomState == 0)
        {
            entity.RandomState = DeterministicRandom.CreateSeed(RandomSeed, entity.Id);
        }
    }

    /// <summary>
    /// Advances the static navigation revision when an obstacle changes.
    /// </summary>
    /// <param name="entity">The added or removed entity.</param>
    private void RegisterNavigationChange(GameEntity entity)
    {
        if (IsNavigationObstacle(entity))
        {
            NavigationRevision = checked(NavigationRevision + 1);
        }
    }

    /// <summary>
    /// Gets whether one entity contributes to the static navigation obstacle map.
    /// </summary>
    /// <param name="entity">The entity to classify.</param>
    /// <returns>Whether adding or removing it invalidates flow fields.</returns>
    private static bool IsNavigationObstacle(GameEntity entity) =>
        entity is StructureEntity or TechBunker;
}
