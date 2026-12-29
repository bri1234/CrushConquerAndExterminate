/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Helper;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using GameMapGenerationLib.Conversion;
using GameMapGenerationLib.Placement;
using GameMapGenerationLib.Terrain;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameMapGenerationLib.Tests;

/// <summary>Verifies conversion of singleplayer terrain into multiplayer-map bases.</summary>
/// <remarks>
/// Most tests use an 80 by 80 map divided into a three by three chamber grid, so that every
/// chamber forms one terrain region.
/// </remarks>
public sealed class SingleplayerMultiplayerMapConverterTests
{
    private const int ChamberMapSize = 80;
    private const int ChamberWallThickness = 2;
    private const int ChamberGapWidth = 4;

    /// <summary>
    /// Rejects terrain whose width or height is below seventy tiles.
    /// </summary>
    [Fact]
    public void MapBelowMinimumDimensionIsRejected()
    {
        ImportedGameLevelData source = CreateSource(69, 70);

        bool converted = SingleplayerMultiplayerMapConverter.TryConvert(
            source,
            "small",
            out ImportedGameLevelData? result,
            out string reason);

        Assert.False(converted);
        Assert.Null(result);
        Assert.Contains("70x70", reason);
    }

    /// <summary>
    /// Retains terrain, oil, and neutral tech bunkers while removing mission structures.
    /// </summary>
    [Fact]
    public void ConversionKeepsOnlyMultiplayerBasisEntities()
    {
        (ImportedGameLevelData source, IReadOnlyList<Rectangle> chambers) = CreateChamberSource();
        foreach (Rectangle chamber in chambers)
        {
            AddSourceOil(source, chamber);
        }

        source.Level.Map.AddEntity(new TechBunker(
            ToWorldPosition(chambers[4].Center),
            ownerId: 4,
            spriteId: 155));
        source.Level.Map.AddEntity(StructureFactory.Create(
            BuildingDefinitionCatalog.Get(72),
            BuildingDefinitionCatalog.Get(72).Footprint.GetAnchorPosition(30, 30),
            ownerId: 2));
        source.Level.Map.AddEntity(UnitFactory.Create(
            UnitDefinitionCatalog.Get(42),
            ToWorldPosition(new Point(20, 20)),
            ownerId: 2,
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            armorUpgradeLevel: 0));
        source.Level.AddPlayer(new GamePlayer(2, GameSpriteFaction.Ashborn, colorIndex: 1));

        bool success = SingleplayerMultiplayerMapConverter.TryConvert(
            source,
            "surv_01",
            out ImportedGameLevelData? converted,
            out string reason);

        Assert.True(success, reason);
        Assert.NotNull(converted);
        Assert.Equal(ChamberMapSize, converted.Level.Map.WidthInTiles);
        Assert.Equal(source.TilesetWidth, converted.TilesetWidth);
        Assert.Equal(source.TilesetHeight, converted.TilesetHeight);
        Assert.Equal(source.TilesetRgba.ToArray(), converted.TilesetRgba.ToArray());
        Assert.Equal(source.Level.Map.Tiles[26, 0], converted.Level.Map.Tiles[26, 0]);
        Assert.Equal(chambers.Count, converted.Level.Map.Entities.OfType<OilPatch>().Count());
        TechBunker bunker = Assert.Single(converted.Level.Map.Entities.OfType<TechBunker>());
        Assert.Equal(0, bunker.OwnerId);
        Assert.Empty(converted.Level.Map.Entities.OfType<StructureEntity>());
        Assert.Empty(converted.Level.Map.Entities.OfType<MobileEntity>());
        GamePlayer neutral = Assert.Single(converted.Level.Players);
        Assert.Equal(0, neutral.Id);
        Assert.Equal(GameSpriteFaction.None, neutral.Faction);
        Assert.Equal(
            MultiplayerMapPlacementPlanner.RequiredPlayerCount,
            converted.Level.StartPositions.Count);
    }

    /// <summary>
    /// Adds one oil source to every region that has none near its center.
    /// </summary>
    [Fact]
    public void EveryRegionReceivesOil()
    {
        (ImportedGameLevelData source, IReadOnlyList<Rectangle> chambers) =
            CreatePartlySuppliedChamberSource();

        bool success = SingleplayerMultiplayerMapConverter.TryConvert(
            source,
            "mute_03",
            out ImportedGameLevelData? converted,
            out string reason);

        Assert.True(success, reason);
        Assert.NotNull(converted);
        Point[] oil = GetOilAnchors(converted);
        Assert.Equal(chambers.Count, oil.Length);
        Assert.All(chambers, chamber => Assert.Single(oil, anchor => chamber.Contains(anchor)));
        Assert.Equal(
            MultiplayerMapPlacementPlanner.RequiredPlayerCount,
            converted.Level.StartPositions.Count);
    }

