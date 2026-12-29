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

using GameApp.BuildingInteraction;
using GameApp.Multiplayer;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies the tile overlay used for building placement previews.
/// </summary>
public sealed class BuildingPlacementPreviewTests
{
    /// <summary>
    /// Covers the complete JSON-defined three-by-three barracks footprint around its anchor.
    /// </summary>
    [Fact]
    public void BarracksPreviewUsesEveryRequiredTile()
    {
        int tileWidth = MapTile.WidthInPixels;
        int tileHeight = MapTile.HeightInPixels;
        var map = new GameMap(10, 10);
        FixedVector2 position = FixedVector2.FromPixels(5 * tileWidth, 4 * tileHeight);
        BuildingPlacementEvaluation placement = new BuildingSystem(map).EvaluatePlacement(75, position);
        var preview = new BuildingPlacementPreview(
            DefinitionId: 75,
            OwnerId: 1,
            position,
            placement);

        IReadOnlyList<Rectangle> bounds = MultiplayerGameRenderer.GetPlacementTileBounds(
            preview,
            new Rectangle(tileWidth, 2 * tileHeight, 640, 480));

        Assert.Equal(9, bounds.Count);
        Assert.Equal(
            new Rectangle(3 * tileWidth, 2 * tileHeight, tileWidth, tileHeight),
            bounds[0]);
        Assert.Equal(
            new Rectangle(5 * tileWidth, 4 * tileHeight, tileWidth, tileHeight),
            bounds[^1]);
    }

    /// <summary>
    /// Colors only the footprint tile rejected by its terrain attribute as invalid.
    /// </summary>
    [Fact]
    public void TerrainFailureMarksOnlyAffectedPreviewTileInvalid()
    {
        var map = new GameMap(10, 10);
        map.Tiles[4, 5].Terrain = TerrainAttribute.NoBuild;
        FixedVector2 position = FixedVector2.FromPixels(
            4 * MapTile.WidthInPixels,
            4 * MapTile.HeightInPixels);
        BuildingPlacementEvaluation placement = new BuildingSystem(map).EvaluatePlacement(75, position);
        var preview = new BuildingPlacementPreview(75, 1, position, placement);

        IReadOnlyList<bool> validity = MultiplayerGameRenderer.GetPlacementTileValidity(preview);

        Assert.False(placement.CanPlace);
        Assert.True(placement.MeetsNonTerrainRules);
        Assert.Equal(8, validity.Count(value => value));
        Assert.False(validity[4]);
    }

    /// <summary>
    /// Colors only the footprint tile occupied by another building as invalid.
    /// </summary>
    [Fact]
    public void BuildingCollisionMarksOnlyAffectedPreviewTileInvalid()
    {
        var map = new GameMap(10, 10);
        FixedVector2 position = FixedVector2.FromPixels(
            4 * MapTile.WidthInPixels,
            4 * MapTile.HeightInPixels);
        BuildingDefinition wallDefinition = BuildingDefinitionCatalog.Get(115);
        map.AddEntity(new Fence(
            FixedVector2.FromPixels(
                4 * MapTile.WidthInPixels,
                5 * MapTile.HeightInPixels),
            wallDefinition.MaximumHitPoints,
            1,
            wallDefinition.Id,
            wallDefinition.SpriteId,
            FenceKind.Barricade));
        BuildingPlacementEvaluation placement = new BuildingSystem(map).EvaluatePlacement(75, position);
        var preview = new BuildingPlacementPreview(75, 1, position, placement);

        IReadOnlyList<bool> validity = MultiplayerGameRenderer.GetPlacementTileValidity(preview);

        Assert.False(placement.MeetsNonTerrainRules);
        Assert.True(placement.MeetsPlacementWideRules);
        Assert.Equal(8, validity.Count(value => value));
        Assert.False(validity[4]);
    }

    /// <summary>
    /// Colors only the footprint tile occupied by a mobile unit as invalid.
    /// </summary>
    [Fact]
    public void MobileUnitCollisionMarksOnlyAffectedPreviewTileInvalid()
    {
        var map = new GameMap(10, 10);
        FixedVector2 position = FixedVector2.FromPixels(
            4 * MapTile.WidthInPixels,
            4 * MapTile.HeightInPixels);
        map.AddEntity(new Vehicle(
            FixedVector2.FromPixels(
                5 * MapTile.WidthInPixels,
                6 * MapTile.HeightInPixels),
            1000,
            1,
            42,
            237));
        BuildingPlacementEvaluation placement = new BuildingSystem(map).EvaluatePlacement(75, position);
        var preview = new BuildingPlacementPreview(75, 1, position, placement);

        IReadOnlyList<bool> validity = MultiplayerGameRenderer.GetPlacementTileValidity(preview);

        Assert.False(placement.MeetsNonTerrainRules);
        Assert.True(placement.MeetsPlacementWideRules);
        Assert.Equal(8, validity.Count(value => value));
        Assert.False(validity[8]);
    }

