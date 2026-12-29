/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Effects;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Render;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies the flame and smoke column a burning oil source carries.</summary>
public sealed class OilPatchFireRendererTests
{
    /// <summary>An oil source that is not alight shows nothing.</summary>
    [Fact]
    public void UnlitSourceShowsNothing()
    {
        (GameLevel level, OilPatch oilPatch) = CreateLevel();

        Assert.False(oilPatch.IsBurning);
        Assert.Empty(Resolve(level, TimeSpan.Zero));
    }

    /// <summary>A burning source shows its smoke column and the flame standing in it.</summary>
    [Fact]
    public void BurningSourceShowsSmokeAndFlameOverIt()
    {
        (GameLevel level, OilPatch oilPatch) = CreateLevel();
        oilPatch.Ignite();

        IReadOnlyList<EntityEffectSprite> effects = Resolve(level, TimeSpan.Zero);

        Assert.Equal(2, effects.Count);
        Assert.All(effects, effect =>
        {
            Assert.Equal(EffectFactory.DebrisSpriteId, effect.SpriteId);
            Assert.Equal(oilPatch.Position.ToVector2(), effect.WorldPosition);
        });

        // The smoke comes first so that the flame is drawn over it, not behind it.
        Assert.Equal(11, effects[0].AnimationIndex);
        Assert.Equal(19, effects[1].AnimationIndex);

        Assert.Equal(effects[1].HeightInPixels - 1, effects[0].HeightInPixels);
    }

    /// <summary>Neither sprite ever moves or changes its animation.</summary>
    [Fact]
    public void FireStaysWhereItIs()
    {
        (GameLevel level, OilPatch oilPatch) = CreateLevel();
        oilPatch.Ignite();
        EntityEffectSprite[] first = Resolve(level, TimeSpan.Zero).ToArray();

        for (double second = 0.05; second <= 20.0; second += 0.05)
        {
            IReadOnlyList<EntityEffectSprite> current = Resolve(level, TimeSpan.FromSeconds(second));

            Assert.Equal(first.Length, current.Count);
            for (int index = 0; index < first.Length; index++)
            {
                Assert.Equal(first[index].AnimationIndex, current[index].AnimationIndex);
                Assert.Equal(first[index].WorldPosition, current[index].WorldPosition);
            }
        }
    }

    /// <summary>Both animations loop instead of ending on their last frame.</summary>
    [Fact]
    public void AnimationsLoopWithinTheirFrameCount()
    {
        (GameLevel level, OilPatch oilPatch) = CreateLevel();
        oilPatch.Ignite();
        var flameFrames = new HashSet<int>();

        for (double second = 0.0; second <= 20.0; second += 0.05)
        {
            IReadOnlyList<EntityEffectSprite> effects = Resolve(level, TimeSpan.FromSeconds(second));
            foreach (EntityEffectSprite effect in effects)
            {
                (int frameCount, _) = EffectAnimationTable.Get(effect.SpriteId, effect.AnimationIndex);
                Assert.InRange(effect.FrameIndex, 0, frameCount - 1);
            }

            flameFrames.Add(effects[1].FrameIndex);
        }

        (int flameFrameCount, _) = EffectAnimationTable.Get(EffectFactory.DebrisSpriteId, 19);
        Assert.Equal(flameFrameCount, flameFrames.Count);
    }

    /// <summary>A source that was put out shows nothing again.</summary>
    [Fact]
    public void ExtinguishedSourceShowsNothing()
    {
        (GameLevel level, OilPatch oilPatch) = CreateLevel();
        oilPatch.Ignite();

        Assert.NotEmpty(Resolve(level, TimeSpan.Zero));

        oilPatch.Extinguish();

        Assert.Empty(Resolve(level, TimeSpan.Zero));
    }

    /// <summary>Resolves the effects of one level at a presentation time.</summary>
    private static IReadOnlyList<EntityEffectSprite> Resolve(GameLevel level, TimeSpan elapsedTime) =>
        new OilPatchFireRenderer().Resolve(level, elapsedTime);

    /// <summary>Creates a level with one oil source and its owner.</summary>
    private static (GameLevel Level, OilPatch OilPatch) CreateLevel()
    {
        var map = new GameMap(32, 32);
        map.AssignRandomSeed(4711);
        var level = new GameLevel(map);
        level.AddPlayer(new GamePlayer(0, GameSpriteFaction.None, colorIndex: 0));
        var oilPatch = new OilPatch(
            FixedVector2.FromPixels(256, 256),
            ownerId: 0,
            spriteId: 16);
        map.AddEntity(oilPatch);
        return (level, oilPatch);
    }
}