    /// <summary>
    /// Produces stable starts and entity identifiers on repeated conversion.
    /// </summary>
    [Fact]
    public void ConversionIsDeterministic()
    {
        (ImportedGameLevelData source, _) = CreatePartlySuppliedChamberSource();

        Assert.True(SingleplayerMultiplayerMapConverter.TryConvert(
            source,
            "robo_16",
            out ImportedGameLevelData? first,
            out string firstReason), firstReason);
        Assert.True(SingleplayerMultiplayerMapConverter.TryConvert(
            source,
            "robo_16",
            out ImportedGameLevelData? second,
            out string secondReason), secondReason);

        Assert.Equal(first.Level.StartPositions, second.Level.StartPositions);
        Assert.Equal(
            first.Level.Map.Entities.Select(entity => entity.Id),
            second.Level.Map.Entities.Select(entity => entity.Id));
    }

    /// <summary>
    /// Produces the same layout when identical maps are converted concurrently.
    /// </summary>
    [Fact]
    public async Task ParallelConversionIsDeterministic()
    {
        (ImportedGameLevelData source, _) = CreatePartlySuppliedChamberSource();
        Task<(StartPosition[] Starts, Guid[] EntityIds)>[] tasks = Enumerable.Range(0, 4)
            .Select(_ => Task.Run(() =>
            {
                bool success = SingleplayerMultiplayerMapConverter.TryConvert(
                    source,
                    "parallel",
                    out ImportedGameLevelData? converted,
                    out string reason);
                Assert.True(success, reason);
                Assert.NotNull(converted);
                return (
                    converted.Level.StartPositions.ToArray(),
                    converted.Level.Map.Entities.Select(entity => entity.Id).ToArray());
            }))
            .ToArray();

        (StartPosition[] Starts, Guid[] EntityIds)[] results = await Task.WhenAll(tasks);
        foreach ((StartPosition[] starts, Guid[] entityIds) in results[1..])
        {
            Assert.Equal(results[0].Starts, starts);
            Assert.Equal(results[0].EntityIds, entityIds);
        }
    }

    /// <summary>
    /// Places every start in its own region, near that region's oil, and apart from other starts.
    /// </summary>
    [Fact]
    public void StartsMeetDistanceRules()
    {
        (ImportedGameLevelData source, IReadOnlyList<Rectangle> chambers) =
            CreatePartlySuppliedChamberSource();
        Assert.True(SingleplayerMultiplayerMapConverter.TryConvert(
            source,
            "surv_10",
            out ImportedGameLevelData? converted,
            out string reason), reason);

        Point[] starts = GetStartTiles(converted);
        Point[] oil = GetOilAnchors(converted);
        Assert.Equal(MultiplayerMapPlacementPlanner.RequiredPlayerCount, starts.Length);
        Assert.Equal(
            starts.Length,
            starts.Select(start => chambers.Single(chamber => chamber.Contains(start)))
                .Distinct()
                .Count());
        for (int first = 0; first < starts.Length; first++)
        {
            Assert.InRange(starts[first].X, 2, ChamberMapSize - 3);
            Assert.InRange(starts[first].Y, 2, ChamberMapSize - 3);
            Rectangle chamber = chambers.Single(candidate => candidate.Contains(starts[first]));
            Assert.Contains(oil, anchor =>
                chamber.Contains(anchor) && IsWithinOilDistance(starts[first], anchor));
            for (int second = first + 1; second < starts.Length; second++)
            {
                Assert.True(
                    SquaredDistance(starts[first], starts[second]) >=
                    Square(MultiplayerMapPlacementPlanner.MinimumStartSeparationInTiles));
            }
        }
    }

