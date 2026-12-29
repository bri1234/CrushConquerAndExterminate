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

using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;

namespace GameCoreLib.Buildings;

/// <summary>
/// Evaluates terrain and occupancy rules for building placement.
/// </summary>
internal sealed class BuildingPlacementRules
{
    private readonly GameMap _map;

    /// <summary>
    /// Creates placement rules for one map.
    /// </summary>
    /// <param name="map">The map to inspect.</param>
    internal BuildingPlacementRules(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
    }

    /// <summary>
    /// Determines whether the definition may occupy the requested position.
    /// </summary>
    /// <param name="definition">The building definition.</param>
    /// <param name="position">The requested world position.</param>
    /// <param name="ignoredEntity">An entity replaced by the building, if any.</param>
    /// <param name="ownerId">The optional owner whose oil extractors permit defensive placement.</param>
    /// <returns>Whether placement is valid.</returns>
    internal bool CanPlace(
        BuildingDefinition definition,
        FixedVector2 position,
        GameEntity? ignoredEntity,
        int? ownerId = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return MeetsPlacementWideRules(definition, position) &&
            GetPlacementTiles(definition, position, ignoredEntity, ownerId).All(tile => tile.CanPlace);
    }

    /// <summary>
    /// Determines whether a computer player may reserve a hypothetical building site using only
    /// legally known entities.
    /// </summary>
    /// <param name="definition">The building definition.</param>
    /// <param name="position">The prospective world position.</param>
    /// <param name="ownerId">The planning player whose mobile units may move away.</param>
    /// <param name="isKnown">Determines whether one live entity is legal planning knowledge.</param>
    /// <returns>Whether terrain and every known non-movable obstruction permit the reservation.</returns>
    internal bool CanPlanPlacement(
        BuildingDefinition definition,
        FixedVector2 position,
        int ownerId,
        Func<GameEntity, bool> isKnown)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentOutOfRangeException.ThrowIfNegative(ownerId);
        ArgumentNullException.ThrowIfNull(isKnown);
        return MeetsPlacementWideRules(definition, position, isKnown) &&
            GetPlacementTiles(
                    definition,
                    position,
                    ignoredEntity: null,
                    ownerId: ownerId,
                    isKnown: isKnown,
                    ignoredMobileOwnerId: ownerId)
                .All(tile => tile.CanPlace);
    }

    /// <summary>Checks a visible construction site as though the owner's mobile units had left it.</summary>
    /// <param name="definition">The building to place.</param>
    /// <param name="position">The proposed construction position.</param>
    /// <param name="ownerId">The player whose units can be moved and whose structures provide range.</param>
    /// <param name="isKnown">Determines which entities the player may use for planning.</param>
    /// <returns>Whether all placement rules except occupancy by the owner's mobile units pass.</returns>
    internal bool CanPlaceAfterMovingOwnUnits(
        BuildingDefinition definition,
        FixedVector2 position,
        int ownerId,
        Func<GameEntity, bool> isKnown)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentOutOfRangeException.ThrowIfNegative(ownerId);
        ArgumentNullException.ThrowIfNull(isKnown);
        return CanPlanPlacement(definition, position, ownerId, isKnown) &&
            HasOwnedStructureWithinDistance(definition, position, ownerId,
                BuildingSystem.MaximumPlacementDistanceInTiles);
    }

    /// <summary>
    /// Determines whether static terrain and level oil sources permit a debug reservation.
    /// </summary>
    /// <param name="definition">The building definition.</param>
    /// <param name="position">The prospective world position.</param>
    /// <returns>Whether the immutable level features permit the reservation.</returns>
    internal bool CanPlanStaticPlacement(
        BuildingDefinition definition,
        FixedVector2 position)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return MeetsStaticPlacementWideRules(definition, position) &&
            GetPlacementTiles(
                    definition,
                    position,
                    ignoredEntity: null,
                    ownerId: null,
                    isKnown: entity => entity is OilPatch,
                    ignoredMobileOwnerId: null)
                .All(tile => tile.CanPlace);
    }

    /// <summary>
    /// Determines whether an oil extractor could be built if an oil source were added at its anchor.
    /// </summary>
    /// <param name="definition">An oil-extractor building definition.</param>
    /// <param name="position">The prospective oil-source and extractor anchor.</param>
    /// <returns>Whether bounds, terrain, and existing occupancy permit the extractor.</returns>
    internal bool CanPlaceOnProspectiveOil(
        BuildingDefinition definition,
        FixedVector2 position)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (!definition.RequiresOilPatch)
        {
            throw new ArgumentException(
                "The building definition must require an oil patch.",
                nameof(definition));
        }

        return TryGetFootprintBounds(definition, position, out Rectangle bounds) &&
            IsInsideMap(bounds) &&
            GetPlacementTiles(definition, position, ignoredEntity: null).All(tile => tile.CanPlace);
    }

    /// <summary>
    /// Determines whether map bounds and a required oil source permit placement independently of individual tiles.
    /// </summary>
    /// <param name="definition">The building definition.</param>
    /// <param name="position">The requested world position.</param>
    /// <returns>Whether every placement-wide rule is satisfied.</returns>
    internal bool MeetsPlacementWideRules(
        BuildingDefinition definition,
        FixedVector2 position) =>
        MeetsPlacementWideRules(definition, position, isKnown: null);

    /// <summary>
    /// Determines whether placement-wide rules hold for all entities or a legally known subset.
    /// </summary>
    /// <param name="definition">The building definition.</param>
    /// <param name="position">The requested world position.</param>
    /// <param name="isKnown">The optional entity-knowledge filter.</param>
    /// <returns>Whether bounds and a required known oil source permit placement.</returns>
    private bool MeetsPlacementWideRules(
        BuildingDefinition definition,
        FixedVector2 position,
        Func<GameEntity, bool>? isKnown)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (!TryGetFootprintBounds(definition, position, out Rectangle footprintBounds) ||
            !IsInsideMap(footprintBounds))
        {
            return false;
        }

        if (!TryGetTile(position, out int column, out int row))
        {
            return false;
        }

        bool hasOilPatch = _map.Entities
            .OfType<OilPatch>()
            .Any(oilPatch =>
                (isKnown is null || isKnown(oilPatch)) &&
                !oilPatch.IsOccupied &&
                OccupiesTile(oilPatch, column, row));
        if (definition.RequiresOilPatch)
        {
            return hasOilPatch;
        }

        return true;
    }

    /// <summary>
    /// Applies map bounds and level oil requirements without consulting mutable oil state.
    /// </summary>
    /// <param name="definition">The building definition.</param>
    /// <param name="position">The prospective world position.</param>
    /// <returns>Whether the static placement-wide rules hold.</returns>
    private bool MeetsStaticPlacementWideRules(
        BuildingDefinition definition,
        FixedVector2 position)
    {
        if (!TryGetFootprintBounds(definition, position, out Rectangle footprintBounds) ||
            !IsInsideMap(footprintBounds))
        {
            return false;
        }

        if (!TryGetTile(position, out int column, out int row))
        {
            return false;
        }

        return !definition.RequiresOilPatch || _map.Entities
            .OfType<OilPatch>()
            .Any(oilPatch => OccupiesTile(oilPatch, column, row));
    }

    /// <summary>
    /// Evaluates terrain, entity occupancy, and oil-patch distance for every footprint cell.
    /// </summary>
    /// <param name="definition">The building definition containing the footprint mask.</param>
    /// <param name="position">The requested world position.</param>
    /// <param name="ignoredEntity">An entity replaced by the building, if any.</param>
    /// <param name="ownerId">The optional owner whose oil extractors permit defensive placement.</param>
    /// <returns>Row-major placement results for the complete footprint.</returns>
    internal IReadOnlyList<BuildingPlacementTile> GetPlacementTiles(
        BuildingDefinition definition,
        FixedVector2 position,
        GameEntity? ignoredEntity,
        int? ownerId = null) =>
        GetPlacementTiles(
            definition,
            position,
            ignoredEntity,
            ownerId,
            isKnown: null,
            ignoredMobileOwnerId: null);

    /// <summary>
    /// Evaluates placement tiles against all entities or a legally known subset.
    /// </summary>
    /// <param name="definition">The building definition containing the footprint mask.</param>
    /// <param name="position">The requested world position.</param>
    /// <param name="ignoredEntity">An entity replaced by the building, if any.</param>
    /// <param name="ownerId">The optional owner whose known oil extractors permit defensive placement.</param>
    /// <param name="isKnown">The optional entity-knowledge filter.</param>
    /// <param name="ignoredMobileOwnerId">The owner whose movable units do not block a plan.</param>
    /// <returns>Row-major placement results for the complete footprint.</returns>
    private IReadOnlyList<BuildingPlacementTile> GetPlacementTiles(
        BuildingDefinition definition,
        FixedVector2 position,
        GameEntity? ignoredEntity,
        int? ownerId,
        Func<GameEntity, bool>? isKnown,
        int? ignoredMobileOwnerId)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (!TryGetFootprintBounds(definition, position, out Rectangle bounds))
        {
            return [];
        }

        bool isDeployment = ignoredEntity is Vehicle;
        bool ignoresOilReservation = definition.RequiresOilPatch ||
            (definition.Family != BuildingFamily.Normal &&
                (isDeployment || HasOwnedOilExtractorWithinDistance(bounds, ownerId, isKnown)));

        var blockingBounds = new List<Rectangle>();
        var oilPatchBounds = new List<Rectangle>();
        foreach (GameEntity entity in _map.Entities)
        {
            if (isKnown is not null && !isKnown(entity))
            {
                continue;
            }

            bool isMovableByPlanner = ignoredMobileOwnerId == entity.OwnerId &&
                entity is MobileEntity;
            if (!ReferenceEquals(entity, ignoredEntity) &&
                !isMovableByPlanner &&
                BlocksBuildingPlacement(entity) &&
                TryGetEntityTileBounds(entity, out Rectangle entityBounds))
            {
                blockingBounds.Add(entityBounds);
            }

            if (!ignoresOilReservation && entity is OilPatch oilPatch)
            {
                oilPatchBounds.Add(GetOilExclusionBounds(oilPatch));
            }
        }

        BuildingFootprint footprint = definition.Footprint;
        var tiles = new List<BuildingPlacementTile>(footprint.TileCount);
        for (int relativeRow = 0; relativeRow < footprint.HeightInTiles; relativeRow++)
        {
            int row = bounds.Top + relativeRow;
            for (int relativeColumn = 0; relativeColumn < footprint.WidthInTiles; relativeColumn++)
            {
                int column = bounds.Left + relativeColumn;
                bool isInsideMap = (uint)column < (uint)_map.WidthInTiles &&
                    (uint)row < (uint)_map.HeightInTiles;
                bool isBuildable = isInsideMap &&
                    _map.Tiles[column, row].Terrain.AllowsBuilding(
                        footprint.IsOccupiedCell(relativeColumn, relativeRow));
                bool isUnoccupied = blockingBounds.All(
                    entityBounds => !entityBounds.Contains(column, row));
                // Deployment checks occupied mask cells; direct placement checks every cell.
                bool isOutsideOilExclusion =
                    (isDeployment && !footprint.IsOccupiedCell(relativeColumn, relativeRow)) ||
                    oilPatchBounds.All(oilBounds => !oilBounds.Contains(column, row));
                tiles.Add(new BuildingPlacementTile(
                    column,
                    row,
                    isBuildable,
                    isUnoccupied,
                    isOutsideOilExclusion));
            }
        }

        return tiles.AsReadOnly();
    }

    /// <summary>Checks whether a known operational oil extractor grants the defensive oil exception.</summary>
    /// <param name="candidateBounds">The prospective building's complete tile rectangle.</param>
    /// <param name="ownerId">The owner, or null when no ownership context is available.</param>
    /// <param name="isKnown">The optional entity-knowledge filter.</param>
    /// <returns>Whether an owned oil extractor lies within construction range.</returns>
    private bool HasOwnedOilExtractorWithinDistance(
        Rectangle candidateBounds,
        int? ownerId,
        Func<GameEntity, bool>? isKnown)
    {
        return ownerId.HasValue && _map.Entities.OfType<StructureEntity>().Any(structure =>
            structure.OwnerId == ownerId.Value &&
            structure.State == StructureState.Operational &&
            (isKnown is null || isKnown(structure)) &&
            BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? definition) &&
            definition.RequiresOilPatch &&
            TryGetEntityTileBounds(structure, out Rectangle bounds) &&
            BuildingSystem.IsWithinPlacementDistance(
                candidateBounds, bounds, BuildingSystem.MaximumPlacementDistanceInTiles));
    }

    /// <summary>
    /// Determines whether an entity blocks construction on its occupied tiles.
    /// </summary>
    /// <param name="entity">The entity to classify.</param>
    /// <returns>Whether the entity blocks building placement.</returns>
    private static bool BlocksBuildingPlacement(GameEntity entity) =>
        entity is StructureEntity or TechBunker or Vehicle or Infantry or
            Aircraft { IsAirborne: false };

    /// <summary>
    /// Determines whether a site is within the requested distance of an owned operational structure
    /// that opens construction range for the prospective building.
    /// </summary>
    /// <remarks>
    /// <see cref="BuildingSystem.ProvidesPlacementRange"/> decides which structures qualify: regular
    /// buildings for every building, oil extractors additionally for towers, walls, and barriers.
    /// </remarks>
    /// <param name="definition">The prospective building definition.</param>
    /// <param name="position">The requested world position.</param>
    /// <param name="ownerId">The owner whose structures provide construction range.</param>
    /// <param name="maximumDistanceInTiles">The inclusive distance in map tiles along each axis.</param>
    /// <returns>Whether a qualifying owned structure is close enough.</returns>
    internal bool HasOwnedStructureWithinDistance(
        BuildingDefinition definition,
        FixedVector2 position,
        int ownerId,
        int maximumDistanceInTiles)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentOutOfRangeException.ThrowIfNegative(ownerId);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumDistanceInTiles);
        if (!TryGetFootprintBounds(definition, position, out Rectangle candidateBounds))
        {
            return false;
        }

        return _map.Entities
            .OfType<StructureEntity>()
            .Where(structure => structure.OwnerId == ownerId &&
                structure.State == StructureState.Operational &&
                BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? source) &&
                BuildingSystem.ProvidesPlacementRange(definition, source))
            .Any(structure => TryGetEntityTileBounds(structure, out Rectangle structureBounds) &&
                BuildingSystem.IsWithinPlacementDistance(
                    candidateBounds,
                    structureBounds,
                    maximumDistanceInTiles));
    }

    /// <summary>
    /// Throws when the definition cannot occupy the requested position.
    /// </summary>
    /// <param name="definition">The building definition.</param>
    /// <param name="position">The requested world position.</param>
    /// <param name="ignoredEntity">An entity replaced by the building, if any.</param>
    /// <param name="ownerId">The optional owner whose oil extractors permit defensive placement.</param>
    internal void Validate(
        BuildingDefinition definition,
        FixedVector2 position,
        GameEntity? ignoredEntity,
        int? ownerId = null)
    {
        if (!CanPlace(definition, position, ignoredEntity, ownerId))
        {
            throw new InvalidOperationException(
                $"Building definition {definition.Id} cannot be placed at {position}.");
        }
    }

    /// <summary>
    /// Resolves a world position to a map tile.
    /// </summary>
    /// <param name="position">The world position.</param>
    /// <param name="column">Receives the tile column.</param>
    /// <param name="row">Receives the tile row.</param>
    /// <returns>Whether the position lies inside the map.</returns>
    internal bool TryGetTile(FixedVector2 position, out int column, out int row)
    {
        long tileWidthRaw = (long)MapTile.WidthInPixels * Fixed64.OneRaw;
        long tileHeightRaw = (long)MapTile.HeightInPixels * Fixed64.OneRaw;
        if (position.X.RawValue < 0 || position.Y.RawValue < 0)
        {
            column = -1;
            row = -1;
            return false;
        }

        column = (int)(position.X.RawValue / tileWidthRaw);
        row = (int)(position.Y.RawValue / tileHeightRaw);
        return (uint)column < (uint)_map.WidthInTiles && (uint)row < (uint)_map.HeightInTiles;
    }

    /// <summary>
    /// Resolves the complete tile rectangle of a building at one world position.
    /// </summary>
    /// <param name="definition">The building definition containing the footprint.</param>
    /// <param name="position">The building anchor position.</param>
    /// <param name="bounds">Receives the tile-coordinate rectangle.</param>
    /// <returns>Whether the anchor position lies inside the map.</returns>
    internal bool TryGetFootprintBounds(
        BuildingDefinition definition,
        FixedVector2 position,
        out Rectangle bounds)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (!TryGetTile(position, out int column, out int row))
        {
            bounds = Rectangle.Empty;
            return false;
        }

        bounds = definition.Footprint.GetTileBounds(column, row);
        return true;
    }

    /// <summary>
    /// Determines whether an entity occupies the specified tile.
    /// </summary>
    /// <param name="entity">The entity to inspect.</param>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <returns>Whether the entity occupies the tile.</returns>
    internal bool OccupiesTile(GameEntity entity, int column, int row) =>
        TryGetEntityTileBounds(entity, out Rectangle bounds) && bounds.Contains(column, row);

    /// <summary>
    /// Determines whether every tile of a rectangle lies inside the map.
    /// </summary>
    /// <param name="bounds">The rectangle in tile coordinates.</param>
    /// <returns>Whether the rectangle is completely inside the map.</returns>
    private bool IsInsideMap(Rectangle bounds) =>
        bounds.Left >= 0 &&
        bounds.Top >= 0 &&
        bounds.Right <= _map.WidthInTiles &&
        bounds.Bottom <= _map.HeightInTiles;

    /// <summary>
    /// Resolves the occupied rectangle of a structure, oil patch, or one-tile entity.
    /// </summary>
    /// <param name="entity">The entity whose occupied area is requested.</param>
    /// <param name="bounds">Receives the tile-coordinate rectangle.</param>
    /// <returns>Whether the entity anchor lies inside the map.</returns>
    private bool TryGetEntityTileBounds(GameEntity entity, out Rectangle bounds)
    {
        if (entity is StructureEntity structure &&
            BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? definition))
        {
            return TryGetFootprintBounds(definition, structure.Position, out bounds);
        }

        if (entity is OilPatch oilPatch)
        {
            bounds = oilPatch.GetFootprintBounds();
            return IsInsideMap(bounds);
        }

        if (!TryGetTile(entity.Position, out int column, out int row))
        {
            bounds = Rectangle.Empty;
            return false;
        }

        bounds = new Rectangle(column, row, 1, 1);
        return true;
    }

    /// <summary>Reserves building space around an oil deposit.</summary>
    /// <param name="oilPatch">The source whose anchor determines the reservation.</param>
    /// <returns>The nine-by-seven reservation clipped to the exclusive map limits.</returns>
    private Rectangle GetOilExclusionBounds(OilPatch oilPatch)
    {
        Point anchor = oilPatch.AnchorCell;
        int left = Math.Max(0, anchor.X - OilPatch.ConstructionExclusionHorizontalRadius);
        int top = Math.Max(0, anchor.Y - OilPatch.ConstructionExclusionVerticalRadius);
        int right = Math.Min(_map.WidthInTiles - 1,
            anchor.X + OilPatch.ConstructionExclusionHorizontalRadius + 1);
        int bottom = Math.Min(_map.HeightInTiles - 1,
            anchor.Y + OilPatch.ConstructionExclusionVerticalRadius + 1);
        return new Rectangle(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
    }

    /// <summary>
    /// Calculates the minimum tile-coordinate distance between two axis intervals.
    /// </summary>
    /// <param name="firstStart">The inclusive start of the first interval.</param>
    /// <param name="firstEnd">The exclusive end of the first interval.</param>
    /// <param name="secondStart">The inclusive start of the second interval.</param>
    /// <param name="secondEnd">The exclusive end of the second interval.</param>
    /// <returns>The minimum distance between tiles in both intervals.</returns>
    private static long GetAxisDistance(
        int firstStart,
        int firstEnd,
        int secondStart,
        int secondEnd) =>
        firstEnd <= secondStart
            ? secondStart - (long)firstEnd + 1
            : secondEnd <= firstStart
                ? firstStart - (long)secondEnd + 1
                : 0;
}
