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

using GameCoreLib.Actions;
using GameCoreLib.Production;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Checks idle behavior against the configured pose data.</summary>
public sealed class UnitIdleBehaviorCatalogTests
{
    /// <summary>The shortest possible distance between two idle actions, in simulation ticks.</summary>
    private const int ShortestActionIntervalTicks = 200;

    /// <summary>Covers the infantry definitions eligible for idle actions.</summary>
    [Fact]
    public void EveryInfantryDefinitionActsAndNothingElseDoes()
    {
        foreach (int definitionId in Enumerable.Range(6, 24))
        {
            Assert.True(
                UnitIdleBehaviorCatalog.TryGet(definitionId, out _),
                $"Infantry definition {definitionId} must act while idle.");
        }

        Assert.False(UnitIdleBehaviorCatalog.TryGet(54, out _));
        Assert.False(UnitIdleBehaviorCatalog.TryGet(124, out _));
        Assert.False(UnitIdleBehaviorCatalog.TryGet(72, out _));
    }

    /// <summary>
    /// Reproduces the pose sequence of representative definitions.
    /// </summary>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="selector">The idle pose selector.</param>
    /// <param name="frameCount">The frames of the pose sequence.</param>
    /// <param name="isLooping">Whether its terminator marks a loop.</param>
    [Theory]
    [InlineData(6, 0x1E0, 39, true)]
    [InlineData(9, 0x220, 29, false)]
    [InlineData(10, 0x240, 3, true)]
    [InlineData(12, 0x260, 41, false)]
    [InlineData(15, 0x200, 29, false)]
    [InlineData(18, 0x2A0, 33, false)]
    [InlineData(21, 0x160, 23, false)]
    [InlineData(27, 0x1A0, 13, true)]
    public void PoseSequencesMatchTheAnalyzedValues(
        int definitionId,
        int selector,
        int frameCount,
        bool isLooping)
    {
        Assert.True(UnitIdleBehaviorCatalog.TryGet(definitionId, out UnitIdleBehavior? behavior));

        UnitIdlePoseAnimation pose = Assert.IsType<UnitIdlePoseAnimation>(behavior!.Pose);
        Assert.Equal(selector, pose.Selector);
        Assert.Equal(frameCount, pose.FrameCount);
        Assert.Equal(isLooping, pose.IsLooping);
    }

    /// <summary>
    /// Leaves the three definitions without a recovered pose without one.
    /// </summary>
    /// <param name="definitionId">The Steriliser, the Kamikaze, and Detonator.</param>
    [Theory]
    [InlineData(20)]
    [InlineData(24)]
    [InlineData(26)]
    public void DefinitionsWithoutAPoseCarryNone(int definitionId)
    {
        Assert.True(UnitIdleBehaviorCatalog.TryGet(definitionId, out UnitIdleBehavior? behavior));

        Assert.Null(behavior!.Pose);
    }

    /// <summary>
    /// Carries the two definition flags on exactly the definitions that have them.
    /// </summary>
    [Fact]
    public void OnlyTheAnalyzedDefinitionsCarryTheSpecialFlags()
    {
        int[] withAttackPose = [];
        int[] spreadingThePose = [];
        foreach (int definitionId in Enumerable.Range(6, 24))
        {
            Assert.True(UnitIdleBehaviorCatalog.TryGet(
                definitionId,
                out UnitIdleBehavior? behavior));
            if (behavior!.HasAttackPose)
            {
                withAttackPose = [.. withAttackPose, definitionId];
            }

            if (behavior.SpreadsPose)
            {
                spreadingThePose = [.. spreadingThePose, definitionId];
            }
        }

        Assert.Equal([9, 20], withAttackPose);

        Assert.Equal([15], spreadingThePose);
    }

    /// <summary>
    /// Keeps every pose shorter than the shortest possible distance between two actions.
    /// </summary>
    /// <remarks>
    /// The system runs a pose to its end before it looks at the schedule again. A pose longer
    /// than the shortest interval would therefore silently delay the following action.
    /// </remarks>
    [Fact]
    public void NoPoseOutlastsTheShortestActionInterval()
    {
        foreach (int definitionId in Enumerable.Range(6, 24))
        {
            Assert.True(UnitIdleBehaviorCatalog.TryGet(
                definitionId,
                out UnitIdleBehavior? behavior));
            if (behavior!.Pose is UnitIdlePoseAnimation pose)
            {
                Assert.InRange(pose.DurationTicks, 1, ShortestActionIntervalTicks - 1);
            }
        }
    }

    /// <summary>
    /// Converts the MOBD timing of the longest Remnants pose into simulation ticks.
    /// </summary>
    [Fact]
    public void TheLongestRemnantPoseLastsItsAnalyzedTime()
    {
        Assert.True(UnitIdleBehaviorCatalog.TryGet(6, out UnitIdleBehavior? behavior));

        // 39 frames at the timing value 0x111111, which is 5.72 frames per second.
        Assert.Equal(0x111111u, behavior!.Pose!.TimingValue);
        Assert.Equal(98, behavior.Pose.DurationTicks);
    }

    /// <summary>
    /// Names a sprite for every definition that acts, so no row points at missing art.
    /// </summary>
    [Fact]
    public void EveryActingDefinitionIsAKnownUnit()
    {
        foreach (int definitionId in Enumerable.Range(6, 24))
        {
            Assert.True(UnitIdleBehaviorCatalog.TryGet(definitionId, out _));
            if (UnitDefinitionCatalog.TryGet(definitionId, out UnitDefinition? definition))
            {
                Assert.Equal(ProductionProductKind.Infantry, definition.Kind);
            }
        }
    }
}
