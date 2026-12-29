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
using GameCoreLib.Enums;
using GameCoreLib.LevelFiles;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies regular building placement, lifecycle progression, and special-family behavior.
/// </summary>
public sealed class BuildingSystemTests
{
    /// <summary>Verifies terrain attributes used for placement.</summary>
    [Fact]
    public void TerrainAttributesUseOriginalBuildingRules()
    {
        TerrainAttribute[] solidBuildable =
        [
            TerrainAttribute.Open,
            TerrainAttribute.Road,
            .. Enum.GetValues<TerrainAttribute>().Where(attribute =>
                attribute is >= TerrainAttribute.DownhillSouth and <= TerrainAttribute.DownhillRoadSouthEast),
        ];
        TerrainAttribute[] reservedBuildable =
        [
            .. solidBuildable,
            TerrainAttribute.NoGo,
            TerrainAttribute.Impassable,
            TerrainAttribute.CliffSouth,
            TerrainAttribute.CliffNorth,
            TerrainAttribute.CliffWest,
            TerrainAttribute.CliffEast,
            TerrainAttribute.CliffNorthWest,
            TerrainAttribute.CliffNorthEast,
            TerrainAttribute.CliffSouthWest,
            TerrainAttribute.CliffSouthEast,
        ];

        foreach (TerrainAttribute attribute in Enum.GetValues<TerrainAttribute>())
        {
            Assert.Equal(solidBuildable.Contains(attribute), attribute.AllowsBuilding(isOccupiedCell: true));
            Assert.Equal(reservedBuildable.Contains(attribute), attribute.AllowsBuilding(isOccupiedCell: false));
        }
    }

    /// <summary>
    /// Verifies that NoGo terrain blocks occupied mask cells but not generic reserved cells.
    /// </summary>
    [Fact]
    public void TerrainRulesRespectBuildingOccupancyMask()
    {
        GameMap map = CreateMap();
        var system = new BuildingSystem(map);
        FixedVector2 position = TilePosition(4, 4);
        map.Tiles[3, 4].Terrain = TerrainAttribute.NoGo;

        Assert.False(system.CanPlace(75, position));

        map.Tiles[3, 4].Terrain = TerrainAttribute.Open;
        map.Tiles[5, 6].Terrain = TerrainAttribute.NoGo;
        Assert.True(system.CanPlace(75, position));

        map.Tiles[5, 6].Terrain = TerrainAttribute.NoBuild;
        Assert.False(system.CanPlace(75, position));
    }

    /// <summary>
    /// Verifies that direct construction is definitions-driven and obeys terrain and occupancy rules.
    /// </summary>
    [Fact]
    public void DirectConstructionValidatesDefinitionTerrainAndOccupancy()
    {
        GameMap map = CreateMap();
        map.Tiles[6, 4].Terrain = TerrainAttribute.NoBuild;
        var system = new BuildingSystem(map);
        FixedVector2 openPosition = TilePosition(2, 2);
        FixedVector2 blockedPosition = TilePosition(7, 4);

        Assert.True(system.CanPlace(75, openPosition));
        Assert.False(system.CanPlace(75, blockedPosition));
        Assert.False(system.CanPlace(999, openPosition));

        Guid id = new("00000000-0000-0000-0000-000000000075");
        StructureEntity structure = system.StartDirectConstruction(id, 75, openPosition, 1);

        Assert.IsType<Building>(structure);
        Assert.Equal(id, structure.Id);
        Assert.Equal(4000, structure.MaximumHitPoints);
        Assert.Equal(183, structure.SpriteId);
        Assert.Equal(StructureState.Constructing, structure.State);
        Assert.Equal(Fixed64.Zero, structure.ConstructionProgress);
        Assert.Equal(0, structure.HitPoints);
        Assert.False(system.CanPlace(76, openPosition));
        Assert.False(system.CanPlace(115, TilePosition(3, 4)));
        Assert.False(system.CanPlace(75, TilePosition(0, 2)));
        Assert.Throws<InvalidOperationException>(
            () => system.StartDirectConstruction(Guid.NewGuid(), 75, blockedPosition, 1));
        Assert.Throws<InvalidOperationException>(
            () => system.StartDirectConstruction(Guid.NewGuid(), 87, TilePosition(5, 7), 1));
    }

