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
using GameCoreLib.Numerics;
using GameCoreLib.Render;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies visual entity animation frame selection.
/// </summary>
public sealed class EntityAnimationFrameResolverTests
{
    private const int OilPatchFrameCount = 15;
    private static readonly OilPatch OilPatch = CreateOilPatch(
        new Guid("11111111-2222-3333-4444-555555555555"));

    /// <summary>
    /// Uses the configured constant rate of ten frames per second.
    /// </summary>
    [Fact]
    public void OilPatchFrameRateIsTenFramesPerSecond()
    {
        Assert.Equal(10.0, EntityAnimationFrameResolver.ReferenceFramesPerSecond);
    }

    /// <summary>
    /// Advances all fifteen frames from the patch-specific initial frame and then loops.
    /// </summary>
    /// <param name="elapsedTicks">The elapsed animation time in ticks.</param>
    /// <param name="elapsedFrameCount">The expected number of frames advanced in the loop.</param>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(999_999, 0)]
    [InlineData(1_000_000, 1)]
    [InlineData(10_000_000, 10)]
    [InlineData(14_999_999, 14)]
    [InlineData(15_000_000, 0)]
    [InlineData(31_000_000, 1)]
    public void OilPatchAnimationUsesOneAndAHalfSecondLoop(long elapsedTicks, int elapsedFrameCount)
    {
        int initialFrameIndex = EntityAnimationFrameResolver.ResolveFrameIndex(
            OilPatch,
            persistedFrameIndex: 0,
            OilPatchFrameCount,
            TimeSpan.Zero);
        int frameIndex = EntityAnimationFrameResolver.ResolveFrameIndex(
            OilPatch,
            persistedFrameIndex: 0,
            OilPatchFrameCount,
            TimeSpan.FromTicks(elapsedTicks));

        Assert.Equal(
            (initialFrameIndex + elapsedFrameCount) % OilPatchFrameCount,
            frameIndex);
    }

    /// <summary>
    /// Gives different persistent oil patches independent initial animation frames.
    /// </summary>
    [Fact]
    public void OilPatchesUseEntitySpecificInitialFrames()
    {
        OilPatch first = CreateOilPatch(new Guid("00000000-0000-0000-0000-000000000001"));
        OilPatch second = CreateOilPatch(new Guid("00000000-0000-0000-0000-000000000002"));

        int firstFrame = EntityAnimationFrameResolver.ResolveFrameIndex(
            first,
            persistedFrameIndex: 0,
            OilPatchFrameCount,
            TimeSpan.Zero);
        int secondFrame = EntityAnimationFrameResolver.ResolveFrameIndex(
            second,
            persistedFrameIndex: 0,
            OilPatchFrameCount,
            TimeSpan.Zero);

        Assert.NotEqual(firstFrame, secondFrame);
    }

    /// <summary>
    /// Retains persisted frame selection for entities without a visual runtime animation.
    /// </summary>
    [Fact]
    public void OtherEntityUsesPersistedFrameIndex()
    {
        var techBunker = new TechBunker(FixedVector2.Zero, 0, 252);

        int frameIndex = EntityAnimationFrameResolver.ResolveFrameIndex(
            techBunker,
            persistedFrameIndex: 4,
            frameCount: 1,
            TimeSpan.FromSeconds(10));

        Assert.Equal(4, frameIndex);
    }

