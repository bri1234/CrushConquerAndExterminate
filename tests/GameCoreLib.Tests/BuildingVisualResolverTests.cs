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
using GameCoreLib.Numerics;
using GameCoreLib.Render;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies state-dependent building visual layer resolution.
/// </summary>
public sealed class BuildingVisualResolverTests
{
    /// <summary>
    /// Verifies that vehicle deployment displays the ground shadow below the transformation animation.
    /// </summary>
    [Fact]
    public void TransformingOutpostUsesTransformationAnimation()
    {
        var building = new Building(FixedVector2.Zero, 300, 1, 72, 188)
        {
            State = StructureState.Transforming,
        };

        IReadOnlyList<BuildingVisualLayer> layers = BuildingVisualResolver.Resolve(building);

        Assert.Equal(
            [BuildingVisualLayerKind.Shadow, BuildingVisualLayerKind.Base],
            layers.Select(layer => layer.Kind));
        Assert.Equal([3, 188], layers.Select(layer => layer.SpriteId));
        Assert.Equal([0, 0], layers.Select(layer => layer.AnimationIndex));
        Assert.False(layers[0].IsAnimated);
        Assert.True(layers[1].IsAnimated);
    }

    /// <summary>
    /// Verifies the non-sequential Outpost construction phases.
    /// </summary>
    [Theory]
    [InlineData(0, 2)]
    [InlineData(3435973836, 5)]
    public void ConstructingOutpostUsesProgressPhase(long progressRaw, int expectedAnimationIndex)
    {
        var building = new Building(FixedVector2.Zero, 300, 1, 72, 188)
        {
            State = StructureState.Constructing,
            ConstructionProgress = Fixed64.FromRaw(progressRaw),
        };

        IReadOnlyList<BuildingVisualLayer> layers = BuildingVisualResolver.Resolve(building);

        Assert.Equal(
            [BuildingVisualLayerKind.Shadow, BuildingVisualLayerKind.Base],
            layers.Select(layer => layer.Kind));
        Assert.Equal([3, 188], layers.Select(layer => layer.SpriteId));
        Assert.Equal(0, layers[0].AnimationIndex);
        Assert.Equal(expectedAnimationIndex, layers[1].AnimationIndex);
        Assert.False(layers[0].IsAnimated);
        Assert.False(layers[1].IsAnimated);
    }

    /// <summary>
    /// Verifies that a normal building remains visually under construction until it is operational.
    /// </summary>
    [Fact]
    public void FinalOutpostConstructionStepRemainsUnderConstruction()
    {
        var building = new Building(FixedVector2.Zero, 300, 1, 72, 188)
        {
            State = StructureState.Constructing,
            ConstructionProgress = Fixed64.FromRaw(3435973837),
        };

        IReadOnlyList<BuildingVisualLayer> layers = BuildingVisualResolver.Resolve(building);

        Assert.Equal(
            [BuildingVisualLayerKind.Shadow, BuildingVisualLayerKind.Base],
            layers.Select(layer => layer.Kind));
        Assert.Equal(5, layers[1].AnimationIndex);
        Assert.False(layers[1].IsAnimated);
    }

    /// <summary>
    /// Verifies that barriers retain their distinct final construction image until completion.
    /// </summary>
    [Fact]
    public void FinalBarrierConstructionStepRemainsUnderConstruction()
    {
        var barrier = new Fence(
            FixedVector2.Zero,
            500,
            1,
            118,
            250,
            FenceKind.EnergyBarrier)
        {
            State = StructureState.Constructing,
            ConstructionProgress = Fixed64.FromRaw(Fixed64.OneRaw),
        };

        IReadOnlyList<BuildingVisualLayer> layers = BuildingVisualResolver.Resolve(barrier);

        Assert.Equal(
            [BuildingVisualLayerKind.Shadow, BuildingVisualLayerKind.Base],
            layers.Select(layer => layer.Kind));
        Assert.Equal([22, 3], layers.Select(layer => layer.AnimationIndex));
        Assert.False(layers[0].IsAnimated);
        Assert.False(layers[1].IsAnimated);
    }