    /// <summary>
    /// Restricts production placement to five tiles from an operational building of the same owner.
    /// </summary>
    [Fact]
    public void ProductionPlacementRequiresOwnedBuildingWithinFiveTiles()
    {
        var map = new GameMap(15, 15);
        BuildingDefinition barracks = BuildingDefinitionCatalog.Get(75);

        // The barracks covers the columns 1 to 3 and the rows 2 to 4.
        map.AddEntity(StructureFactory.Create(barracks, TilePosition(2, 2), ownerId: 1));
        map.AddEntity(StructureFactory.Create(barracks, TilePosition(12, 11), ownerId: 2));
        var system = new BuildingSystem(map);

        Assert.True(system.CanPlace(115, TilePosition(8, 2), ownerId: 1));
        Assert.False(system.CanPlace(115, TilePosition(9, 2), ownerId: 1));
        Assert.True(system.CanPlace(115, TilePosition(2, 9), ownerId: 1));
        Assert.False(system.CanPlace(115, TilePosition(2, 10), ownerId: 1));
        Assert.True(system.CanPlace(115, TilePosition(8, 9), ownerId: 1));
        Assert.False(system.CanPlace(115, TilePosition(9, 9), ownerId: 1));
    }

    /// <summary>
    /// Excludes every non-operational structure lifecycle state from construction range.
    /// </summary>
    [Fact]
    public void ProductionPlacementRangeIgnoresNonOperationalStructures()
    {
        var map = new GameMap(15, 15);
        StructureEntity reference = StructureFactory.Create(
            BuildingDefinitionCatalog.Get(75),
            TilePosition(2, 2),
            ownerId: 1);
        map.AddEntity(reference);
        var system = new BuildingSystem(map);
        FixedVector2 placementPosition = TilePosition(8, 2);

        foreach (StructureState state in new[]
                 {
                     StructureState.Transforming,
                     StructureState.Constructing,
                     StructureState.Recycling,
                     StructureState.Destroying,
                 })
        {
            reference.State = state;
            Assert.False(system.CanPlace(115, placementPosition, ownerId: 1));
        }

        reference.State = StructureState.Operational;
        Assert.True(system.CanPlace(115, placementPosition, ownerId: 1));
    }

    /// <summary>
    /// Lets operational drillrigs of every faction open construction range for towers, walls, and
    /// barriers, but not for regular buildings.
    /// </summary>
    /// <param name="drillrigDefinitionId">The faction-specific drillrig definition.</param>
    [Theory]
    [InlineData(87)]
    [InlineData(88)]
    [InlineData(89)]
    public void DrillrigsOpenConstructionRangeOnlyForDefenses(int drillrigDefinitionId)
    {
        var map = new GameMap(15, 15);

        // Every drillrig covers the columns 3 to 5 and at least the rows 4 and 5.
        map.AddEntity(StructureFactory.Create(
            BuildingDefinitionCatalog.Get(drillrigDefinitionId),
            TilePosition(4, 4),
            ownerId: 1));
        var system = new BuildingSystem(map);

        Assert.True(system.CanPlace(103, TilePosition(11, 5), ownerId: 1));
        Assert.True(system.CanPlace(115, TilePosition(10, 5), ownerId: 1));
        Assert.True(system.CanPlace(118, TilePosition(10, 5), ownerId: 1));
        Assert.False(system.CanPlace(115, TilePosition(11, 5), ownerId: 1));
        Assert.False(system.CanPlace(75, TilePosition(10, 4), ownerId: 1));
    }

    /// <summary>
    /// Keeps towers, walls, and barriers from opening construction range for anything.
    /// </summary>
    /// <param name="definitionId">The tower, wall, or barrier definition.</param>
    [Theory]
    [InlineData(103)]
    [InlineData(115)]
    [InlineData(118)]
    public void DefensesDoNotOpenConstructionRange(int definitionId)
    {
        var map = new GameMap(15, 15);
        map.AddEntity(StructureFactory.Create(
            BuildingDefinitionCatalog.Get(definitionId),
            TilePosition(4, 4),
            ownerId: 1));
        var system = new BuildingSystem(map);

        Assert.False(system.CanPlace(115, TilePosition(7, 4), ownerId: 1));
        Assert.False(system.CanPlace(103, TilePosition(8, 5), ownerId: 1));
        Assert.False(system.CanPlace(75, TilePosition(9, 4), ownerId: 1));
    }

