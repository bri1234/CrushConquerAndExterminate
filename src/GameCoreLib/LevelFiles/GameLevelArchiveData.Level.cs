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

using System.Text.Json;
using System.Text.Json.Serialization;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Map;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;
using static GameCoreLib.LevelFiles.CommonEntityArchiveCodec;

namespace GameCoreLib.LevelFiles;

/// <summary>
/// Converts between the runtime level model and the versioned JSON documents stored in a CCE archive.
/// </summary>
internal static partial class GameLevelArchiveData
{
    /// <summary>
    /// Gets the shared strict JSON settings used for both writing and reading CCE documents.
    /// </summary>
    internal static JsonSerializerOptions JsonOptions { get; } = CreateJsonOptions();

    /// <summary>
    /// Converts runtime level data into the version-independent document stored in <c>level.json</c>.
    /// </summary>
    /// <param name="level">The runtime level to convert.</param>
    /// <param name="tilesetTileCount">The number of valid tile identifiers in the associated tileset.</param>
    /// <returns>A serializable representation of the level.</returns>
    internal static LevelDocument CreateLevelDocument(GameLevel level, int tilesetTileCount)
    {
        ArgumentNullException.ThrowIfNull(level);

        GameMap map = level.Map;
        var tiles = new TileDocument[checked(map.WidthInTiles * map.HeightInTiles)];

        for (int row = 0; row < map.HeightInTiles; row++)
        {
            for (int column = 0; column < map.WidthInTiles; column++)
            {
                MapTile tile = map.Tiles[column, row];
                ValidateTerrainAttribute(tile.Terrain);
                ValidateTileId(tile.TerrainTileId, tilesetTileCount, "terrain");
                if (tile.OverlayTileId is int overlayTileId)
                {
                    ValidateTileId(overlayTileId, tilesetTileCount, "overlay");
                }

                tiles[column + row * map.WidthInTiles] = new TileDocument
                {
                    TerrainAttribute = tile.Terrain,
                    TerrainTileId = tile.TerrainTileId,
                    OverlayTileId = tile.OverlayTileId,
                };
            }
        }

        var startPositions = new StartPositionDocument[level.StartPositions.Count];
        for (int index = 0; index < startPositions.Length; index++)
        {
            StartPosition position = level.StartPositions[index];
            startPositions[index] = new StartPositionDocument
            {
                X = position.PosX,
                Y = position.PosY,
            };
        }

        var playerIds = new HashSet<int>();
        var players = new PlayerDocument[level.Players.Count];
        for (int index = 0; index < players.Length; index++)
        {
            GamePlayer player = level.Players[index]
                ?? throw new InvalidDataException("The level contains a null player.");

            if (!playerIds.Add(player.Id))
            {
                throw new InvalidDataException("Player identifiers must be unique.");
            }

            players[index] = new PlayerDocument
            {
                Id = player.Id,
                Faction = player.Faction,
                ColorIndex = player.ColorIndex,
                Resources = player.ProductionState?.Resources,
                EarnedResources = player.ProductionState?.EarnedResources,
                Kills = player.ProductionState?.Kills,
                Losses = player.ProductionState?.Losses,
                FriendlyFireKills = player.ProductionState?.FriendlyFireKills,
                CrushedLosses = player.ProductionState?.CrushedLosses,
                MaximumTechnologyLevel = player.ProductionState?.MaximumTechnologyLevel,
            };
        }

        var entityIds = new HashSet<Guid>();
        var entities = new EntityDocument[map.Entities.Count];
        bool includeOilState = level.Production is not null;
        for (int index = 0; index < entities.Length; index++)
        {
            GameEntity entity = map.Entities[index]
                ?? throw new InvalidDataException("The level contains a null entity.");

            if (entity.Id == Guid.Empty || !entityIds.Add(entity.Id))
            {
                throw new InvalidDataException("Entity identifiers must be non-empty and unique.");
            }

            if (!playerIds.Contains(entity.OwnerId))
            {
                throw new InvalidDataException(
                    $"Entity {entity.Id} references unknown player {entity.OwnerId}.");
            }

            entities[index] = CreateEntityDocument(entity, includeOilState);
        }

        ValidateEntityTargets(map.Entities, entityIds);
        WeaponsBuildingLevel.ValidateUnique(map);

        return new LevelDocument
        {
            WidthInTiles = map.WidthInTiles,
            HeightInTiles = map.HeightInTiles,
            Tiles = tiles,
            StartPositions = startPositions,
            Players = players,
            Entities = entities,
            ProductionStepAccumulator = level.Production?.ProductionStepAccumulator,
            ProductionOrders = level.Production?.Orders
                .Select(CreateProductionOrderDocument)
                .ToArray(),
            PrototypeDesigns = level.Production is null
                ? null
                : CreatePrototypeDesignDocuments(level.Production),
        };
    }

