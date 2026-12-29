/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Combat;
using GameCoreLib.Effects;
using GameCoreLib.Entity;
using GameCoreLib.Map;

namespace GameCoreLib.Render;

/// <summary>Resolves the flame and the smoke column of a burning oil source.</summary>
internal sealed class OilPatchFireRenderer
{
    /// <summary>The animation of the flame itself.</summary>
    private const int FireAnimationIndex = 19;

    /// <summary>The animation of the smoke column standing in the flame.</summary>
    private const int SmokeAnimationIndex = 11;

    /// <summary>The height the flame burns at.</summary>
    private const int FireHeightInPixels = 0;

    /// <summary>The height the smoke column is drawn at.</summary>
    private const int SmokeHeightInPixels = -1;

    private readonly List<EntityEffectSprite> _effects = [];

    /// <summary>Resolves the flame and smoke of every burning oil source.</summary>
    /// <param name="level">The level whose sources are alight.</param>
    /// <param name="animationElapsedTime">The monotonic presentation time, or null when paused.</param>
    /// <returns>The effects to draw, smoke before flame per source. The list is reused.</returns>
    internal IReadOnlyList<EntityEffectSprite> Resolve(
        GameLevel level,
        TimeSpan? animationElapsedTime)
    {
        ArgumentNullException.ThrowIfNull(level);
        TimeSpan elapsedTime = animationElapsedTime ?? TimeSpan.Zero;
        _effects.Clear();
        foreach (OilPatch oilPatch in level.Map.Entities.OfType<OilPatch>())
        {
            if (!oilPatch.IsBurning)
            {
                continue;
            }

            var random = new DeterministicRandom(
                DeterministicRandom.CreateSeed(level.Map.RandomSeed, oilPatch.Id));
            // Draw the smoke before the flame so the flame remains visible.
            EntityEffectSprite fire = Create(oilPatch, FireAnimationIndex, ref random, elapsedTime);
            _effects.Add(Create(oilPatch, SmokeAnimationIndex, ref random, elapsedTime));
            _effects.Add(fire);
        }

        return _effects;
    }

    /// <summary>Resolves one of the two sprites of a burning source.</summary>
    /// <param name="oilPatch">The burning source.</param>
    /// <param name="animationIndex">The flame or the smoke animation.</param>
    /// <param name="random">The stream supplying the animation phase.</param>
    /// <param name="elapsedTime">The monotonic presentation time.</param>
    /// <returns>The resolved effect sprite.</returns>
    /// <remarks>
    /// The source anchor is the corner where the four tiles of its footprint meet, so the fire
    /// sits in the middle of the source without an offset of its own.
    /// </remarks>
    private static EntityEffectSprite Create(
        OilPatch oilPatch,
        int animationIndex,
        ref DeterministicRandom random,
        TimeSpan elapsedTime) => EntityEffectSprite.CreateLooping(
            oilPatch,
            EffectFactory.DebrisSpriteId,
            animationIndex,
            oilPatch.Position.ToVector2(),
            animationIndex == FireAnimationIndex ? FireHeightInPixels : SmokeHeightInPixels,
            ref random,
            elapsedTime);
}