    /// <summary>
    /// Verifies deterministic direct-construction progress and completion at the catalog duration.
    /// </summary>
    [Fact]
    public void ConstructionAdvancesDeterministicallyToOperational()
    {
        GameMap map = CreateMap();
        var system = new BuildingSystem(map);
        StructureEntity wall = system.StartDirectConstruction(
            new Guid("00000000-0000-0000-0000-000000000115"),
            115,
            TilePosition(0, 0),
            1);
        int duration = BuildingDefinitionCatalog.Get(115).ConstructionDurationTicks;

        for (int tick = 0; tick < duration / 2; tick++)
        {
            system.AdvanceTick();
        }

        Assert.Equal(StructureState.Constructing, wall.State);
        Assert.Equal(Fixed64.OneRaw / 2, wall.ConstructionProgress.RawValue);

        for (int tick = duration / 2; tick < duration; tick++)
        {
            system.AdvanceTick();
        }

        Assert.Equal(StructureState.Operational, wall.State);
        Assert.Equal(Fixed64.OneRaw, wall.ConstructionProgress.RawValue);
        Assert.Equal(0, wall.StateElapsedTicks);
    }

    /// <summary>
    /// Verifies atomic vehicle replacement and completion of the transforming state.
    /// </summary>
    [Fact]
    public void DeployableVehicleIsReplacedByMappedBuilding()
    {
        GameMap map = CreateMap();
        var vehicle = new Vehicle(TilePosition(2, 2), 1000, 2, 42, 237);
        Guid vehicleId = new("00000000-0000-0000-0000-000000000042");
        vehicle.RestorePersistentState(vehicleId);
        map.AddEntity(vehicle);
        var system = new BuildingSystem(map);

        StructureEntity structure = system.DeployVehicle(vehicleId);

        Assert.Equal(vehicleId, structure.Id);
        Assert.Equal(72, structure.DefinitionId);
        Assert.Equal(StructureState.Transforming, structure.State);
        Assert.DoesNotContain(map.Entities, entity => entity is Vehicle);
        Assert.Same(structure, Assert.Single(map.Entities));

        int durationTicks = BuildingDefinitionCatalog
            .Get(structure.DefinitionId)
            .TransformationAnimation!
            .DurationTicks;
        for (int tick = 1; tick < durationTicks; tick++)
        {
            system.AdvanceTick();
        }

        Assert.Equal(StructureState.Transforming, structure.State);

        system.AdvanceTick();

        Assert.Equal(StructureState.Operational, structure.State);
    }

    /// <summary>
    /// Enforces count limits in direct construction and vehicle deployment entry points.
    /// </summary>
    [Fact]
    public void CreationEntryPointsEnforceBuildingCountLimits()
    {
        GameMap map = CreateMap();
        for (int index = 0; index < 4; index++)
        {
            map.AddEntity(StructureFactory.Create(
                BuildingDefinitionCatalog.Get(72),
                TilePosition(0, 0),
                ownerId: 1));
            map.AddEntity(StructureFactory.Create(
                BuildingDefinitionCatalog.Get(75),
                TilePosition(0, 0),
                ownerId: 1));
        }

        var vehicle = new Vehicle(TilePosition(8, 8), 1000, 1, 42, 237);
        map.AddEntity(vehicle);
        var system = new BuildingSystem(map);

        Assert.False(system.CanDeployVehicle(vehicle.Id));
        Assert.Throws<InvalidOperationException>(() => system.DeployVehicle(vehicle.Id));
        Assert.Throws<InvalidOperationException>(() => system.StartDirectConstruction(
            CreateId(150),
            75,
            TilePosition(8, 8),
            ownerId: 1));
        Assert.Contains(vehicle, map.Entities);
    }

