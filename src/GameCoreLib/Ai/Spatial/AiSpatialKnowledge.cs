/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Navigation;
using GameCoreLib.Production;

namespace GameCoreLib.Ai;

/// <summary>Shares terrain, visibility and cached occupancy for one decision.</summary>
internal sealed class AiSpatialKnowledge
{
    internal LockstepGameState State { get; }
    internal int PlayerId { get; }
    internal AiMapView MapView { get; }
    internal AiDecisionScope DecisionScope { get; }
    internal bool IgnoreFogOfWar { get; }
    internal bool[,] KnownStructureObstacles { get; }

    /// <summary>The anchor states of every movement class searched in this decision, row-major.</summary>
    /// <remarks>
    /// A route search checks every footprint tile of an anchor many times over: once per neighbour it is reached
    /// from and again for the corners of diagonal steps. The states are computed on first use and kept for the
    /// lifetime of this instance, during which neither terrain, obstacles, nor visibility change.
    /// </remarks>
    private readonly Dictionary<(int MovementMask, int Size, bool IsAir), byte[]> _anchorStates = [];
    private ulong? _routeFingerprint;

    private Dictionary<Point, Guid>? _knownGroundOccupancy;

    /// <summary>
    /// Creates the query service for one decision snapshot.
    /// </summary>
    /// <param name="state">The current authoritative state.</param>
    /// <param name="playerId">The observing player identifier.</param>
    /// <param name="mapView">The immutable terrain and visibility snapshot.</param>
    /// <param name="decisionScope">The synchronous decision lifetime.</param>
    /// <param name="ignoreFogOfWar">
    /// Whether every entity counts as known and every tile as observable.
    /// </param>
    internal AiSpatialKnowledge(
        LockstepGameState state,
        int playerId,
        AiMapView mapView,
        AiDecisionScope decisionScope,
        bool ignoreFogOfWar = false)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(mapView);
        ArgumentNullException.ThrowIfNull(decisionScope);
        State = state;
        PlayerId = playerId;
        MapView = mapView;
        DecisionScope = decisionScope;
        IgnoreFogOfWar = ignoreFogOfWar;
        KnownStructureObstacles = CreateKnownStructureObstacles();
    }

    /// <summary>
    /// Gets a fingerprint of everything the route searches of these queries depend on besides the static terrain:
    /// the known structure obstacles and the unexplored tiles.
    /// </summary>
    /// <remarks>
    /// The route searches of two decisions of the same player and fog mode with equal fingerprints return the same
    /// results, so a computer player may keep a cost map for as long as the fingerprint stays the same instead of
    /// searching again in every decision.
    /// </remarks>
    public ulong RouteFingerprint
    {
        get
        {
            DecisionScope.EnsureActive();
            return _routeFingerprint ??= ComputeRouteFingerprint();
        }
    }

    /// <summary>
    /// Determines whether static terrain accepts a unit definition and its complete footprint.
    /// </summary>
    /// <param name="unitDefinitionId">The stable unit-definition identifier.</param>
    /// <param name="anchor">The prospective anchor tile.</param>
    /// <returns>Whether the footprint is inside the map and passable on terrain alone.</returns>
    public bool IsTerrainPassable(int unitDefinitionId, Point anchor)
    {
        DecisionScope.EnsureActive();
        return UnitDefinitionCatalog.TryGet(unitDefinitionId, out UnitDefinition? definition) &&
            IsTerrainPassable(definition, anchor);
    }

    /// <summary>Gets whether terrain alone permits a unit footprint.</summary>
    /// <param name="definition">The moving unit definition.</param>
    /// <param name="anchor">The prospective anchor tile.</param>
    /// <returns>Whether every footprint tile permits traversal.</returns>
    internal bool IsTerrainPassable(UnitDefinition definition, Point anchor)
    {
        Rectangle footprint = UnitNavigationGrid.GetFootprintBounds(
            anchor,
            definition.NavigationSizeInTiles);
        if (!IsInsideMap(footprint))
        {
            return false;
        }

        if (definition.MovementType == UnitMovementType.Air)
        {
            return true;
        }

        for (int row = footprint.Top; row < footprint.Bottom; row++)
        {
            for (int column = footprint.Left; column < footprint.Right; column++)
            {
                if (!TerrainMovementCatalog.IsPassable(
                        definition,
                        MapView.GetTerrain(column, row)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Gets whether every footprint tile has been explored.</summary>
    /// <param name="definition">The moving unit definition.</param>
    /// <param name="anchor">The prospective anchor tile.</param>
    /// <returns>Whether hidden static occupancy is the only remaining uncertainty.</returns>
    internal bool IsFootprintExplored(UnitDefinition definition, Point anchor)
    {
        Rectangle footprint = UnitNavigationGrid.GetFootprintBounds(
            anchor,
            definition.NavigationSizeInTiles);
        for (int row = footprint.Top; row < footprint.Bottom; row++)
        {
            for (int column = footprint.Left; column < footprint.Right; column++)
            {
                if (MapView.GetVisibility(column, row) ==
                    FogOfWarTileState.Unexplored)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Gets whether a known static structure blocks any footprint tile.</summary>
    /// <param name="definition">The moving unit definition.</param>
    /// <param name="anchor">The prospective anchor tile.</param>
    /// <returns>Whether the footprint overlaps a known obstacle.</returns>
    internal bool IsKnownBlocked(UnitDefinition definition, Point anchor)
    {
        if (definition.MovementType == UnitMovementType.Air)
        {
            return false;
        }

        Rectangle footprint = UnitNavigationGrid.GetFootprintBounds(
            anchor,
            definition.NavigationSizeInTiles);
        for (int row = footprint.Top; row < footprint.Bottom; row++)
        {
            for (int column = footprint.Left; column < footprint.Right; column++)
            {
                if (KnownStructureObstacles[column, row])
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>The anchor state was computed.</summary>
    private const byte ComputedAnchor = 1;

    /// <summary>Terrain permits the whole footprint inside the map, and no known obstacle overlaps it.</summary>
    internal const byte UsableAnchor = 2;

    /// <summary>Every footprint tile inside the map has been explored.</summary>
    internal const byte ExploredAnchor = 4;

    /// <summary>Gets the anchor states of the movement class of a unit definition, computed on first use.</summary>
    /// <param name="definition">The moving unit definition.</param>
    /// <returns>The row-major states; zero where not computed yet.</returns>
    internal byte[] GetAnchorStates(UnitDefinition definition)
    {
        var key = (definition.MovementMask, definition.NavigationSizeInTiles,
            definition.MovementType == UnitMovementType.Air);
        if (!_anchorStates.TryGetValue(key, out byte[]? states))
        {
            states = new byte[State.Map.WidthInTiles * State.Map.HeightInTiles];
            _anchorStates.Add(key, states);
        }

        return states;
    }

    /// <summary>Gets the state of one anchor, computing it on first use.</summary>
    /// <param name="states">The anchor states of the definition's movement class.</param>
    /// <param name="definition">The moving unit definition.</param>
    /// <param name="anchor">The anchor tile, possibly outside the map.</param>
    /// <returns>The state flags; zero outside the map.</returns>
    internal byte GetAnchorState(byte[] states, UnitDefinition definition, Point anchor)
    {
        if (!MapView.IsInside(anchor.X, anchor.Y))
        {
            return 0;
        }

        int index = anchor.Y * State.Map.WidthInTiles + anchor.X;
        byte state = states[index];
        if (state != 0)
        {
            return state;
        }

        state = ComputedAnchor;
        if (IsTerrainPassable(definition, anchor))
        {
            state |= IsKnownBlocked(definition, anchor) ? (byte)0 : UsableAnchor;
            state |= IsFootprintExplored(definition, anchor) ? ExploredAnchor : (byte)0;
        }

        states[index] = state;
        return state;
    }

    /// <summary>Checks an adjacent move including diagonal corner rules.</summary>
    /// <param name="states">The anchor states of the definition's movement class.</param>
    /// <param name="definition">The moving unit definition.</param>
    /// <param name="required">The states both corners of a diagonal step need.</param>
    /// <param name="from">The current anchor.</param>
    /// <param name="offset">The step to the next anchor.</param>
    /// <returns>Whether a diagonal step's corner footprints are passable, free, and known as required.</returns>
    internal bool CanTraverse(byte[] states, UnitDefinition definition, byte required, Point from, Point offset)
    {
        if (offset.X == 0 || offset.Y == 0)
        {
            return true;
        }

        return (GetAnchorState(states, definition, new Point(from.X + offset.X, from.Y)) & required) == required &&
            (GetAnchorState(states, definition, new Point(from.X, from.Y + offset.Y)) & required) == required;
    }

    /// <summary>Hashes the known obstacles and the unexplored tiles with FNV-1a, two bits per tile.</summary>
    /// <returns>The fingerprint of <see cref="RouteFingerprint"/>.</returns>
    private ulong ComputeRouteFingerprint()
    {
        const ulong offsetBasis = 14695981039346656037;
        const ulong prime = 1099511628211;
        ulong hash = offsetBasis;
        for (int row = 0; row < State.Map.HeightInTiles; row++)
        {
            for (int column = 0; column < State.Map.WidthInTiles; column++)
            {
                int bits = (KnownStructureObstacles[column, row] ? 1 : 0) |
                    (MapView.GetVisibility(column, row) == FogOfWarTileState.Unexplored ? 2 : 0);
                hash = (hash ^ (ulong)bits) * prime;
            }
        }

        return hash;
    }

    /// <summary>Builds the static obstacle field from allied and currently visible map objects.</summary>
    /// <returns>The known obstacle cells.</returns>
    private bool[,] CreateKnownStructureObstacles()
    {
        var result = new bool[State.Map.WidthInTiles, State.Map.HeightInTiles];
        foreach (GameEntity entity in State.Map.Entities)
        {
            if (entity is not (StructureEntity or TechBunker) || !IsLegallyKnown(entity))
            {
                continue;
            }

            Point anchor = GetTile(entity.Position);
            if (entity is StructureEntity structure &&
                BuildingDefinitionCatalog.TryGet(
                    structure.DefinitionId,
                    out BuildingDefinition? definition))
            {
                Rectangle bounds = definition.Footprint.GetTileBounds(anchor.X, anchor.Y);
                for (int row = Math.Max(0, bounds.Top);
                     row < Math.Min(State.Map.HeightInTiles, bounds.Bottom);
                     row++)
                {
                    for (int column = Math.Max(0, bounds.Left);
                         column < Math.Min(State.Map.WidthInTiles, bounds.Right);
                         column++)
                    {
                        if (definition.Footprint.IsOccupiedCell(
                                column - bounds.Left,
                                row - bounds.Top))
                        {
                            result[column, row] = true;
                        }
                    }
                }
            }
            else if ((uint)anchor.X < (uint)State.Map.WidthInTiles &&
                (uint)anchor.Y < (uint)State.Map.HeightInTiles)
            {
                result[anchor.X, anchor.Y] = true;
            }
        }

        return result;
    }

    /// <summary>Gets the ground cells blocked by units this player is allowed to know.</summary>
    /// <remarks>
    /// Cruising aircraft occupy nothing, so only resting, starting, and descending ones appear
    /// here. The map is built once per decision because a landing search inspects many tiles.
    /// </remarks>
    /// <returns>The blocked cells and the unit occupying each of them.</returns>
    internal IReadOnlyDictionary<Point, Guid> GetKnownGroundOccupancy()
    {
        if (_knownGroundOccupancy is not null)
        {
            return _knownGroundOccupancy;
        }

        _knownGroundOccupancy = [];
        foreach (MobileEntity unit in State.Map.Entities.OfType<MobileEntity>())
        {
            if (unit.HitPoints <= 0 ||
                unit.IsLoaded ||
                !IsLegallyKnown(unit) ||
                !UnitDefinitionCatalog.TryGet(unit.DefinitionId, out UnitDefinition? definition) ||
                !UnitOccupancyLayerResolver.OccupiesGround(unit, definition))
            {
                continue;
            }

            Rectangle footprint = UnitNavigationGrid.GetFootprintBounds(
                UnitNavigationGrid.GetCell(unit.Position),
                definition.NavigationSizeInTiles);
            for (int row = Math.Max(0, footprint.Top);
                 row < Math.Min(State.Map.HeightInTiles, footprint.Bottom);
                 row++)
            {
                for (int column = Math.Max(0, footprint.Left);
                     column < Math.Min(State.Map.WidthInTiles, footprint.Right);
                     column++)
                {
                    _knownGroundOccupancy[new Point(column, row)] = unit.Id;
                }
            }
        }

        return _knownGroundOccupancy;
    }

    /// <summary>Collects the enemies the observing player currently sees.</summary>
    /// <returns>The identifiers a threat map may be built from.</returns>
    internal HashSet<Guid> CreateVisibleEnemyIds()
    {
        var result = new HashSet<Guid>();
        foreach (GameEntity entity in State.Map.Entities)
        {
            if (!State.Match.AreAllied(PlayerId, entity.OwnerId) &&
                (IgnoreFogOfWar ||
                    State.FogOfWar.IsEntityCurrentlyVisible(PlayerId, entity, State.Match)))
            {
                result.Add(entity.Id);
            }
        }

        return result;
    }

    /// <summary>Gets whether one obstacle may influence this player's query results.</summary>
    /// <param name="entity">The potential obstacle.</param>
    /// <returns>Whether it is allied or currently visible.</returns>
    internal bool IsLegallyKnown(GameEntity entity) =>
        IgnoreFogOfWar ||
        State.Match.AreAllied(PlayerId, entity.OwnerId) ||
        State.FogOfWar.IsEntityVisible(PlayerId, entity, State.Match);

    /// <summary>Converts a world position to its containing tile.</summary>
    /// <param name="position">The world position.</param>
    /// <returns>The containing tile.</returns>
    private static Point GetTile(FixedVector2 position)
    {
        long tileSizeRaw = (long)MapTile.WidthInPixels * Fixed64.OneRaw;
        return new Point(
            checked((int)(position.X.RawValue / tileSizeRaw)),
            checked((int)(position.Y.RawValue / tileSizeRaw)));
    }

    /// <summary>Tries to convert a non-negative world position into an in-map anchor tile.</summary>
    /// <param name="position">The world position.</param>
    /// <param name="anchor">The resolved anchor.</param>
    /// <returns>Whether the position lies inside the map.</returns>
    internal bool TryGetAnchor(FixedVector2 position, out Point anchor)
    {
        if (position.X < Fixed64.Zero || position.Y < Fixed64.Zero)
        {
            anchor = new Point(-1, -1);
            return false;
        }

        anchor = GetTile(position);
        return (uint)anchor.X < (uint)State.Map.WidthInTiles &&
            (uint)anchor.Y < (uint)State.Map.HeightInTiles;
    }

    /// <summary>Gets whether a tile rectangle is completely inside the map.</summary>
    /// <param name="bounds">The tile rectangle.</param>
    /// <returns>Whether all its tiles are valid.</returns>
    internal bool IsInsideMap(Rectangle bounds) =>
        bounds.Left >= 0 &&
        bounds.Top >= 0 &&
        bounds.Right <= State.Map.WidthInTiles &&
        bounds.Bottom <= State.Map.HeightInTiles;

    /// <summary>Expands a rectangle and clips it to the map.</summary>
    /// <param name="bounds">The source rectangle.</param>
    /// <param name="distance">The expansion distance.</param>
    /// <returns>The clipped information area.</returns>
    internal Rectangle ExpandAndClip(Rectangle bounds, int distance)
    {
        int left = Math.Max(0, bounds.Left - distance);
        int top = Math.Max(0, bounds.Top - distance);
        int right = Math.Min(State.Map.WidthInTiles, bounds.Right + distance);
        int bottom = Math.Min(State.Map.HeightInTiles, bounds.Bottom + distance);
        return new Rectangle(left, top, right - left, bottom - top);
    }

    /// <summary>Gets whether every tile in a rectangle is observable under the selected rule.</summary>
    /// <param name="bounds">The tile rectangle.</param>
    /// <returns>Whether hidden occupancy cannot influence the placement result.</returns>
    internal bool AllTilesObservable(Rectangle bounds)
    {
        for (int row = bounds.Top; row < bounds.Bottom; row++)
        {
            for (int column = bounds.Left; column < bounds.Right; column++)
            {
                if (!IsTileObservable(column, row))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Gets whether a tile reveals current occupancy under the selected fog rule.</summary>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <returns>Whether current entities on the tile are legally observable.</returns>
    internal bool IsTileObservable(int column, int row) =>
        IgnoreFogOfWar ||
        (State.FogOfWar.Mode == MultiplayerFogOfWarMode.Explored
            ? MapView.GetVisibility(column, row) != FogOfWarTileState.Unexplored
            : MapView.GetVisibility(column, row) == FogOfWarTileState.Visible);
}
