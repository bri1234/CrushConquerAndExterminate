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

using GameAssetFormatsLib;
using GameAssetFormatsLib.MobdFormat;

namespace GameCoreLib.SpriteFiles;

/// <summary>
/// Packs all frames of one MOBD sprite into one PNG sprite sheet.
/// </summary>
internal static class SpriteSheetBuilder
{
    private const int FramePadding = 1;

    /// <summary>Builds one sprite sheet preserving the palette indices.</summary>
    /// <param name="sprite">The source MOBD sprite.</param>
    /// <param name="maximumDimension">The largest permitted sheet dimension.</param>
    /// <returns>The encoded PNG and frame placements.</returns>
    internal static (
        int Width,
        int Height,
        byte[] PngData,
        IReadOnlyDictionary<(int AnimationListIndex, int FrameIndex), Rectangle> FrameRectangles) Build(
        MobdSprite sprite,
        int maximumDimension)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumDimension);

        if (sprite.AnimationList.Count == 0)
        {
            throw new InvalidDataException($"Sprite {sprite.SpriteId} does not contain animations.");
        }

        IReadOnlyDictionary<(int AnimationListIndex, int FrameIndex), Rectangle> placements =
            LayoutAnimations(sprite, maximumDimension, out int width, out int height);
        byte[] pngData = BuildIndexPng(sprite.AnimationList, placements, width, height);

        return (width, height, pngData, placements);
    }

    /// <summary>
    /// Places each animation in its own row and its frames from left to right.
    /// </summary>
    /// <param name="sprite">The source sprite containing the ordered animations.</param>
    /// <param name="maximumDimension">The largest permitted sheet dimension.</param>
    /// <param name="width">Receives the used sheet width.</param>
    /// <param name="height">Receives the used sheet height.</param>
    /// <returns>The placement rectangle for every animation-frame occurrence.</returns>
    private static IReadOnlyDictionary<(int AnimationListIndex, int FrameIndex), Rectangle> LayoutAnimations(
        MobdSprite sprite,
        int maximumDimension,
        out int width,
        out int height)
    {
        var placements = new Dictionary<(int AnimationListIndex, int FrameIndex), Rectangle>();
        width = 0;
        int y = 0;

        for (int animationListIndex = 0;
             animationListIndex < sprite.AnimationList.Count;
             animationListIndex++)
        {
            MobdAnimation animation = sprite.AnimationList[animationListIndex];
            if (animation.FrameList.Count == 0)
            {
                throw new InvalidDataException(
                    $"Animation {animation.AnimationIndex} of sprite {sprite.SpriteId} contains no frames.");
            }

            if (animationListIndex > 0)
            {
                if (y >= maximumDimension)
                {
                    throw new InvalidDataException(
                        $"The animation rows of sprite {sprite.SpriteId} exceed " +
                        $"the maximum sheet height of {maximumDimension} pixels.");
                }

                y += FramePadding;
            }

            int rowHeight = animation.FrameList.Max(frame => frame.Image.Height);
            if (rowHeight > maximumDimension - y)
            {
                throw new InvalidDataException(
                    $"The animation rows of sprite {sprite.SpriteId} exceed " +
                    $"the maximum sheet height of {maximumDimension} pixels.");
            }

            int x = 0;
            for (int frameIndex = 0; frameIndex < animation.FrameList.Count; frameIndex++)
            {
                MobdFrame frame = animation.FrameList[frameIndex];
                if (frameIndex > 0)
                {
                    if (x >= maximumDimension)
                    {
                        throw new InvalidDataException(
                            $"Animation {animation.AnimationIndex} of sprite {sprite.SpriteId} exceeds " +
                            $"the maximum sheet width of {maximumDimension} pixels.");
                    }

                    x += FramePadding;
                }

                if (frame.Image.Width > maximumDimension - x)
                {
                    throw new InvalidDataException(
                        $"Animation {animation.AnimationIndex} of sprite {sprite.SpriteId} exceeds " +
                        $"the maximum sheet width of {maximumDimension} pixels.");
                }

                placements.Add(
                    (animationListIndex, frameIndex),
                    new Rectangle(x, y, frame.Image.Width, frame.Image.Height));
                x += frame.Image.Width;
            }

            width = Math.Max(width, x);
            y += rowHeight;
        }

        height = y;
        return placements;
    }

    /// <summary>Builds an eight-bit grayscale PNG containing the palette indices.</summary>
    /// <param name="animations">The ordered source animations.</param>
    /// <param name="placements">The frame placements in the sheet.</param>
    /// <param name="width">The sheet width.</param>
    /// <param name="height">The sheet height.</param>
    /// <returns>The encoded PNG data.</returns>
    private static byte[] BuildIndexPng(
        IReadOnlyList<MobdAnimation> animations,
        IReadOnlyDictionary<(int AnimationListIndex, int FrameIndex), Rectangle> placements,
        int width,
        int height)
    {
        byte[] indices = new byte[checked(width * height)];
        for (int animationListIndex = 0; animationListIndex < animations.Count; animationListIndex++)
        {
            MobdAnimation animation = animations[animationListIndex];
            for (int frameIndex = 0; frameIndex < animation.FrameList.Count; frameIndex++)
            {
                MobdFrame frame = animation.FrameList[frameIndex];
                Rectangle destination = placements[(animationListIndex, frameIndex)];
                ReadOnlySpan<byte> source = frame.Image.Pixels.Span;
                for (int row = 0; row < destination.Height; row++)
                {
                    source.Slice(row * destination.Width, destination.Width)
                        .CopyTo(indices.AsSpan(
                            (destination.Y + row) * width + destination.X,
                            destination.Width));
                }
            }
        }

        return PngWriter.WriteGrayscale8(width, height, indices);
    }

}