    /// <summary>
    /// Verifies that mobile oil extractors require a free oil source on their deployment tile.
    /// </summary>
    [Fact]
    public void OilExtractorDeploymentRequiresOilPatch()
    {
        GameMap map = CreateMap();
        FixedVector2 position = TilePosition(2, 2);
        var vehicle = new Vehicle(position, 1000, 1, 45, 236);
        map.AddEntity(vehicle);
        var system = new BuildingSystem(map);

        Assert.Throws<InvalidOperationException>(() => system.DeployVehicle(vehicle.Id));

        map.AddEntity(new OilPatch(position, 0, 16));
        StructureEntity extractor = system.DeployVehicle(vehicle.Id);

        Assert.Equal(87, extractor.DefinitionId);
        OilPatch oilPatch = Assert.Single(map.Entities.OfType<OilPatch>());
        Assert.True(oilPatch.IsOccupied);
        Assert.Equal(extractor.Id, oilPatch.OccupyingExtractorId);
        Assert.False(system.CanPlace(87, position));

        system.ApplyDamage(extractor.Id, extractor.MaximumHitPoints);

        Assert.True(oilPatch.IsOccupied);
        Assert.Equal(extractor.Id, oilPatch.OccupyingExtractorId);
        Assert.Contains(oilPatch, map.Entities);

        while (map.Entities.Contains(extractor))
        {
            TestDestruction.AdvanceTick(map, system);
        }

        Assert.False(oilPatch.IsOccupied);
        Assert.Null(oilPatch.OccupyingExtractorId);
        Assert.DoesNotContain(extractor, map.Entities);
        Assert.Contains(oilPatch, map.Entities);
        Assert.True(system.CanPlace(87, position));
    }