    /// <summary>Colors every footprint cell inside the oil reservation as invalid, including clear mask bits.</summary>
    [Fact]
    public void OriginalOilPatchExclusionMarksEveryOverlappingPreviewTileInvalid()
    {
        var map = new GameMap(15, 15);
        FixedVector2 position = FixedVector2.FromPixels(
            4 * MapTile.WidthInPixels,
            4 * MapTile.HeightInPixels);
        map.AddEntity(new OilPatch(
            FixedVector2.FromPixels(
                9 * MapTile.WidthInPixels,
                5 * MapTile.HeightInPixels),
            ownerId: 0,
            spriteId: 16));
        map.AddEntity(StructureFactory.Create(
            BuildingDefinitionCatalog.Get(75), FixedVector2.FromPixels(4 * 32, 32), ownerId: 1));
        var system = new BuildingSystem(map);
        BuildingPlacementEvaluation placement = system.EvaluatePlacement(75, position, ownerId: 1);
        var preview = new BuildingPlacementPreview(75, 1, position, placement);

        IReadOnlyList<bool> validity = MultiplayerGameRenderer.GetPlacementTileValidity(preview);

        Assert.Equal(3, placement.Tiles.Count(tile => !tile.IsOutsideOilExclusion));
        Assert.False(placement.MeetsNonTerrainRules);
        Assert.True(placement.MeetsPlacementWideRules);
        Assert.Equal(6, validity.Count(value => value));
        Assert.False(validity[2]);
        Assert.False(validity[5]);
        Assert.False(validity[8]);
        Assert.False(system.CanPlace(75, position, ownerId: 1));
        Assert.Equal(placement.CanPlace, validity.All(value => value));
    }

    /// <summary>Uses the same extractor exception for red preview fields and the actual construction request.</summary>
    [Theory]
    [InlineData(103, false)]
    [InlineData(103, true)]
    [InlineData(115, false)]
    [InlineData(115, true)]
    [InlineData(118, false)]
    [InlineData(118, true)]
    public void DefensivePreviewMatchesConstruction(int definitionId, bool hasExtractor)
    {
        var map = new GameMap(30, 30);
        map.AddEntity(new OilPatch(FixedVector2.FromPixels(320, 320), 0, 16));
        map.AddEntity(StructureFactory.Create(
            BuildingDefinitionCatalog.Get(75), FixedVector2.FromPixels(18 * 32, 9 * 32), 1));
        if (hasExtractor)
        {
            StructureEntity extractor = StructureFactory.Create(
                BuildingDefinitionCatalog.Get(87), FixedVector2.FromPixels(320, 320), 1);
            map.AddEntity(extractor);
            Assert.Single(map.Entities.OfType<OilPatch>()).Occupy(extractor.Id);
        }

        FixedVector2 position = FixedVector2.FromPixels(14 * 32, 10 * 32);
        var system = new BuildingSystem(map);
        BuildingPlacementEvaluation placement = system.EvaluatePlacement(definitionId, position, ownerId: 1);
        var preview = new BuildingPlacementPreview(definitionId, 1, position, placement);
        IReadOnlyList<bool> validity = MultiplayerGameRenderer.GetPlacementTileValidity(preview);

        Assert.True(placement.MeetsPlacementWideRules);
        Assert.Equal(hasExtractor, validity.All(value => value));
        Assert.Equal(system.CanPlace(definitionId, position, ownerId: 1), validity.All(value => value));
        Assert.All(validity, value => Assert.Equal(hasExtractor, value));
    }

    /// <summary>
    /// Colors the complete footprint invalid when a placement-wide construction-range rule fails.
    /// </summary>
    [Fact]
    public void PlacementWideFailureMarksCompletePreviewInvalid()
    {
        var map = new GameMap(10, 10);
        FixedVector2 position = FixedVector2.FromPixels(
            4 * MapTile.WidthInPixels,
            4 * MapTile.HeightInPixels);
        BuildingPlacementEvaluation placement = new BuildingSystem(map).EvaluatePlacement(
            75,
            position,
            ownerId: 1);
        var preview = new BuildingPlacementPreview(75, 1, position, placement);

        IReadOnlyList<bool> validity = MultiplayerGameRenderer.GetPlacementTileValidity(preview);

        Assert.False(placement.MeetsPlacementWideRules);
        Assert.All(validity, Assert.False);
    }
}