    /// <summary>
    /// Supports faction starting forces and headquarters deployment at every generated start.
    /// </summary>
    [Fact]
    public void GeneratedStartsSupportACompleteMatch()
    {
        (ImportedGameLevelData source, _) = CreatePartlySuppliedChamberSource();
        Assert.True(SingleplayerMultiplayerMapConverter.TryConvert(
            source,
            "match",
            out ImportedGameLevelData? converted,
            out string reason), reason);

        PlayerProductionState[] players = Enumerable.Range(1, 8)
            .Select(playerId => new PlayerProductionState(
                playerId,
                (GameSpriteFaction)((playerId - 1) % 3 + 1),
                resources: 5000))
            .ToArray();
        LockstepGameState state = LockstepGameState.CreateInitialState(players, randomSeed: 42);
        Dictionary<int, StartPosition> assignments = players
            .Select((player, index) => (player.PlayerId, converted.Level.StartPositions[index]))
            .ToDictionary(item => item.PlayerId, item => item.Item2);

        state.AttachGameplayMap(converted.Level.Map, assignments);

        var buildings = new BuildingSystem(state.Map);
        foreach (PlayerProductionState player in players)
        {
            Vehicle headquarters = state.Map.Entities.OfType<Vehicle>().Single(vehicle =>
                vehicle.OwnerId == player.PlayerId && vehicle.DefinitionId is >= 42 and <= 44);
            Assert.True(buildings.CanDeployHeadquarters(headquarters.Id, player.PlayerId));
        }

        state.ApplyTick(1, []);
        Assert.Equal(1, state.CurrentTick);
    }

    /// <summary>
    /// Rejects large terrain that forms no region at all.
    /// </summary>
    [Fact]
    public void LargeTerrainWithoutPlacementAreaIsRejected()
    {
        ImportedGameLevelData source = CreateSource(
            ChamberMapSize,
            ChamberMapSize,
            TerrainAttribute.Impassable);

        bool success = SingleplayerMultiplayerMapConverter.TryConvert(
            source,
            "blocked",
            out ImportedGameLevelData? converted,
            out string reason);

        Assert.False(success);
        Assert.Null(converted);
        Assert.Contains("only 0 of 8 starts could be placed", reason);
        Assert.Contains("regions: 0", reason);
    }

    /// <summary>
    /// Accepts regions that are completely separated from each other.
    /// </summary>
    [Fact]
    public void DisconnectedRegionsAreAccepted()
    {
        (ImportedGameLevelData source, IReadOnlyList<Rectangle> chambers) =
            CreateChamberSource(gapWidth: 0);
        foreach (Rectangle chamber in chambers)
        {
            AddSourceOil(source, chamber);
        }

        bool success = SingleplayerMultiplayerMapConverter.TryConvert(
            source,
            "disconnected",
            out ImportedGameLevelData? converted,
            out string reason);

        Assert.True(success, reason);
        Assert.NotNull(converted);
        Point[] starts = GetStartTiles(converted);
        Point[] oil = GetOilAnchors(converted);
        Assert.Equal(MultiplayerMapPlacementPlanner.RequiredPlayerCount, starts.Length);
        foreach (Point start in starts)
        {
            Rectangle chamber = chambers.Single(candidate => candidate.Contains(start));
            Assert.Contains(oil, anchor =>
                chamber.Contains(anchor) && IsWithinOilDistance(start, anchor));
        }
    }

    /// <summary>
    /// Rejects terrain with fewer regions than players.
    /// </summary>
    [Fact]
    public void FewerThanEightRegionsAreRejected()
    {
        (ImportedGameLevelData source, IReadOnlyList<Rectangle> chambers) =
            CreateChamberSource(columns: 2, rows: 2);
        foreach (Rectangle chamber in chambers)
        {
            AddSourceOil(source, chamber);
        }

        bool success = SingleplayerMultiplayerMapConverter.TryConvert(
            source,
            "four-regions",
            out ImportedGameLevelData? converted,
            out string reason);

        Assert.False(success);
        Assert.Null(converted);
        Assert.Contains("only 4 of 8 starts could be placed", reason);
        Assert.Contains("regions: 4", reason);
    }

    /// <summary>
    /// Skips a region that cannot host a start and places the start in a smaller region instead.
    /// </summary>
    [Fact]
    public void RegionWithoutValidStartIsSkipped()
    {
        (ImportedGameLevelData source, IReadOnlyList<Rectangle> chambers) = CreateChamberSource();

        // The first chamber is the largest, so it would otherwise receive the first start.
        TerrainShapes.Fill(source.Level.Map, chambers[0], TerrainAttribute.NoBuild);
        foreach (Rectangle chamber in chambers.Skip(1))
        {
            AddSourceOil(source, chamber);
        }

        bool success = SingleplayerMultiplayerMapConverter.TryConvert(
            source,
            "no-build",
            out ImportedGameLevelData? converted,
            out string reason);

        Assert.True(success, reason);
        Assert.NotNull(converted);
        Point[] starts = GetStartTiles(converted);
        Assert.Equal(MultiplayerMapPlacementPlanner.RequiredPlayerCount, starts.Length);
        Assert.DoesNotContain(starts, start => chambers[0].Contains(start));
    }