    /// <summary>
    /// Reconstructs and validates runtime level data from a deserialized CCE level document.
    /// </summary>
    /// <param name="document">The deserialized level document.</param>
    /// <param name="tilesetTileCount">The number of valid tile identifiers in the associated tileset.</param>
    /// <returns>The reconstructed game level.</returns>
    internal static GameLevel CreateGameLevel(LevelDocument document, int tilesetTileCount)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document.WidthInTiles <= 0 || document.HeightInTiles <= 0)
        {
            throw new InvalidDataException("The map dimensions must be positive.");
        }

        int expectedTileCount;
        try
        {
            expectedTileCount = checked(document.WidthInTiles * document.HeightInTiles);
        }
        catch (OverflowException exception)
        {
            throw new InvalidDataException("The map dimensions are too large.", exception);
        }

        if (document.Tiles is null || document.Tiles.Length != expectedTileCount)
        {
            throw new InvalidDataException(
                $"The level must contain exactly {expectedTileCount} map tiles.");
        }

        GameMap map;
        try
        {
            map = new GameMap(document.WidthInTiles, document.HeightInTiles);
        }
        catch (Exception exception) when (exception is ArgumentOutOfRangeException or OverflowException)
        {
            throw new InvalidDataException("The map dimensions are invalid.", exception);
        }

        for (int index = 0; index < document.Tiles.Length; index++)
        {
            TileDocument tile = document.Tiles[index]
                ?? throw new InvalidDataException($"Map tile {index} is null.");

            ValidateTerrainAttribute(tile.TerrainAttribute);
            ValidateTileId(tile.TerrainTileId, tilesetTileCount, "terrain");
            if (tile.OverlayTileId is int overlayTileId)
            {
                ValidateTileId(overlayTileId, tilesetTileCount, "overlay");
            }

            int column = index % document.WidthInTiles;
            int row = index / document.WidthInTiles;
            map.Tiles[column, row] = new MapTile
            {
                Terrain = tile.TerrainAttribute,
                TerrainTileId = tile.TerrainTileId,
                OverlayTileId = tile.OverlayTileId,
            };
        }

        var level = new GameLevel(map);
        if (document.StartPositions is null)
        {
            throw new InvalidDataException("The startPositions collection is missing.");
        }

        foreach (StartPositionDocument? position in document.StartPositions)
        {
            if (position is null)
            {
                throw new InvalidDataException("The level contains a null start position.");
            }

            level.AddStartPosition(new StartPosition
            {
                PosX = position.X,
                PosY = position.Y,
            });
        }

        if (document.Players is null)
        {
            throw new InvalidDataException("The players collection is missing.");
        }

        var playerIds = new HashSet<int>();
        foreach (PlayerDocument? playerDocument in document.Players)
        {
            if (playerDocument is null)
            {
                throw new InvalidDataException("The level contains a null player.");
            }

            if (playerDocument.Id is not int id ||
                playerDocument.Faction is not GameSpriteFaction faction ||
                playerDocument.ColorIndex is not int colorIndex)
            {
                throw new InvalidDataException("A player definition is incomplete.");
            }

            if (!playerIds.Add(id))
            {
                throw new InvalidDataException("Player identifiers must be unique.");
            }

            try
            {
                bool playable = faction is GameSpriteFaction.Remnants or
                    GameSpriteFaction.Ashborn or GameSpriteFaction.Mechanoids;
                if (playable &&
                    (playerDocument.Resources is not int resources ||
                     playerDocument.EarnedResources is not long ||
                     playerDocument.Kills is not int ||
                     playerDocument.Losses is not int ||
                     playerDocument.FriendlyFireKills is not int ||
                     playerDocument.CrushedLosses is not int ||
                     playerDocument.MaximumTechnologyLevel is not int maximumTechnologyLevel))
                {
                    throw new InvalidDataException("A playable player has incomplete production state.");
                }

                var player = new GamePlayer(
                    id,
                    faction,
                    colorIndex,
                    playerDocument.Resources ?? 0,
                    playerDocument.MaximumTechnologyLevel ?? UpgradeEffectResolver.MaximumUpgradeLevel);
                player.ProductionState?.Restore(playerDocument.Resources!.Value);
                player.ProductionState?.RestoreEarnedResources(playerDocument.EarnedResources!.Value);
                player.ProductionState?.RestoreCombatRecord(
                    playerDocument.Kills!.Value,
                    playerDocument.Losses!.Value,
                    playerDocument.FriendlyFireKills!.Value,
                    playerDocument.CrushedLosses!.Value);
                level.AddPlayer(player);
            }
            catch (ArgumentOutOfRangeException exception)
            {
                throw new InvalidDataException("A player definition is invalid.", exception);
            }
        }

        if (document.Entities is null)
        {
            throw new InvalidDataException("The entities collection is missing.");
        }

        var entityIds = new HashSet<Guid>();
        foreach (EntityDocument? entityDocument in document.Entities)
        {
            if (entityDocument is null)
            {
                throw new InvalidDataException("The level contains a null entity.");
            }

            if (entityDocument.Id == Guid.Empty || !entityIds.Add(entityDocument.Id))
            {
                throw new InvalidDataException("Entity identifiers must be non-empty and unique.");
            }

            if (!playerIds.Contains(entityDocument.OwnerId))
            {
                throw new InvalidDataException(
                    $"Entity {entityDocument.Id} references unknown player {entityDocument.OwnerId}.");
            }

        }

        bool restoreOilState = document.ProductionStepAccumulator is not null;
        foreach (EntityDocument entityDocument in document.Entities)
        {
            map.AddEntity(CreateEntity(entityDocument, restoreOilState));
        }

        ValidateEntityTargets(map.Entities, entityIds);
        WeaponsBuildingLevel.ValidateUnique(map);

        if ((document.ProductionStepAccumulator is null) != (document.ProductionOrders is null))
        {
            throw new InvalidDataException("The production runtime state is incomplete.");
        }

        if (document.ProductionStepAccumulator is int productionStepAccumulator &&
            document.ProductionOrders is ProductionOrderDocument[] productionOrders)
        {
            ProductionSystem production = level.EnableProduction();
            production.RestoreProductionStepAccumulator(productionStepAccumulator);
            foreach (ProductionOrderDocument orderDocument in productionOrders)
            {
                production.RestoreOrder(CreateProductionOrder(orderDocument));
            }

            RestorePrototypeDesigns(production, document.PrototypeDesigns ?? []);
        }
        else if (document.PrototypeDesigns is { Length: > 0 })
        {
            throw new InvalidDataException(
                "Prototype designs require persisted production runtime state.");
        }

        return level;
    }

    /// <summary>
    /// Converts every saved prototype design into its CCE document representation.
    /// </summary>
    /// <param name="production">The production system holding the design store.</param>
    /// <returns>The design documents ordered by factory and slot.</returns>
    private static PrototypeDesignDocument[] CreatePrototypeDesignDocuments(
        ProductionSystem production) =>
        production.PrototypeDesigns.Factories
            .SelectMany(
                factoryEntityId => production.PrototypeDesigns.GetDesigns(factoryEntityId),
                (factoryEntityId, design) => new PrototypeDesignDocument
                {
                    FactoryEntityId = factoryEntityId,
                    SlotIndex = design.SlotIndex,
                    ConfigurationWord = design.ConfigurationWord,
                })
            .ToArray();

    /// <summary>
    /// Restores and validates all saved prototype designs from CCE state.
    /// </summary>
    /// <param name="production">The production system receiving the designs.</param>
    /// <param name="documents">The persisted design documents.</param>
    private static void RestorePrototypeDesigns(
        ProductionSystem production,
        IReadOnlyList<PrototypeDesignDocument> documents)
    {
        foreach (PrototypeDesignDocument document in documents)
        {
            if (document.FactoryEntityId == Guid.Empty ||
                (uint)document.SlotIndex >= PrototypeDesignStore.SlotCount ||
                (uint)document.ConfigurationWord > ushort.MaxValue ||
                !PrototypeConfiguration.TryFromConfigurationWord(
                    (ushort)document.ConfigurationWord,
                    out PrototypeConfiguration configuration) ||
                !configuration.IsWithinLoadCapacity)
            {
                throw new InvalidDataException("A persisted prototype design is invalid.");
            }

            production.RestorePrototypeDesign(
                document.FactoryEntityId,
                document.SlotIndex,
                configuration);
        }
    }

    /// <summary>
    /// Converts one live production order into its CCE document representation.
    /// </summary>
    private static ProductionOrderDocument CreateProductionOrderDocument(ProductionOrder order) =>
        new()
        {
            Id = order.Id,
            PlayerId = order.PlayerId,
            ProducerEntityId = order.ProducerEntityId,
            Kind = order.Kind,
            DefinitionId = order.DefinitionId,
            PrototypeConfigurationWord = order.PrototypeConfigurationWord,
            TargetEntityId = order.TargetEntityId,
            TotalCost = order.TotalCost,
            RemainingCost = order.RemainingCost,
            RemainingCount = order.RemainingCount,
            CompletedCount = order.CompletedCount,
            ProgressAccumulator = order.ProgressAccumulator,
            BaseTickRate = order.BaseTickRate,
            IsPaused = order.IsPaused,
        };

    /// <summary>
    /// Reconstructs and validates one production order from CCE state.
    /// </summary>
    private static ProductionOrder CreateProductionOrder(ProductionOrderDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!Enum.IsDefined(document.Kind))
        {
            throw new InvalidDataException("A production order contains an invalid kind.");
        }

        try
        {
            return ProductionOrder.Restore(
                document.Id,
                document.PlayerId,
                document.ProducerEntityId,
                document.Kind,
                document.DefinitionId,
                document.TargetEntityId,
                document.TotalCost,
                document.RemainingCost,
                document.RemainingCount,
                document.CompletedCount,
                document.ProgressAccumulator,
                document.BaseTickRate,
                document.IsPaused,
                document.PrototypeConfigurationWord);
        }
        catch (Exception exception) when (
            exception is ArgumentException or ArgumentOutOfRangeException or InvalidOperationException)
        {
            throw new InvalidDataException("A persisted production order is invalid.", exception);
        }
    }

}
