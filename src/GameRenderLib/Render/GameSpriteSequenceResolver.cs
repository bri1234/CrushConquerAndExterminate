/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Render;

/// <summary>Resolves an exact raw MOBD selector without rounding it to an animation index.</summary>
internal static class GameSpriteSequenceResolver
{
    /// <summary>Resolves the containing animation and selector-relative start frame.</summary>
    /// <param name="sprite">The sprite containing the raw selector.</param>
    /// <param name="selector">The non-negative selector relative to the MOBD sprite root.</param>
    /// <returns>The containing animation and exact first frame.</returns>
    internal static (GameSpriteAnimation Animation, int StartFrameIndex) Resolve(
        GameSprite sprite,
        int selector)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        ArgumentOutOfRangeException.ThrowIfNegative(selector);

        GameSpriteAnimation? selected = null;
        int selectedFrameIndex = 0;
        foreach (GameSpriteAnimation animation in sprite.Animations)
        {
            int relativeOffset = selector - animation.SequenceOffset;
            if (relativeOffset < 0 || relativeOffset % sizeof(int) != 0)
            {
                continue;
            }

            int frameIndex = relativeOffset / sizeof(int);
            if ((uint)frameIndex < (uint)animation.Frames.Count &&
                (selected is null || animation.SequenceOffset > selected.SequenceOffset))
            {
                selected = animation;
                selectedFrameIndex = frameIndex;
            }
        }

        if (selected is not null)
        {
            return (selected, selectedFrameIndex);
        }

        throw new KeyNotFoundException(
            $"Sprite {sprite.Id} contains no sequence entry at raw selector 0x{selector:X}.");
    }
}