    /// <summary>
    /// Creates synthetic imported level data with uniform terrain and no entities.
    /// </summary>
    private static ImportedGameLevelData CreateSource(
        int width,
        int height,
        TerrainAttribute terrain = TerrainAttribute.Open)
    {
        var map = new GameMap(width, height);
        for (int row = 0; row < height; row++)
        {
            for (int column = 0; column < width; column++)
            {
                map.Tiles[column, row] = new MapTile
                {
                    Terrain = terrain,
                    TerrainTileId = 0,
                };
            }
        }

        return new ImportedGameLevelData(new GameLevel(map), 1, 1, [0, 0, 0, 255]);
    }

    /// <summary>
    /// Creates synthetic imported level data divided into a grid of chambers.
    /// </summary>
    /// <param name="columns">The number of chamber columns.</param>
    /// <param name="rows">The number of chamber rows.</param>
    /// <param name="gapWidth">The width of the passages between neighboring chambers.</param>
    /// <returns>The level data and its chamber areas in row-major order.</returns>
    private static (ImportedGameLevelData Source, IReadOnlyList<Rectangle> Chambers)
        CreateChamberSource(int columns = 3, int rows = 3, int gapWidth = ChamberGapWidth)
    {
        ImportedGameLevelData source = CreateSource(ChamberMapSize, ChamberMapSize);
        IReadOnlyList<Rectangle> chambers = TerrainShapes.AddChamberGrid(
            source.Level.Map,
            columns,
            rows,
            ChamberWallThickness,
            gapWidth);
        return (source, chambers);
    }

    /// <summary>
    /// Creates the three by three chamber grid with source oil in only three chambers.
    /// </summary>
    /// <returns>The level data and its chamber areas in row-major order.</returns>
    private static (ImportedGameLevelData Source, IReadOnlyList<Rectangle> Chambers)
        CreatePartlySuppliedChamberSource()
    {
        (ImportedGameLevelData source, IReadOnlyList<Rectangle> chambers) = CreateChamberSource();
        AddSourceOil(source, chambers[0]);
        AddSourceOil(source, chambers[4]);
        AddSourceOil(source, chambers[8]);
        return (source, chambers);
    }

    /// <summary>
    /// Adds one source oil patch five tiles below the top edge of a chamber, near its center.
    /// </summary>
    private static void AddSourceOil(ImportedGameLevelData source, Rectangle chamber) =>
        source.Level.Map.AddEntity(new OilPatch(
            ToWorldPosition(new Point(chamber.Center.X, chamber.Top + 5)),
            ownerId: 0,
            spriteId: 16));

    /// <summary>
    /// Gets the start positions of a converted level in tiles.
    /// </summary>
    private static Point[] GetStartTiles(ImportedGameLevelData level) => level.Level.StartPositions
        .Select(position => new Point(
            position.PosX / MapTile.WidthInPixels,
            position.PosY / MapTile.HeightInPixels))
        .ToArray();

    /// <summary>
    /// Gets the anchor cells of every oil patch of a converted level.
    /// </summary>
    private static Point[] GetOilAnchors(ImportedGameLevelData level) => level.Level.Map.Entities
        .OfType<OilPatch>()
        .Select(patch => patch.AnchorCell)
        .ToArray();

    /// <summary>
    /// Gets whether an oil patch lies within the start distance range the planner requires.
    /// </summary>
    private static bool IsWithinOilDistance(Point start, Point oil)
    {
        long distance = SquaredDistance(start, oil);
        return distance >= Square(MultiplayerMapPlacementPlanner.MinimumOilDistanceInTiles) &&
            distance <= Square(MultiplayerMapPlacementPlanner.MaximumOilDistanceInTiles);
    }

    /// <summary>
    /// Converts tile coordinates to world pixels.
    /// </summary>
    private static FixedVector2 ToWorldPosition(Point position) => FixedVector2.FromPixels(
        position.X * MapTile.WidthInPixels,
        position.Y * MapTile.HeightInPixels);

    /// <summary>
    /// Calculates squared Euclidean tile distance.
    /// </summary>
    private static long SquaredDistance(Point first, Point second) =>
        Square(first.X - second.X) + Square(first.Y - second.Y);

    /// <summary>
    /// Squares one integer without narrowing it.
    /// </summary>
    private static long Square(long value) => value * value;
}
