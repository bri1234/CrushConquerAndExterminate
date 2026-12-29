/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Text.Json;
using System.Text.Json.Serialization;
using GameCoreLib.Buildings;
using GameCoreLib.Map;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;

namespace GameSpriteExportApp;

/// <summary>Writes the searchable index of exported sprites and their associated 3D model subjects.</summary>
internal static class SpriteExportIndex
{
    /// <summary>Writes one entry per exported faction and sprite, with portable relative file paths.</summary>
    /// <param name="data">The archive containing directional animation mappings.</param>
    /// <param name="exportedSprites">Only the sprites actually written by this export.</param>
    /// <param name="outputDirectory">The directory receiving index.json.</param>
    internal static void Write(
        GameSpriteArchiveData data,
        IReadOnlyList<(GameSpriteData Sprite, GameSpriteFaction Faction)> exportedSprites,
        string outputDirectory)
    {
        var index = new
        {
            SpriteCount = exportedSprites.Count,
            FrameCount = exportedSprites.Sum(item => item.Sprite.Animations.Sum(animation => animation.Frames.Count)),
            ImageFormat = "RGBA PNG",
            PixelScale = 1,
            MapTileSizeInPixels = new { Width = MapTile.WidthInPixels, Height = MapTile.HeightInPixels },
            DirectionOrder = "Clockwise from north",
            Alignment = "Original frame sizes; align using OriginX and OriginY in each metadata.json.",
            Sprites = exportedSprites.Select(item => CreateEntry(data, item.Sprite, item.Faction)),
        };
        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() },
        };
        File.WriteAllText(Path.Combine(outputDirectory, "index.json"), JsonSerializer.Serialize(index, options));
    }

    /// <summary>Combines human-readable identity with animation summaries and metadata references.</summary>
    private static object CreateEntry(GameSpriteArchiveData data, GameSpriteData sprite, GameSpriteFaction faction)
    {
        IReadOnlyList<SpriteModelDescription> models = GetModels(sprite.Id);
        GameSpriteFrame[] frames = sprite.Animations.SelectMany(animation => animation.Frames).ToArray();
        string directory = $"{faction}/sprite-{sprite.Id:D3}";
        GameSpriteDirectionalAnimationLayer[] layers = data.DirectionalAnimationSets
            .SelectMany(set => set.Secondary is null ? new[] { set.Primary } : new[] { set.Primary, set.Secondary })
            .Concat(data.PrototypeAnimationSets.Select(set => set.Layer))
            .Where(layer => layer.SpriteId == sprite.Id)
            .ToArray();
        int[] directionCounts = layers.SelectMany(layer => layer.Banks).Select(bank => bank.DirectionCount)
            .Concat(sprite.DirectionTables.Select(table => table.AnimationIndicesByDirection.Count))
            .Distinct().Order().ToArray();

        return new
        {
            SpriteId = sprite.Id,
            Name = models.Count > 0
                ? string.Join(" / ", models.Select(model => model.Name).Distinct())
                : string.IsNullOrWhiteSpace(sprite.Name) ? $"Sprite {sprite.Id}" : sprite.Name,
            SourceName = sprite.Name,
            Type = models.Count > 0 ? models[0].Type : sprite.Category.ToString(),
            SpriteCategory = sprite.Category,
            Faction = faction,
            SharedBetweenFactions = sprite.Faction == GameSpriteFaction.None,
            PlayerColor = UnitSpriteExporter.GetPlayerColor(faction),
            PlayerColorName = faction switch
            {
                GameSpriteFaction.Ashborn => "Red",
                GameSpriteFaction.Remnants => "Blue",
                _ => "Yellow",
            },
            Directory = directory,
            MetadataFile = $"{directory}/metadata.json",
            AnimationCount = sprite.Animations.Count,
            FrameCount = frames.Length,
            MaximumFrameWidth = frames.Length > 0 ? frames.Max(frame => frame.SourceRectangle.Width) : 0,
            MaximumFrameHeight = frames.Length > 0 ? frames.Max(frame => frame.SourceRectangle.Height) : 0,
            DirectionCounts = directionCounts,
            Models = models,
        };
    }

    /// <summary>Resolves every entity or prototype module represented by a body or component sprite.</summary>
    /// <param name="spriteId">The sprite whose model associations are requested.</param>
    /// <returns>Known names, precise types, component roles, and modeling hints.</returns>
    internal static IReadOnlyList<SpriteModelDescription> GetModels(int spriteId)
    {
        var models = new List<SpriteModelDescription>();
        foreach (UnitDefinition unit in UnitDefinitionCatalog.All.Concat(UnitDefinitionCatalog.BunkerUnits))
        {
            if (unit.SpriteId != spriteId && unit.SecondarySpriteId != spriteId)
            {
                continue;
            }

            ProductionDefinitionCatalog.TryGet(unit.DefinitionId, out ProductionDefinition? product);
            models.Add(new SpriteModelDescription(
                unit.DefinitionId, null,
                product?.DisplayName ?? GetBunkerUnitName(unit.DefinitionId),
                product?.Kind == ProductionProductKind.Prototype ? "PrototypeChassis" : unit.Kind.ToString(),
                unit.SpriteId == spriteId ? "Primary" : "Secondary",
                unit.SpriteId, unit.SecondarySpriteId, unit.SecondarySpriteBehindPrimary,
                new
                {
                    unit.MovementType,
                    unit.Footprint,
                    unit.TransportCapacity,
                    TechnologyBunkerUnit = product is null,
                }));
        }

        foreach (BuildingDefinition building in BuildingDefinitionCatalog.All)
        {
            if (building.SpriteId != spriteId && building.SecondarySpriteId != spriteId)
            {
                continue;
            }

            models.Add(new SpriteModelDescription(
                building.Id, null, GetBuildingName(building.Id),
                building.Family switch
                {
                    BuildingFamily.Tower => "DefenseTower",
                    BuildingFamily.Wall => "Wall",
                    BuildingFamily.Barrier => "Barrier",
                    _ => "Building",
                },
                building.SpriteId == spriteId ? "Primary" : "Secondary",
                building.SpriteId, building.SecondarySpriteId, false,
                new
                {
                    Footprint = new
                    {
                        building.Footprint.WidthInTiles,
                        building.Footprint.HeightInTiles,
                        building.Footprint.XOffsetInTiles,
                        building.Footprint.YOffsetInTiles,
                        building.Footprint.OccupancyMask,
                    },
                    building.ConstructionAnimationIndices,
                    building.OperationalBaseAnimationIndex,
                    building.OperationalOverlayAnimationIndex,
                    building.DamageAnimationIndices,
                    building.ActiveAnimationIndex,
                    building.HealthyDirectionTableIndex,
                    building.DamagedDirectionTableIndex,
                    building.SecondaryOperationalDirectionTableIndex,
                    building.SecondaryFiringDirectionTableIndex,
                    building.SpecialAnimationIndices,
                    building.DeploymentVehicleDefinitionId,
                    building.DeploymentVehicleSpriteId,
                    building.TransformationAnimation,
                }));
        }

        foreach (PrototypeWeaponDefinition module in PrototypeWeaponCatalog.All)
        {
            if (module.SpriteId == spriteId)
            {
                models.Add(new SpriteModelDescription(
                    null, module.WeaponIndex, PrototypeModuleCatalog.Get(module.WeaponIndex).Name,
                    "PrototypeModule", "Module", spriteId, null, false,
                    new { module.Role, module.TransportCapacity }));
            }
        }

        return models;
    }

    /// <summary>Resolves building names, including oil extractors deployed from mobile units.</summary>
    private static string GetBuildingName(int definitionId)
    {
        if (ProductionDefinitionCatalog.TryGet(definitionId, out ProductionDefinition? product))
        {
            return product.DisplayName;
        }

        return definitionId switch
        {
            87 => "Drill Rig",
            88 => "Derrick",
            89 => "Oilbot",
            _ => $"Building {definitionId}",
        };
    }

    /// <summary>Names the six shared bunker rewards, which have no production display-name entry.</summary>
    private static string GetBunkerUnitName(int definitionId) => definitionId switch
    {
        147 => "Orion X",
        148 => "Colossus",
        149 => "Mechanoid",
        150 => "Guard Droid",
        154 => "Plasma Tank",
        155 => "Sky Ferry",
        _ => $"Unit {definitionId}",
    };
}
