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
using GameCoreLib.Numerics;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;

namespace GameApp.GameScreen;

/// <summary>
/// Finds selectable units and structures below a world-space pointer position.
/// </summary>
internal static class EntitySelectionHitTester
{
    private const int UnitSelectionSize = MapTile.WidthInPixels;

    /// <summary>
    /// Finds the selectable entity drawn on top at the requested world position.
    /// </summary>
    /// <param name="entities">The entities to inspect.</param>
    /// <param name="worldPosition">The pointer position in world pixels.</param>
    /// <returns>The topmost selectable entity, or <see langword="null"/>.</returns>
    internal static GameEntity? FindTopmost(
        IReadOnlyList<GameEntity> entities,
        Point worldPosition)
    {
        ArgumentNullException.ThrowIfNull(entities);

        GameEntity? topmost = null;
        foreach (GameEntity entity in entities)
        {
            if (!IsSelectable(entity) || !GetPointerBounds(entity).Contains(worldPosition))
            {
                continue;
            }

            if (topmost is null || CompareDrawOrder(entity, topmost) >= 0)
            {
                topmost = entity;
            }
        }

        return topmost;
    }

    /// <summary>Prefer a direct footprint hit, then allow the visible upper floors in upgrade mode.</summary>
    internal static GameEntity? FindUpgradeTarget(IReadOnlyList<GameEntity> entities, Point position)
    {
        GameEntity? best = null;
        bool directHit = false;
        foreach (GameEntity entity in entities)
        {
            if (entity is not (StructureEntity or TechBunker))
            {
                continue;
            }

            bool direct = GetPointerBounds(entity).Contains(position);
            if (!direct && (directHit || !GetWorldBounds(entity).Contains(position)))
            {
                continue;
            }

            if (best is null || direct != directHit || CompareDrawOrder(entity, best) >= 0)
            {
                best = entity;
                directHit = direct;
            }
        }

        return best;
    }

    /// <summary>
    /// Compares selection layers, vertical positions, and identifiers in drawing order.
    /// </summary>
    private static int CompareDrawOrder(GameEntity first, GameEntity second) =>
        (first is Aircraft ? 1 : 0, first.Position.Y, first.Id).CompareTo(
            (second is Aircraft ? 1 : 0, second.Position.Y, second.Id));

    /// <summary>
    /// Finds every selectable entity whose logical bounds intersect a world-space rectangle.
    /// </summary>
    /// <param name="entities">The entities to inspect.</param>
    /// <param name="worldBounds">The positive-size selection rectangle in world pixels.</param>
    /// <returns>The intersecting selectable entities in their order.</returns>
    internal static IReadOnlyList<GameEntity> FindIntersecting(
        IReadOnlyList<GameEntity> entities,
        Rectangle worldBounds)
    {
        ArgumentNullException.ThrowIfNull(entities);
        if (worldBounds.Width <= 0 || worldBounds.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(worldBounds));
        }

        return entities
            .Where(IsSelectable)
            .Where(entity => GetPointerBounds(entity).Intersects(worldBounds))
            .ToArray();
    }

    /// <summary>
    /// Gets the world-space area the pointer talks to for one entity.
    /// </summary>
    /// <param name="entity">The selectable or actionable entity.</param>
    /// <returns>The area a click has to land in, in world pixels.</returns>
    /// <remarks>
    /// A building reserves as many tiles as its sprite is tall, but stands on the lower part of
    /// them only. Clicking is answered by the ground it stands on, so that the empty tiles a
    /// unit can walk through do not catch the pointer. Everything the player sees around a
    /// building — its selection marker and its bars — keeps using
    /// <see cref="GetWorldBounds(GameEntity)"/> and stays where it was.
    /// </remarks>
    internal static Rectangle GetPointerBounds(GameEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);

        if (entity is StructureEntity structure &&
            BuildingDefinitionCatalog.TryGet(
                structure.DefinitionId,
                out BuildingDefinition? definition))
        {
            return GetWorldBounds(definition.Footprint.GetOccupiedTileBounds(
                GetPixelCoordinate(structure.Position.X) / MapTile.WidthInPixels,
                GetPixelCoordinate(structure.Position.Y) / MapTile.HeightInPixels));
        }

        return GetWorldBounds(entity);
    }

    /// <summary>
    /// Gets the logical world-space bounds a selectable entity is drawn around.
    /// </summary>
    /// <param name="entity">The selectable or actionable entity.</param>
    /// <returns>The entity bounds in world pixels.</returns>
    internal static Rectangle GetWorldBounds(GameEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);

        if (entity is StructureEntity structure &&
            BuildingDefinitionCatalog.TryGet(
                structure.DefinitionId,
                out BuildingDefinition? definition))
        {
            int anchorColumn = GetPixelCoordinate(structure.Position.X) / MapTile.WidthInPixels;
            int anchorRow = GetPixelCoordinate(structure.Position.Y) / MapTile.HeightInPixels;
            Rectangle tileBounds = definition.Footprint.GetTileBounds(anchorColumn, anchorRow);
            return GetWorldBounds(tileBounds);
        }

        if (entity is OilPatch oilPatch)
        {
            return GetWorldBounds(oilPatch.GetFootprintBounds());
        }

        if (entity is MobileEntity mobileEntity)
        {
            FixedVector2 visualAnchor = MobileEntityVisualAnchorResolver.Resolve(mobileEntity);
            int centerX = GetPixelCoordinate(visualAnchor.X);
            int centerY = GetPixelCoordinate(visualAnchor.Y);

            int halfSize = UnitSelectionSize / 2;
            return new Rectangle(
                centerX - halfSize,
                centerY - halfSize,
                UnitSelectionSize,
                UnitSelectionSize);
        }

        if (entity is TechBunker)
        {
            int column = GetPixelCoordinate(entity.Position.X) / MapTile.WidthInPixels;
            int row = GetPixelCoordinate(entity.Position.Y) / MapTile.HeightInPixels;
            return new Rectangle(
                column * MapTile.WidthInPixels,
                row * MapTile.HeightInPixels,
                MapTile.WidthInPixels,
                MapTile.HeightInPixels);
        }

        throw new ArgumentException(
            "Only units, structures, and oil patches have pointer bounds.",
            nameof(entity));
    }

    /// <summary>
    /// Gets whether an entity participates in pointer selection.
    /// </summary>
    /// <param name="entity">The entity to inspect.</param>
    /// <returns>Whether the entity is a unit or structure.</returns>
    private static bool IsSelectable(GameEntity entity) =>
        entity is MobileEntity { IsLoaded: false } or StructureEntity or TechBunker;

    /// <summary>
    /// Converts a deterministic world coordinate to its containing whole pixel.
    /// </summary>
    /// <param name="coordinate">The fixed-point coordinate.</param>
    /// <returns>The whole pixel at or below the coordinate.</returns>
    private static int GetPixelCoordinate(Fixed64 coordinate) =>
        checked((int)(coordinate.RawValue >> Fixed64.FractionalBits));

    /// <summary>
    /// Converts tile-coordinate bounds to world-pixel bounds.
    /// </summary>
    /// <param name="tileBounds">The tile-coordinate rectangle.</param>
    /// <returns>The corresponding world-pixel rectangle.</returns>
    private static Rectangle GetWorldBounds(Rectangle tileBounds) => new(
        checked(tileBounds.X * MapTile.WidthInPixels),
        checked(tileBounds.Y * MapTile.HeightInPixels),
        checked(tileBounds.Width * MapTile.WidthInPixels),
        checked(tileBounds.Height * MapTile.HeightInPixels));
}