    /// <summary>
    /// Verifies shadow, completed base, and operating overlay order for an operational building.
    /// </summary>
    [Fact]
    public void OperationalOutpostUsesThreeOrderedLayers()
    {
        var building = new Building(FixedVector2.Zero, 300, 1, 72, 188);

        IReadOnlyList<BuildingVisualLayer> layers = BuildingVisualResolver.Resolve(building);

        Assert.Equal(
            [BuildingVisualLayerKind.Shadow, BuildingVisualLayerKind.Base, BuildingVisualLayerKind.Overlay],
            layers.Select(layer => layer.Kind));
        Assert.Equal([3, 188, 188], layers.Select(layer => layer.SpriteId));
        Assert.Equal([0, 1, 6], layers.Select(layer => layer.AnimationIndex));
        Assert.False(layers[0].IsAnimated);
        Assert.False(layers[1].IsAnimated);
        Assert.True(layers[2].IsAnimated);
    }

    /// <summary>
    /// Verifies that damage replaces only the base while the operating overlay remains present.
    /// </summary>
    [Fact]
    public void DamageChangesOperationalBaseOnly()
    {
        var building = new Building(FixedVector2.Zero, 300, 1, 72, 188);
        building.ApplyDamage(100);

        IReadOnlyList<BuildingVisualLayer> damagedLayers = BuildingVisualResolver.Resolve(building);
        Assert.Equal(7, damagedLayers[1].AnimationIndex);
        Assert.Equal(6, damagedLayers[2].AnimationIndex);

        building.ApplyDamage(101);
        IReadOnlyList<BuildingVisualLayer> criticalLayers = BuildingVisualResolver.Resolve(building);
        Assert.Equal(8, criticalLayers[1].AnimationIndex);
        Assert.Equal(6, criticalLayers[2].AnimationIndex);
    }

    /// <summary>
    /// Verifies that destruction leaves building rendering to separate explosion effects.
    /// </summary>
    [Fact]
    public void DestroyingBuildingHasNoBuildingSpriteLayers()
    {
        var building = new Building(FixedVector2.Zero, 300, 1, 72, 188)
        {
            State = StructureState.Destroying,
        };

        Assert.Empty(BuildingVisualResolver.Resolve(building));
    }

    /// <summary>
    /// Verifies that recycling displays the phase selected by decreasing construction progress.
    /// </summary>
    [Fact]
    public void RecyclingUsesConstructionPhase()
    {
        var building = new Building(FixedVector2.Zero, 300, 1, 72, 188)
        {
            State = StructureState.Recycling,
            ConstructionProgress = Fixed64.FromRaw(Fixed64.OneRaw),
        };

        IReadOnlyList<BuildingVisualLayer> layers = BuildingVisualResolver.Resolve(building);
        Assert.Equal(
            [BuildingVisualLayerKind.Shadow, BuildingVisualLayerKind.Base],
            layers.Select(layer => layer.Kind));
        Assert.Equal([0, 1], layers.Select(layer => layer.AnimationIndex));

        building.ConstructionProgress = Fixed64.Zero;
        layers = BuildingVisualResolver.Resolve(building);
        Assert.Equal([0, 2], layers.Select(layer => layer.AnimationIndex));
    }

    /// <summary>
    /// Verifies that walls keep no ground shadow during construction.
    /// </summary>
    [Fact]
    public void ConstructingWallUsesOnlyItsConstructionPhase()
    {
        var wall = new Fence(
            FixedVector2.Zero,
            500,
            1,
            115,
            249,
            FenceKind.Barricade)
        {
            State = StructureState.Constructing,
            ConstructionProgress = Fixed64.Zero,
        };

        BuildingVisualLayer layer = Assert.Single(BuildingVisualResolver.Resolve(wall));

        Assert.Equal(BuildingVisualLayerKind.Base, layer.Kind);
        Assert.Equal(249, layer.SpriteId);
        Assert.Equal(0, layer.AnimationIndex);
    }

