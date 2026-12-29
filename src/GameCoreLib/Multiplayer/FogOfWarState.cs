/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;

namespace GameCoreLib.Multiplayer;

/// <summary>
/// Stores and updates deterministic tile visibility for every player in a match.
/// </summary>
public sealed class FogOfWarState
{
    private static readonly Dictionary<int, Point[]> SightOffsetsByRange = [];
    private readonly Dictionary<int, PlayerVisibilityMap> _players;
    private readonly IReadOnlyDictionary<int, PlayerVisibilityMap> _readOnlyPlayers;

    /// <summary>Gets the selected fog-of-war rule.</summary>
    public MultiplayerFogOfWarMode Mode
    {
        get;
    }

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

    /// <summary>Gets each player's visibility map by player identifier.</summary>
    public IReadOnlyDictionary<int, PlayerVisibilityMap> Players => _readOnlyPlayers;

    /// <summary>
    /// Creates empty visibility fields for all active players.
    /// </summary>
    /// <param name="mode">The selected visibility rule.</param>
    /// <param name="widthInTiles">The positive map width.</param>
    /// <param name="heightInTiles">The positive map height.</param>
    /// <param name="playerIds">The unique active player identifiers.</param>
    public FogOfWarState(
        MultiplayerFogOfWarMode mode,
        int widthInTiles,
        int heightInTiles,
        IEnumerable<int> playerIds)
    {
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(widthInTiles);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(heightInTiles);
        ArgumentNullException.ThrowIfNull(playerIds);
        int[] identifiers = playerIds.Order().ToArray();
        if (identifiers.Length is < 1 or > GameRules.MaximumPlayerCount ||
            identifiers.Any(playerId => playerId <= 0) ||
            identifiers.Distinct().Count() != identifiers.Length)
        {
            throw new ArgumentException("Fog-of-war players must use unique positive identifiers.", nameof(playerIds));
        }

        Mode = mode;
        WidthInTiles = widthInTiles;
        HeightInTiles = heightInTiles;
        _players = identifiers.ToDictionary(
            playerId => playerId,
            playerId => new PlayerVisibilityMap(playerId, widthInTiles, heightInTiles));
        _readOnlyPlayers = _players.AsReadOnly();
    }

    /// <summary>
    /// Rebuilds current sight from living units and structures and commits it as exploration.
    /// Allied players share both current sight and explored terrain.
    /// </summary>
    /// <param name="map">The current gameplay map.</param>
    /// <param name="match">The current player and team relationships.</param>
    public void Update(GameMap map, MultiplayerMatchState match)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(match);
        ValidateDimensionsAndPlayers(map, match);
        foreach (PlayerVisibilityMap player in _players.Values)
        {
            player.ClearVisible();
        }

        if (Mode == MultiplayerFogOfWarMode.Off)
        {
            return;
        }

        foreach (DamageableEntity source in map.Entities
            .OfType<DamageableEntity>()
            .Where(entity =>
                !entity.IsDestroyed &&
                entity is MobileEntity { IsLoaded: false } or StructureEntity)
            .OrderBy(entity => entity.Id))
        {
            int range = SightRangeResolver.GetSightRangeInTiles(source);
            if (range <= 0 || !match.Players.ContainsKey(source.OwnerId))
            {
                continue;
            }

            Point centre = ToTile(source.Position);
            Point[] offsets = GetSightOffsets(range);
            foreach (PlayerVisibilityMap player in _players.Values)
            {
                if (!match.AreAllied(source.OwnerId, player.PlayerId))
                {
                    continue;
                }

                foreach (Point offset in offsets)
                {
                    player.Reveal(centre.X + offset.X, centre.Y + offset.Y);
                }
            }
        }