    /// <summary>
    /// Rejects an oil-patch animation without frames.
    /// </summary>
    [Fact]
    public void OilPatchAnimationRequiresFrames()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            EntityAnimationFrameResolver.ResolveFrameIndex(
                OilPatch,
                persistedFrameIndex: 0,
                frameCount: 0,
                TimeSpan.Zero));
    }

    /// <summary>
    /// Rejects a negative oil-patch animation time.
    /// </summary>
    [Fact]
    public void OilPatchAnimationRejectsNegativeTime()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            EntityAnimationFrameResolver.ResolveFrameIndex(
                OilPatch,
                persistedFrameIndex: 0,
                OilPatchFrameCount,
                TimeSpan.FromTicks(-1)));
    }

    /// <summary>Uses the known MOBD reference timing to advance at the normal-speed rate.</summary>
    [Theory]
    [InlineData(714_796, 0)]
    [InlineData(714_797, 1)]
    [InlineData(2_859_187, 0)]
    public void MobdReferenceTimingAdvancesAndLoops(long elapsedTicks, int expectedFrameIndex)
    {
        GameSpriteAnimation animation = CreateAnimation(frameCount: 4, isLooping: true);

        int frameIndex = EntityAnimationFrameResolver.ResolveMobdFrameIndex(
            initialFrameIndex: 0,
            animation,
            TimeSpan.FromTicks(elapsedTicks));

        Assert.Equal(expectedFrameIndex, frameIndex);
    }

    /// <summary>
    /// Stops a non-looping MOBD animation at its final frame.
    /// </summary>
    [Fact]
    public void NonLoopingMobdAnimationStopsAtFinalFrame()
    {
        GameSpriteAnimation animation = CreateAnimation(frameCount: 4, isLooping: false);

        int frameIndex = EntityAnimationFrameResolver.ResolveMobdFrameIndex(
            initialFrameIndex: 0,
            animation,
            TimeSpan.FromSeconds(10));

        Assert.Equal(3, frameIndex);
    }

    /// <summary>
    /// Calculates one complete playback from the imported MOBD timing.
    /// </summary>
    [Fact]
    public void MobdPlaybackDurationIncludesEveryFrameOnce()
    {
        GameSpriteAnimation animation = CreateAnimation(frameCount: 4, isLooping: true);

        TimeSpan duration = EntityAnimationFrameResolver.GetMobdPlaybackDuration(animation);

        Assert.Equal(TimeSpan.FromTicks(2_859_187), duration);
    }

    /// <summary>
    /// Spreads the phase of a looping animation over the entities that play it.
    /// </summary>
    [Fact]
    public void LoopingAnimationsStartAtAnEntitySpecificPhase()
    {
        GameSpriteAnimation animation = CreateAnimation(frameCount: 16, isLooping: true);
        int[] offsets = Enumerable.Range(1, 24)
            .Select(value => EntityAnimationFrameResolver.GetLoopPhaseOffset(
                CreateVehicle(CreateId(value)),
                animation))
            .ToArray();

        Assert.All(offsets, offset => Assert.InRange(offset, 0, animation.Frames.Count - 1));
        Assert.True(offsets.Distinct().Count() > 1, "The phases must not be identical.");
        Assert.Equal(
            offsets[0],
            EntityAnimationFrameResolver.GetLoopPhaseOffset(CreateVehicle(CreateId(1)), animation));
    }

    /// <summary>
    /// Keeps a one-shot or single-frame animation on its exact first frame.
    /// </summary>
    /// <param name="frameCount">The number of frames in the animation.</param>
    /// <param name="isLooping">Whether the animation loops.</param>
    [Theory]
    [InlineData(16, false)]
    [InlineData(1, true)]
    [InlineData(1, false)]
    public void UnshiftableAnimationsKeepTheirFirstFrame(int frameCount, bool isLooping)
    {
        GameSpriteAnimation animation = CreateAnimation(frameCount, isLooping);

        Assert.Equal(
            0,
            EntityAnimationFrameResolver.GetLoopPhaseOffset(CreateVehicle(CreateId(7)), animation));
    }

    /// <summary>
    /// Creates a vehicle with a specified persistent identifier.
    /// </summary>
    /// <param name="id">The identifier the phase is derived from.</param>
    /// <returns>The initialized vehicle.</returns>
    private static Vehicle CreateVehicle(Guid id)
    {
        var vehicle = new Vehicle(FixedVector2.Zero, 100, 1, 52, 226);
        vehicle.RestorePersistentState(id);
        return vehicle;
    }

    /// <summary>
    /// Creates a deterministic non-empty identifier from a small integer.
    /// </summary>
    /// <param name="value">The distinguishing value.</param>
    /// <returns>The identifier.</returns>
    private static Guid CreateId(int value)
    {
        Span<byte> bytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(bytes, value);
        bytes[15] = 9;
        return new Guid(bytes);
    }

    /// <summary>
    /// Creates a minimal animation for timing tests.
    /// </summary>
    /// <param name="frameCount">The positive number of frames.</param>
    /// <param name="isLooping">Whether the animation loops.</param>
    /// <returns>The initialized animation.</returns>
    private static GameSpriteAnimation CreateAnimation(int frameCount, bool isLooping)
    {
        GameSpriteFrame[] frames = Enumerable.Range(0, frameCount)
            .Select(index => new GameSpriteFrame(
                index,
                new Rectangle(0, 0, 1, 1),
                0,
                0,
                [],
                [],
                GameSpritePaletteBinding.LpkDefault,
                ["test-palette"]))
            .ToArray();
        return new GameSpriteAnimation(
            index: 0,
            sequenceOffset: 0,
            timingRaw: EntityAnimationFrameResolver.MobdReferenceTimingValue << 8,
            terminator: isLooping ? -1 : 0,
            frames);
    }

    /// <summary>
    /// Creates an oil patch with a specified persistent identifier.
    /// </summary>
    /// <param name="id">The identifier used to derive its initial frame.</param>
    /// <returns>The initialized oil patch.</returns>
    private static OilPatch CreateOilPatch(Guid id)
    {
        var oilPatch = new OilPatch(FixedVector2.Zero, 0, 16);
        oilPatch.RestorePersistentState(id);
        return oilPatch;
    }
}
