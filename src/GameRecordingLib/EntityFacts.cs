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

using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameRecordingLib;

/// <summary>Extracts the recorded facts of map entities in one consistent way.</summary>
internal static class EntityFacts
{
    /// <summary>
    /// Gets whether an entity belongs to the recording: structures, units, oil sources, and technology bunkers.
    /// </summary>
    /// <remarks>
    /// Projectiles, effects, and wreckage are short-lived visuals and are left out. A bunker blocks its tile for
    /// ground units, so a review that rebuilds the map from the recording needs it.
    /// </remarks>
    /// <param name="entity">The entity to classify.</param>
    /// <returns>Whether the entity is recorded.</returns>
    internal static bool IsRecorded(GameEntity entity) =>
        entity is StructureEntity or MobileEntity or OilPatch or TechBunker;

    /// <summary>Gets the entity class name, for example <c>Building</c> or <c>Infantry</c>.</summary>
    /// <param name="entity">The entity.</param>
    /// <returns>The class name.</returns>
    internal static string Kind(GameEntity entity) => entity.GetType().Name;

    /// <summary>Gets the structure or unit definition of an entity.</summary>
    /// <param name="entity">The entity.</param>
    /// <returns>The definition identifier, or zero for entities without one.</returns>
    internal static int DefinitionId(GameEntity entity) => entity switch
    {
        StructureEntity structure => structure.DefinitionId,
        MobileEntity unit => unit.DefinitionId,
        _ => 0,
    };

    /// <summary>Gets the original display name of a definition.</summary>
    /// <param name="definitionId">The structure or unit definition.</param>
    /// <returns>The name, or <see langword="null"/> when the definition is not producible.</returns>
    internal static string? Name(int definitionId) =>
        ProductionDefinitionCatalog.TryGet(definitionId, out ProductionDefinition? definition)
            ? definition.DisplayName
            : null;

    /// <summary>Gets the tile an entity stands on.</summary>
    /// <remarks>
    /// A structure or an oil source covers the tile its position lies inside. A unit belongs to its nearest
    /// navigation cell: it stands on a tile corner, infantry on a sub-cell around one, and the game checks the
    /// terrain of the cell's tile and draws a unit of odd size on it. The tile containing the position would be the
    /// neighbor to the left or above for three of the four infantry sub-cells.
    /// </remarks>
    /// <param name="entity">The entity.</param>
    /// <returns>The tile coordinates.</returns>
    internal static Point Tile(GameEntity entity) => entity is MobileEntity
        ? AiGeometry.GetCell(entity.Position)
        : AiGeometry.GetTile(entity.Position);

    /// <summary>Gets the occupied tiles of a structure, an oil source, or a technology bunker.</summary>
    /// <param name="entity">The entity.</param>
    /// <returns>The tile rectangle, or <see langword="null"/> for units and unknown structures.</returns>
    internal static Rectangle? Footprint(GameEntity entity)
    {
        if (entity is OilPatch oilPatch)
        {
            return oilPatch.GetFootprintBounds();
        }

        if (entity is TechBunker)
        {
            return new Rectangle(Tile(entity), new Point(1, 1));
        }

        if (entity is not StructureEntity structure ||
            !BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? definition))
        {
            return null;
        }

        Point tile = Tile(structure);
        return definition.Footprint.GetTileBounds(tile.X, tile.Y);
    }

    /// <summary>Gets whether a recorded entity is an oil extractor building.</summary>
    /// <param name="kind">The entity class name.</param>
    /// <param name="definitionId">The definition.</param>
    /// <returns>Whether it is an extractor.</returns>
    internal static bool IsExtractor(string kind, int definitionId) =>
        kind == nameof(Building) &&
        BuildingDefinitionCatalog.TryGet(definitionId, out BuildingDefinition? definition) && definition.RequiresOilPatch;

    /// <summary>Gets whether a definition is a building that accepts oil deliveries.</summary>
    /// <param name="definitionId">The definition.</param>
    /// <returns>Whether it is a power station.</returns>
    internal static bool IsPowerStation(int definitionId) =>
        BuildingDefinitionCatalog.TryGet(definitionId, out BuildingDefinition? definition) && definition.AcceptsOilDeliveries;

    /// <summary>Gets the delivery facts of a tanker.</summary>
    /// <param name="tanker">A vehicle whose <see cref="Vehicle.IsTanker"/> is true.</param>
    /// <returns>The tanker sample.</returns>
    internal static Records.TankerSample Tanker(Vehicle tanker) =>
        new(tanker.Id, tanker.TankerState, tanker.TankContent, tanker.AutomaticOilExtractorId,
            tanker.AutomaticPowerStationId, tanker.TankerTargetEntityId, tanker.TankerControlMode, Tile(tanker));
}
