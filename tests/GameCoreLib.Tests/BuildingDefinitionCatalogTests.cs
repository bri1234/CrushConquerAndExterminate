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
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the regular building-definition catalog and its CCS references.
/// </summary>
public sealed class BuildingDefinitionCatalogTests
{
    /// <summary>
    /// Verifies that every regular building identifier occurs exactly once.
    /// </summary>
    [Fact]
    public void CatalogContainsEveryRegularBuildingDefinition()
    {
        Assert.Equal(Enumerable.Range(72, 49), BuildingDefinitionCatalog.All.Select(definition => definition.Id));
        Assert.Equal(49, BuildingDefinitionCatalog.All.Select(definition => definition.SpriteId).Distinct().Count());
        Assert.True(BuildingDefinitionCatalog.TryGetBySpriteId(189, out BuildingDefinition? definition));
        Assert.Equal(84, definition.Id);
    }

    /// <summary>Verifies the animation assignment for each building.</summary>
    [Fact]
    public void CatalogContainsEveryAnalyzedGroundShadowAnimation()
    {
        int?[] expectedAnimationIndices =
        [
            0, 37, 8,
            1, 29, 9,
            2, 33, 10,
            3, 28, 11,
            5, 34, 14,
            43, 32, 17,
            4, 31, 12,
            44, 30, 13,
            7, 35, 16,
            6, 36, 15,
            38,
            18, 39, 23,
            19, 40, 25,
            21, 41, 24,
            20, 42, 26,
            null, null, null,
            22, 27, 27,
        ];

        Assert.Equal(
            expectedAnimationIndices,
            BuildingDefinitionCatalog.All.Select(definition => definition.ShadowAnimationIndex));
    }

    /// <summary>
    /// Verifies direct-construction and vehicle-deployment classifications.
    /// </summary>
    [Fact]
    public void CatalogContainsAnalyzedCreationMethods()
    {
        foreach (BuildingDefinition definition in BuildingDefinitionCatalog.All)
        {
            bool expectedDirect = definition.Id is >= 72 and <= 86 or >= 90 and <= 120;
            bool expectedDeployment = definition.Id is >= 72 and <= 74 or >= 87 and <= 89;

            Assert.Equal(
                expectedDirect,
                definition.SupportsCreationMethod(BuildingCreationMethod.DirectConstruction));
            Assert.Equal(
                expectedDeployment,
                definition.SupportsCreationMethod(BuildingCreationMethod.VehicleDeployment));
        }

        Assert.Equal(72, BuildingDefinitionCatalog.GetByDeploymentVehicleId(42).Id);
        Assert.Equal(73, BuildingDefinitionCatalog.GetByDeploymentVehicleId(43).Id);
        Assert.Equal(74, BuildingDefinitionCatalog.GetByDeploymentVehicleId(44).Id);
        Assert.Equal(87, BuildingDefinitionCatalog.GetByDeploymentVehicleId(45).Id);
        Assert.Equal(88, BuildingDefinitionCatalog.GetByDeploymentVehicleId(46).Id);
        Assert.Equal(89, BuildingDefinitionCatalog.GetByDeploymentVehicleId(47).Id);

        var classifier = new SpriteClassifier();
        foreach (BuildingDefinition definition in BuildingDefinitionCatalog.All.Where(
            definition => definition.DeploymentVehicleSpriteId.HasValue))
        {
            Assert.Equal(
                GameSpriteCategory.Vehicle,
                classifier.Classify(definition.DeploymentVehicleSpriteId!.Value));
        }
    }