    /// <summary>
    /// Verifies base attachment and independent directional state of a tower head.
    /// </summary>
    [Fact]
    public void OperationalTowerUsesAttachedHeadLayer()
    {
        var tower = new Tower(FixedVector2.Zero, 300, 1, 103, 217, TowerKind.GuardGun)
        {
            Direction = 4,
            SecondarySprite = new SecondarySpriteState(218)
            {
                DirectionTableIndex = 0,
                Direction = 7,
                FrameIndex = 2,
            },
        };

        IReadOnlyList<BuildingVisualLayer> layers = BuildingVisualResolver.Resolve(tower);

        Assert.Equal(
            [BuildingVisualLayerKind.Shadow, BuildingVisualLayerKind.Base, BuildingVisualLayerKind.Secondary],
            layers.Select(layer => layer.Kind));
        BuildingVisualLayer head = layers[2];
        Assert.Equal(218, head.SpriteId);
        Assert.Equal(0, head.DirectionTableIndex);
        Assert.Equal(7, head.Direction);
        Assert.Equal(2, head.FrameIndex);
        Assert.True(head.IsAnimated);
    }

    /// <summary>
    /// Verifies that walls use their neighbor mask and half-health damage boundary.
    /// </summary>
    [Fact]
    public void WallUsesConnectionDirectionTables()
    {
        var wall = new Fence(FixedVector2.Zero, 500, 1, 115, 249, FenceKind.Barricade)
        {
            Direction = 13,
        };

        BuildingVisualLayer healthy = Assert.Single(BuildingVisualResolver.Resolve(wall));
        Assert.Equal(1, healthy.DirectionTableIndex);
        Assert.Equal(13, healthy.Direction);

        wall.ApplyDamage(250);
        BuildingVisualLayer damaged = Assert.Single(BuildingVisualResolver.Resolve(wall));
        Assert.Equal(0, damaged.DirectionTableIndex);
    }

    /// <summary>
    /// Verifies that a repair bay runs its operating overlay only while it repairs a vehicle.
    /// </summary>
    [Theory]
    [InlineData(96, 190)]
    [InlineData(97, 39)]
    [InlineData(98, 118)]
    public void RepairBayOverlayRunsOnlyWhileRepairing(int definitionId, int spriteId)
    {
        var repairBay = new Building(FixedVector2.Zero, 5000, 1, definitionId, spriteId);

        BuildingVisualLayer idleOverlay = BuildingVisualResolver.Resolve(repairBay)
            .Single(layer => layer.Kind == BuildingVisualLayerKind.Overlay);
        Assert.Equal(5, idleOverlay.AnimationIndex);
        Assert.Equal(0, idleOverlay.FrameIndex);
        Assert.False(idleOverlay.IsAnimated);

        repairBay.SetRepairingVehicle(true);
        BuildingVisualLayer repairingOverlay = BuildingVisualResolver.Resolve(repairBay)
            .Single(layer => layer.Kind == BuildingVisualLayerKind.Overlay);
        Assert.Equal(5, repairingOverlay.AnimationIndex);
        Assert.True(repairingOverlay.IsAnimated);
    }

    /// <summary>
    /// Verifies the shadow and animated inactive image of an operational barrier.
    /// </summary>
    [Fact]
    public void OperationalBarrierUsesInactiveAnimatedBase()
    {
        var barrier = new Fence(FixedVector2.Zero, 500, 1, 118, 250, FenceKind.EnergyBarrier);

        IReadOnlyList<BuildingVisualLayer> layers = BuildingVisualResolver.Resolve(barrier);

        Assert.Equal([BuildingVisualLayerKind.Shadow, BuildingVisualLayerKind.Base], layers.Select(layer => layer.Kind));
        Assert.Equal([22, 4], layers.Select(layer => layer.AnimationIndex));
        Assert.True(layers[1].IsAnimated);
    }
}