    /// <summary>
    /// Verifies that lethal damage starts the large building destruction and detached effects.
    /// </summary>
    [Fact]
    public void DestroyingUsesLargeExplosionSequenceAndThenRemovesStructure()
    {
        GameMap map = CreateMap();
        var system = new BuildingSystem(map);
        StructureEntity structure = system.StartDirectConstruction(
            new Guid("00000000-0000-0000-0000-000000000072"),
            72,
            TilePosition(2, 2),
            1);
        structure.AdvanceConstructionProgress(Fixed64.FromRaw(Fixed64.OneRaw));
        structure.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));

        int damage = system.ApplyDamage(structure.Id, structure.MaximumHitPoints);

        Assert.Equal(structure.MaximumHitPoints, damage);
        Assert.Equal(StructureState.Destroying, structure.State);
        Assert.Empty(BuildingVisualResolver.Resolve(structure));

        // The damage resolver hands the structure to the destruction system, which starts the
        // visible sequence on the tick that follows the hit.
        TestDestruction.AdvanceDestruction(map);

        VisualEffectEntity[] mainEffects = map.Entities.OfType<VisualEffectEntity>().ToArray();
        Assert.Equal(2, mainEffects.Length);
        Assert.Contains(mainEffects, effect => effect.SpriteId == 5 && effect.AnimationIndex == 0);
        Assert.Contains(mainEffects, effect => effect.SpriteId == 21 && effect.AnimationIndex == 8);

        while (map.Entities.Contains(structure))
        {
            TestDestruction.AdvanceTick(map, system);
        }

        Assert.DoesNotContain(structure, map.Entities);
        Assert.NotEmpty(map.Entities.OfType<VisualEffectEntity>());
        while (map.Entities.OfType<VisualEffectEntity>().Any())
        {
            TestDestruction.AdvanceTick(map, system);
        }

        // The earthy patch under the building stays behind once everything else is gone.
        GroundDecalEntity decal = Assert.Single(map.Entities.OfType<GroundDecalEntity>());
        Assert.Equal(structure.Position, decal.Position);
        Assert.Equal(BuildingDefinitionCatalog.ShadowSpriteId, decal.SpriteId);
        Assert.Single(map.Entities);
    }

    /// <summary>
    /// Verifies reverse construction during recycling without an explosion effect.
    /// </summary>
    [Fact]
    public void RecyclingRunsConstructionProgressBackwardWithoutExplosion()
    {
        GameMap map = CreateMap();
        var system = new BuildingSystem(map);
        StructureEntity wall = system.StartDirectConstruction(
            new Guid("00000000-0000-0000-0000-000000000116"),
            116,
            TilePosition(0, 0),
            1);
        wall.AdvanceConstructionProgress(Fixed64.FromRaw(Fixed64.OneRaw));
        wall.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        int duration = BuildingDefinitionCatalog.Get(116).ConstructionDurationTicks;

        system.StartRecycling(wall.Id);
        for (int tick = 0; tick < duration / 2; tick++)
        {
            system.AdvanceTick();
        }

        Assert.Equal(StructureState.Recycling, wall.State);
        Assert.Equal(Fixed64.OneRaw / 2, wall.ConstructionProgress.RawValue);
        Assert.Equal(wall.MaximumHitPoints / 2, wall.HitPoints);
        Assert.Empty(map.Entities.OfType<VisualEffectEntity>());

        for (int tick = duration / 2; tick < duration; tick++)
        {
            system.AdvanceTick();
        }

        Assert.DoesNotContain(wall, map.Entities);
    }

    /// <summary>
    /// Leaves the earthy ground patch behind after a building is recycled.
    /// </summary>
    [Fact]
    public void RecyclingLeavesTheGroundPatchBehind()
    {
        GameMap map = CreateMap();
        var system = new BuildingSystem(map);
        StructureEntity structure = system.StartDirectConstruction(
            CreateId(1),
            72,
            TilePosition(2, 2),
            1);
        structure.AdvanceConstructionProgress(Fixed64.FromRaw(Fixed64.OneRaw));
        structure.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        int expectedAnimationIndex = Assert.IsType<int>(
            BuildingDefinitionCatalog.Get(72).ShadowAnimationIndex);

        system.StartRecycling(structure.Id);
        for (int tick = 0; tick < BuildingDefinitionCatalog.Get(72).ConstructionDurationTicks; tick++)
        {
            system.AdvanceTick();
        }

        Assert.DoesNotContain(structure, map.Entities);
        GroundDecalEntity decal = Assert.Single(map.Entities.OfType<GroundDecalEntity>());
        Assert.Equal(structure.Position, decal.Position);
        Assert.Equal(structure.OwnerId, decal.OwnerId);
        Assert.Equal(BuildingDefinitionCatalog.ShadowSpriteId, decal.SpriteId);
        Assert.Equal(expectedAnimationIndex, decal.AnimationIndex);
    }

    /// <summary>
    /// Reuses the existing ground patch when a building is rebuilt on the same spot.
    /// </summary>
    [Fact]
    public void RebuildingOnTheSameSpotDoesNotStackGroundPatches()
    {
        GameMap map = CreateMap();
        var system = new BuildingSystem(map);
        int duration = BuildingDefinitionCatalog.Get(72).ConstructionDurationTicks;
        for (int round = 1; round <= 2; round++)
        {
            StructureEntity structure = system.StartDirectConstruction(
                CreateId(round),
                72,
                TilePosition(2, 2),
                1);
            structure.AdvanceConstructionProgress(Fixed64.FromRaw(Fixed64.OneRaw));
            structure.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
            system.StartRecycling(structure.Id);
            for (int tick = 0; tick < duration; tick++)
            {
                system.AdvanceTick();
            }
        }

        Assert.Single(map.Entities.OfType<GroundDecalEntity>());
    }

    /// <summary>
    /// Keeps a ground patch out of the way of movement, placement, and selection.
    /// </summary>
    [Fact]
    public void GroundPatchBlocksNeitherPlacementNorNavigation()
    {
        GameMap map = CreateMap();
        var decal = new GroundDecalEntity(
            TilePosition(2, 2),
            ownerId: 1,
            BuildingDefinitionCatalog.ShadowSpriteId,
            animationIndex: 0);
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(72);
        var rules = new BuildingPlacementRules(map);
        IReadOnlyList<BuildingPlacementTile> before = rules.GetPlacementTiles(
            definition,
            TilePosition(2, 2),
            ignoredEntity: null);
        map.AddEntity(decal);
        IReadOnlyList<BuildingPlacementTile> after = rules.GetPlacementTiles(
            definition,
            TilePosition(2, 2),
            ignoredEntity: null);

        Assert.Equal(
            before.Select(tile => tile.CanPlace),
            after.Select(tile => tile.CanPlace));
        Assert.True(new UnitNavigationMap(map).IsCellPassable(
            UnitDefinitionCatalog.Get(48),
            new Point(2, 2)));
    }

    /// <summary>
    /// Prevents construction on the tile occupied by a technology bunker.
    /// </summary>
    [Fact]
    public void TechBunkerBlocksBuildingPlacement()
    {
        GameMap map = CreateMap();
        var bunker = new TechBunker(TilePosition(2, 2), ownerId: 0, spriteId: 18);
        map.AddEntity(bunker);
        var rules = new BuildingPlacementRules(map);

        Assert.False(rules.CanPlace(
            BuildingDefinitionCatalog.Get(72),
            TilePosition(2, 2),
            ignoredEntity: null));
    }

    /// <summary>
    /// Retains a ground patch across a document round trip.
    /// </summary>
    [Fact]
    public void GroundPatchRoundTripsThroughEntityDocument()
    {
        var source = new GroundDecalEntity(
            TilePosition(3, 4),
            ownerId: 2,
            BuildingDefinitionCatalog.ShadowSpriteId,
            animationIndex: 7);
        source.RestorePersistentState(CreateId(5));

        EntityDocument document = GameLevelArchiveData.CreateEntityDocument(source);
        GroundDecalEntity restored = Assert.IsType<GroundDecalEntity>(
            GameLevelArchiveData.CreateEntity(document));

        Assert.Equal(source.Id, restored.Id);
        Assert.Equal(source.Position, restored.Position);
        Assert.Equal(source.OwnerId, restored.OwnerId);
        Assert.Equal(source.SpriteId, restored.SpriteId);
        Assert.Equal(source.AnimationIndex, restored.AnimationIndex);
    }

    /// <summary>
    /// Verifies wall connection masks and their immediate update when a neighbor is destroyed.
    /// </summary>
    [Fact]
    public void WallConnectionsTrackFourDirectNeighbors()
    {
        GameMap map = CreateMap();
        var system = new BuildingSystem(map);
        Fence center = Assert.IsType<Fence>(system.StartDirectConstruction(
            CreateId(1), 115, TilePosition(2, 2), 1));
        Fence left = Assert.IsType<Fence>(system.StartDirectConstruction(
            CreateId(2), 115, TilePosition(1, 2), 1));
        system.StartDirectConstruction(CreateId(3), 115, TilePosition(3, 2), 1);
        system.StartDirectConstruction(CreateId(4), 115, TilePosition(2, 1), 1);
        system.StartDirectConstruction(CreateId(5), 115, TilePosition(2, 3), 1);

        Assert.Equal(15, center.Direction);

        system.ApplyDamage(left.Id, left.MaximumHitPoints);

        Assert.Equal(14, center.Direction);
    }

    /// <summary>
    /// Verifies the active barrier image and idle/firing tower-head banks.
    /// </summary>
    [Fact]
    public void SpecialFamiliesSelectActiveAndFiringVisuals()
    {
        GameMap map = CreateMap();
        var system = new BuildingSystem(map);
        StructureEntity barrier = system.StartDirectConstruction(
            CreateId(6), 118, TilePosition(0, 0), 1);
        barrier.AdvanceConstructionProgress(Fixed64.FromRaw(Fixed64.OneRaw));
        barrier.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        Tower tower = Assert.IsType<Tower>(system.StartDirectConstruction(
            CreateId(7), 103, TilePosition(2, 2), 1));
        tower.AdvanceConstructionProgress(Fixed64.FromRaw(Fixed64.OneRaw));
        tower.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));

        system.SetBarrierActive(barrier.Id, true);
        tower.FiringTicks = 3;

        BuildingVisualLayer barrierBase = BuildingVisualResolver.Resolve(barrier)
            .Single(layer => layer.Kind == BuildingVisualLayerKind.Base);
        BuildingVisualLayer towerHead = BuildingVisualResolver.Resolve(tower)
            .Single(layer => layer.Kind == BuildingVisualLayerKind.Secondary);
        Assert.Equal(5, barrierBase.AnimationIndex);
        Assert.Equal(0, towerHead.DirectionTableIndex);

        tower.FiringTicks = 0;
        towerHead = BuildingVisualResolver.Resolve(tower)
            .Single(layer => layer.Kind == BuildingVisualLayerKind.Secondary);
        Assert.Equal(1, towerHead.DirectionTableIndex);
    }

    /// <summary>
    /// Creates an open ten-by-ten test map.
    /// </summary>
    private static GameMap CreateMap()
    {
        var map = new GameMap(10, 10);
        return map;
    }

    /// <summary>
    /// Returns the top-left world position of one test tile.
    /// </summary>
    private static FixedVector2 TilePosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels,
            row * MapTile.HeightInPixels);

    /// <summary>
    /// Creates a stable non-empty identifier from a small integer.
    /// </summary>
    private static Guid CreateId(int value)
    {
        Span<byte> bytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(bytes, value);
        return new Guid(bytes);
    }
}
