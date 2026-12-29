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
using GameCoreLib.Combat;
using GameCoreLib.Effects;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the impact craters a destroyed building leaves around it.
/// </summary>
public sealed class ImpactCraterPlacerTests
{
    /// <summary>
    /// The Ashborn warrior tent, whose footprint leaves the lower row of the block free.
    /// </summary>
    private const int BuildingDefinitionId = 76;

    /// <summary>The Remnants' outpost, whose footprint covers the whole block.</summary>
    private const int OutpostDefinitionId = 72;

    /// <summary>The tile the test building is anchored on.</summary>
    private static readonly Point BuildingTile = new(10, 10);

    /// <summary>A tile of the block that the warrior tent does not stand on.</summary>
    private static readonly Point FreeBlockTile = new(9, 11);

    /// <summary>
    /// Places craters only in the three by two block and never on the building's own tiles.
    /// </summary>
    [Fact]
    public void CratersStayInTheBlockAndOffTheBuilding()
    {
        GameMap map = CreateMap();
        StructureEntity building = AddBuilding(map, BuildingTile);
        bool[,] substance = GetSubstance(map, building);
        var placer = new ImpactCraterPlacer(map);

        for (int attempt = 0; attempt < 200; attempt++)
        {
            placer.PlaceAround(building);
        }

        GroundDecalEntity[] craters = GetCraters(map);
        Assert.NotEmpty(craters);
        foreach (GroundDecalEntity crater in craters)
        {
            Point tile = GetTile(crater);
            Assert.InRange(tile.X, BuildingTile.X - 1, BuildingTile.X + 1);
            Assert.InRange(tile.Y, BuildingTile.Y, BuildingTile.Y + 1);
            Assert.False(substance[tile.X, tile.Y], $"Tile {tile} is part of the building.");
            Assert.Equal(ImpactCraterPlacer.CraterSpriteId, crater.SpriteId);
            Assert.InRange(crater.AnimationIndex, 0, ImpactCraterPlacer.StageCount - 1);
            Assert.Equal(0, crater.OwnerId);
        }
    }

    /// <summary>
    /// Leaves no crater around a building that still covers every tile of the block.
    /// </summary>
    [Fact]
    public void ABuildingCoveringTheWholeBlockLeavesNoCrater()
    {
        GameMap map = CreateMap();
        StructureEntity outpost = AddBuilding(map, BuildingTile, OutpostDefinitionId);
        var placer = new ImpactCraterPlacer(map);

        for (int attempt = 0; attempt < 200; attempt++)
        {
            placer.PlaceAround(outpost);
        }

        Assert.Empty(GetCraters(map));
    }

    /// <summary>
    /// Keeps craters off statically impassable terrain and off the two-tile map border.
    /// </summary>
    [Fact]
    public void CratersAvoidImpassableTerrainAndTheMapBorder()
    {
        GameMap map = CreateMap();
        for (int row = 0; row < map.HeightInTiles; row++)
        {
            for (int column = 0; column < map.WidthInTiles; column++)
            {
                map.Tiles[column, row].Terrain = TerrainAttribute.CliffNorth;
            }
        }

        map.Tiles[FreeBlockTile.X, FreeBlockTile.Y].Terrain = TerrainAttribute.Open;
        StructureEntity building = AddBuilding(map, BuildingTile);
        StructureEntity borderBuilding = AddBuilding(map, new Point(1, 1));
        var placer = new ImpactCraterPlacer(map);

        for (int attempt = 0; attempt < 200; attempt++)
        {
            placer.PlaceAround(building);
            placer.PlaceAround(borderBuilding);
        }

        GroundDecalEntity crater = Assert.Single(GetCraters(map));
        Assert.Equal(FreeBlockTile, GetTile(crater));
    }

    /// <summary>
    /// Advances a crater that is hit again by one stage and wraps after the last one.
    /// </summary>
    [Fact]
    public void ARepeatedHitAdvancesTheStageAndWraps()
    {
        GameMap map = CreateMap();
        StructureEntity building = AddBuilding(map, BuildingTile);
        var placer = new ImpactCraterPlacer(map);

        var seenStages = new HashSet<int>();
        int? previousStage = null;
        Guid? craterId = null;
        for (int attempt = 0; attempt < 2000; attempt++)
        {
            placer.PlaceAround(building);
            GroundDecalEntity? crater = GetCraters(map)
                .SingleOrDefault(candidate => GetTile(candidate) == FreeBlockTile);
            if (crater is null)
            {
                continue;
            }

            craterId ??= crater.Id;
            Assert.Equal(craterId, crater.Id);
            if (previousStage is int previous && crater.AnimationIndex != previous)
            {
                Assert.Equal((previous + 1) % ImpactCraterPlacer.StageCount, crater.AnimationIndex);
            }

            previousStage = crater.AnimationIndex;
            seenStages.Add(crater.AnimationIndex);
        }

        Assert.Equal(ImpactCraterPlacer.StageCount, seenStages.Count);
    }