        foreach (PlayerVisibilityMap player in _players.Values)
        {
            player.CommitExploration();
        }
    }

    /// <summary>
    /// Gets one tile's state for a player, treating every tile as visible when fog is disabled.
    /// </summary>
    /// <param name="playerId">The observing player.</param>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <returns>The tile's effective visibility state.</returns>
    public FogOfWarTileState GetTileState(int playerId, int column, int row)
    {
        if (Mode == MultiplayerFogOfWarMode.Off &&
            (uint)column < (uint)WidthInTiles &&
            (uint)row < (uint)HeightInTiles)
        {
            return FogOfWarTileState.Visible;
        }

        return GetPlayer(playerId).GetTileState(column, row);
    }

    /// <summary>
    /// Determines whether an entity may be presented to one player under the selected rule.
    /// </summary>
    /// <param name="playerId">The observing player.</param>
    /// <param name="entity">The entity to inspect.</param>
    /// <param name="match">The current team relationships.</param>
    /// <returns>Whether the entity is visible.</returns>
    public bool IsEntityVisible(
        int playerId,
        GameEntity entity,
        MultiplayerMatchState match)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(match);
        if (Mode == MultiplayerFogOfWarMode.Off || match.AreAllied(playerId, entity.OwnerId))
        {
            return true;
        }

        bool useExplored = Mode == MultiplayerFogOfWarMode.Explored || IsRememberedMapObject(entity);
        return AnyEntityTileMatches(
            playerId,
            entity,
            state => useExplored
                ? state is FogOfWarTileState.Explored or FogOfWarTileState.Visible
                : state == FogOfWarTileState.Visible);
    }

    /// <summary>
    /// Determines whether an entity is visible now rather than merely remembered as a static map
    /// feature.
    /// </summary>
    /// <param name="playerId">The observing player.</param>
    /// <param name="entity">The entity to inspect.</param>
    /// <param name="match">The current team relationships.</param>
    /// <returns>Whether the selected visibility rule currently presents the entity.</returns>
    public bool IsEntityCurrentlyVisible(
        int playerId,
        GameEntity entity,
        MultiplayerMatchState match)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(match);
        if (Mode == MultiplayerFogOfWarMode.Off || match.AreAllied(playerId, entity.OwnerId))
        {
            return true;
        }

        bool useExplored = Mode == MultiplayerFogOfWarMode.Explored;
        return AnyEntityTileMatches(
            playerId,
            entity,
            state => useExplored
                ? state is FogOfWarTileState.Explored or FogOfWarTileState.Visible
                : state == FogOfWarTileState.Visible);
    }

    /// <summary>
    /// Restores one player's persistent exploration words.
    /// </summary>
    /// <param name="playerId">The player whose map is restored.</param>
    /// <param name="words">The canonical explored words.</param>
    internal void RestoreExplored(int playerId, ReadOnlySpan<ulong> words) =>
        GetPlayer(playerId).RestoreExplored(words);

    /// <summary>Gets the word count required to serialize one player's explored field.</summary>
    internal int ExploredWordCount => checked((WidthInTiles * HeightInTiles + 63) / 64);

    /// <summary>
    /// Gets one validated player visibility map.
    /// </summary>
    /// <param name="playerId">The player identifier.</param>
    /// <returns>The matching visibility map.</returns>
    private PlayerVisibilityMap GetPlayer(int playerId) =>
        _players.TryGetValue(playerId, out PlayerVisibilityMap? player)
            ? player
            : throw new ArgumentOutOfRangeException(nameof(playerId));

    /// <summary>
    /// Determines whether any tile occupied by an entity satisfies a visibility predicate.
    /// </summary>
    /// <param name="playerId">The observing player.</param>
    /// <param name="entity">The entity whose footprint is inspected.</param>
    /// <param name="predicate">The required tile state.</param>
    /// <returns>Whether at least one occupied tile matches.</returns>
    private bool AnyEntityTileMatches(
        int playerId,
        GameEntity entity,
        Func<FogOfWarTileState, bool> predicate)
    {
        Point anchor = ToTile(entity.Position);
        Rectangle bounds = entity is StructureEntity structure &&
            BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? definition)
            ? definition.Footprint.GetTileBounds(anchor.X, anchor.Y)
            : new Rectangle(anchor.X, anchor.Y, 1, 1);
        for (int row = bounds.Top; row < bounds.Bottom; row++)
        {
            for (int column = bounds.Left; column < bounds.Right; column++)
            {
                if (predicate(GetTileState(playerId, column, row)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Gets whether a static neutral map feature remains known after exploration.
    /// </summary>
    /// <param name="entity">The entity to classify.</param>
    /// <returns>Whether explored visibility is sufficient.</returns>
    private static bool IsRememberedMapObject(GameEntity entity) =>
        entity is OilPatch or TechBunker or GroundDecalEntity;

    /// <summary>
    /// Gets the cached circular offsets for one sight radius.
    /// </summary>
    /// <param name="range">The positive radius in tiles.</param>
    /// <returns>The row-major offsets inside the circle.</returns>
    private static Point[] GetSightOffsets(int range)
    {
        lock (SightOffsetsByRange)
        {
            if (SightOffsetsByRange.TryGetValue(range, out Point[]? offsets))
            {
                return offsets;
            }

            var created = new List<Point>();
            int squaredRange = checked(range * range);
            for (int y = -range; y <= range; y++)
            {
                for (int x = -range; x <= range; x++)
                {
                    if (checked(x * x + y * y) <= squaredRange)
                    {
                        created.Add(new Point(x, y));
                    }
                }
            }

            offsets = created.ToArray();
            SightOffsetsByRange.Add(range, offsets);
            return offsets;
        }
    }

    /// <summary>
    /// Converts a deterministic world position into its containing tile.
    /// </summary>
    /// <param name="position">The world position.</param>
    /// <returns>The tile coordinate.</returns>
    private static Point ToTile(FixedVector2 position) =>
        new(
            (int)(position.X.RawValue >> Fixed64.FractionalBits) / MapTile.WidthInPixels,
            (int)(position.Y.RawValue >> Fixed64.FractionalBits) / MapTile.HeightInPixels);

    /// <summary>
    /// Verifies that map and match identifiers still match the fixed visibility fields.
    /// </summary>
    /// <param name="map">The current gameplay map.</param>
    /// <param name="match">The current match.</param>
    private void ValidateDimensionsAndPlayers(GameMap map, MultiplayerMatchState match)
    {
        if (map.WidthInTiles != WidthInTiles ||
            map.HeightInTiles != HeightInTiles ||
            !_players.Keys.Order().SequenceEqual(match.Players.Keys.Order()))
        {
            throw new InvalidOperationException("Fog-of-war state does not match the gameplay map and players.");
        }
    }
}