    /// <summary>
    /// Verifies representative normal, tower, wall, and barrier visual definitions.
    /// </summary>
    [Fact]
    public void CatalogContainsFamilySpecificVisualState()
    {
        BuildingDefinition outpost = BuildingDefinitionCatalog.Get(72);
        Assert.Equal(BuildingFamily.Normal, outpost.Family);
        Assert.Equal(10000, outpost.MaximumHitPoints);
        Assert.Equal(60 * GameRules.TicksPerSecond, outpost.ConstructionDurationTicks);
        Assert.Equal(237, outpost.DeploymentVehicleSpriteId);
        Assert.Equal(188, outpost.SpriteId);
        Assert.Equal(0, outpost.TransformationAnimation?.AnimationIndex);
        Assert.Equal([2, 3, 4, 5, 1], outpost.ConstructionAnimationIndices);
        Assert.Equal(1, outpost.OperationalBaseAnimationIndex);
        Assert.Equal(6, outpost.OperationalOverlayAnimationIndex);
        Assert.Equal([7, 8], outpost.DamageAnimationIndices);
        Assert.Equal(0, outpost.ShadowAnimationIndex);
        Assert.Equal(-2, outpost.Footprint.XOffsetInTiles);
        Assert.Equal(-2, outpost.Footprint.YOffsetInTiles);
        Assert.Equal(4, outpost.Footprint.WidthInTiles);
        Assert.Equal(5, outpost.Footprint.HeightInTiles);
        Assert.Equal(20, outpost.Footprint.TileCount);
        Assert.Equal(0x00FF0000U, outpost.Footprint.OccupancyMask);

        BuildingDefinition tower = BuildingDefinitionCatalog.Get(103);
        Assert.Equal(BuildingFamily.Tower, tower.Family);
        Assert.Equal(218, tower.SecondarySpriteId);
        Assert.Equal(1, tower.SecondaryOperationalDirectionTableIndex);
        Assert.Equal(0, tower.SecondaryFiringDirectionTableIndex);

        BuildingDefinition wall = BuildingDefinitionCatalog.Get(115);
        Assert.Equal(BuildingFamily.Wall, wall.Family);
        Assert.Equal([0, 1, 2], wall.ConstructionAnimationIndices);
        Assert.Equal(1, wall.HealthyDirectionTableIndex);
        Assert.Equal(0, wall.DamagedDirectionTableIndex);
        Assert.Equal(1, wall.Footprint.TileCount);

        BuildingDefinition barrier = BuildingDefinitionCatalog.Get(118);
        Assert.Equal(BuildingFamily.Barrier, barrier.Family);
        Assert.Equal(4, barrier.OperationalBaseAnimationIndex);
        Assert.Equal(5, barrier.ActiveAnimationIndex);
    }

    /// <summary>
    /// Uses every deployment animation's imported frame count and timing for lifecycle completion.
    /// </summary>
    /// <param name="definitionId">The deployed building definition.</param>
    /// <param name="expectedFrameCount">The imported transformation frame count.</param>
    /// <param name="expectedTimingValue">The decoded MOBD timing value.</param>
    /// <param name="expectedDurationTicks">The complete native-speed playback duration.</param>
    [Theory]
    [InlineData(72, 16, 0x1DD867U, 23)]
    [InlineData(73, 5, 0x100000U, 14)]
    [InlineData(74, 12, 0x100000U, 32)]
    [InlineData(87, 34, 0x1DD867U, 49)]
    [InlineData(88, 5, 0x0978D4U, 23)]
    [InlineData(89, 11, 0x100000U, 30)]
    public void DeploymentAnimationDeterminesTransformationDuration(
        int definitionId,
        int expectedFrameCount,
        uint expectedTimingValue,
        int expectedDurationTicks)
    {
        BuildingTransformationAnimation animation = BuildingDefinitionCatalog
            .Get(definitionId)
            .TransformationAnimation!;

        Assert.Equal(0, animation.AnimationIndex);
        Assert.Equal(expectedFrameCount, animation.FrameCount);
        Assert.Equal(expectedTimingValue, animation.TimingValue);
        Assert.Equal(expectedDurationTicks, animation.DurationTicks);

        double framesPerSecond = GameSpriteAnimationTiming.GetFramesPerSecond(
            animation.TimingValue);
        long lastDisplayedFrame = (long)Math.Floor(
            animation.GetElapsedAnimationTime(animation.DurationTicks - 1).TotalSeconds *
            framesPerSecond);
        long completedFrameCount = (long)Math.Floor(
            animation.GetElapsedAnimationTime(animation.DurationTicks).TotalSeconds *
            framesPerSecond);
        Assert.Equal(animation.FrameCount - 1, lastDisplayedFrame);
        Assert.True(completedFrameCount >= animation.FrameCount);
    }
}