    /// <summary>
    /// Holds at most forty craters and replaces the oldest one by a new one.
    /// </summary>
    [Fact]
    public void AFullPoolReplacesTheOldestCrater()
    {
        GameMap map = CreateMap(widthInTiles: 96, heightInTiles: 96);
        var placer = new ImpactCraterPlacer(map);
        int highestSequence = -1;
        for (int row = 4; row < 92; row += 4)
        {
            for (int column = 4; column < 92; column += 6)
            {
                StructureEntity building = AddBuilding(map, new Point(column, row));
                placer.PlaceAround(building);
                GroundDecalEntity[] craters = GetCraters(map);
                Assert.True(craters.Length <= ImpactCraterPlacer.MaximumCraterCount);
                if (craters.Length > 0)
                {
                    highestSequence = craters.Max(crater => crater.CraterSequence!.Value);
                }
            }
        }

        int[] sequences = GetCraters(map)
            .Select(crater => crater.CraterSequence!.Value)
            .Order()
            .ToArray();
        Assert.True(highestSequence >= ImpactCraterPlacer.MaximumCraterCount, "The pool must overflow.");
        Assert.Equal(ImpactCraterPlacer.MaximumCraterCount, sequences.Length);
        Assert.Equal(
            Enumerable.Range(highestSequence - ImpactCraterPlacer.MaximumCraterCount + 1,
                ImpactCraterPlacer.MaximumCraterCount),
            sequences);
    }

    /// <summary>Lets an oil source under the destroyed building hold a crater.</summary>
    [Fact]
    public void AnOilSourceUnderTheBuildingMayHoldACrater()
    {
        GameMap map = CreateMap();
        StructureEntity building = AddBuilding(map, BuildingTile);
        bool[,] substance = GetSubstance(map, building);
        Point oilTile = GetBlock()
            .First(tile => substance[tile.X, tile.Y]);
        map.AddEntity(new OilPatch(
            FixedVector2.FromPixels(oilTile.X * MapTile.WidthInPixels, oilTile.Y * MapTile.HeightInPixels),
            0,
            16,
            new Guid(1, 2, 3, [4, 5, 6, 7, 8, 9, 10, 11])));
        var placer = new ImpactCraterPlacer(map);

        for (int attempt = 0; attempt < 200; attempt++)
        {
            placer.PlaceAround(building);
        }

        Assert.Contains(GetCraters(map), crater => GetTile(crater) == oilTile);
    }

    /// <summary>
    /// Leaves craters through the normal destruction of a building and keeps them in a snapshot.
    /// </summary>
    [Fact]
    public void DestroyedBuildingsLeaveCratersThatSurviveASnapshot()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 20261118);
        state.AttachGameplayMap(CreateMap(widthInTiles: 64, heightInTiles: 32));
        for (int column = 6; column < 60; column += 6)
        {
            StructureEntity building = AddBuilding(state.Map, new Point(column, 10));
            new DamageResolver(state.Map).Apply(building, building.HitPoints);
        }

        for (int tick = 1; tick <= 64; tick++)
        {
            state.ApplyTick(tick, []);
        }

        Assert.NotEmpty(GetCraters(state.Map));
        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
        Assert.Equal(
            GetCraters(state.Map).Select(crater => (crater.Id, crater.AnimationIndex, crater.CraterSequence)).Order(),
            GetCraters(restored.Map).Select(crater => (crater.Id, crater.AnimationIndex, crater.CraterSequence)).Order());
    }

    /// <summary>Creates a seeded open map.</summary>
    private static GameMap CreateMap(int widthInTiles = 32, int heightInTiles = 32)
    {
        var map = new GameMap(widthInTiles, heightInTiles);
        map.AssignRandomSeed(4711);
        return map;
    }

    /// <summary>Adds a building anchored on one tile.</summary>
    private static StructureEntity AddBuilding(
        GameMap map,
        Point tile,
        int definitionId = BuildingDefinitionId)
    {
        StructureEntity building = StructureFactory.Create(
            BuildingDefinitionCatalog.Get(definitionId),
            FixedVector2.FromPixels(tile.X * MapTile.WidthInPixels, tile.Y * MapTile.HeightInPixels),
            ownerId: 1);
        map.AddEntity(building);
        new EffectFactory(map).EnsureRandomStream(building);
        return building;
    }

    /// <summary>Gets the tiles the building stands on.</summary>
    private static bool[,] GetSubstance(GameMap map, StructureEntity building)
    {
        var substance = new bool[map.WidthInTiles, map.HeightInTiles];
        BuildingFootprint footprint = BuildingDefinitionCatalog.Get(building.DefinitionId).Footprint;
        Rectangle bounds = footprint.GetTileBounds(BuildingTile.X, BuildingTile.Y);
        for (int row = 0; row < bounds.Height; row++)
        {
            for (int column = 0; column < bounds.Width; column++)
            {
                substance[bounds.Left + column, bounds.Top + row] = footprint.IsOccupiedCell(column, row);
            }
        }

        return substance;
    }

    /// <summary>Gets the three by two block around the test building.</summary>
    private static IEnumerable<Point> GetBlock()
    {
        for (int column = BuildingTile.X - 1; column <= BuildingTile.X + 1; column++)
        {
            for (int row = BuildingTile.Y; row <= BuildingTile.Y + 1; row++)
            {
                yield return new Point(column, row);
            }
        }
    }

    /// <summary>Gets the craters of a map.</summary>
    private static GroundDecalEntity[] GetCraters(GameMap map) =>
        map.Entities
            .OfType<GroundDecalEntity>()
            .Where(decal => decal.CraterSequence is not null)
            .ToArray();

    /// <summary>Gets the tile a crater lies on.</summary>
    private static Point GetTile(GameEntity crater) =>
        new(
            (int)(crater.Position.X.RawValue / ((long)MapTile.WidthInPixels * Fixed64.OneRaw)),
            (int)(crater.Position.Y.RawValue / ((long)MapTile.HeightInPixels * Fixed64.OneRaw)));
}
