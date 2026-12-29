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

using GameAssetFormatsLib.MobdFormat;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the direct palette-indexed runtime sprite path.
/// </summary>
public sealed class IndexedGameSpriteTests
{
    /// <summary>
    /// Converts direct palette indices without requiring a PNG texture or graphics device.
    /// </summary>
    [Fact]
    public void DirectIndicesConvertToPaletteColors()
    {
        GameSpriteFrame frame = CreateFrame(2, 1);
        GameSpritePalette palette = CreatePalette();
        var sprite = new GameSprite(
            7,
            "test",
            GameSpriteCategory.Other,
            GameSpriteFaction.None,
            [new GameSpriteAnimation(0, 0, 0, 0, [frame])],
            [],
            new Dictionary<GameSpriteFrame, ReadOnlyMemory<byte>>
            {
                [frame] = new byte[] { 1, 2 },
            });

        Color[] colors = sprite.CreateColoredPixels(frame, palette);

        Assert.Null(sprite.Texture);
        Assert.Equal(new Color(255, 0, 0, 255), colors[0]);
        Assert.Equal(new Color(0, 255, 0, 255), colors[1]);
    }

    /// <summary>
    /// Uses the shared decoded buffer as the cache identity of repeated LPK frames.
    /// </summary>
    [Fact]
    public void RepeatedFramesSharePixelSourceIdentity()
    {
        GameSpriteFrame firstFrame = CreateFrame(1, 1);
        GameSpriteFrame secondFrame = CreateFrame(1, 1);
        byte[] sharedPixels = [3];
        var sprite = new GameSprite(
            8,
            "test",
            GameSpriteCategory.Other,
            GameSpriteFaction.None,
            [new GameSpriteAnimation(0, 0, 0, 0, [firstFrame, secondFrame])],
            [],
            new Dictionary<GameSpriteFrame, ReadOnlyMemory<byte>>
            {
                [firstFrame] = sharedPixels,
                [secondFrame] = sharedPixels,
            });

        Assert.Equal(sprite.GetPixelSourceKey(firstFrame), sprite.GetPixelSourceKey(secondFrame));
    }

    /// <summary>
    /// Rejects direct runtime buffers when the caller explicitly requests CCS serialization.
    /// </summary>
    [Fact]
    public void DirectIndicesCannotBeSavedAsCcsWithoutPngConversion()
    {
        GameSpriteFrame frame = CreateFrame(1, 1);
        GameSpritePalette palette = CreatePalette();
        var sprite = new GameSpriteData(
            9,
            "test",
            GameSpriteCategory.Other,
            GameSpriteFaction.None,
            [new GameSpriteAnimation(0, 0, 0, 0, [frame])],
            [],
            new Dictionary<GameSpriteFrame, ReadOnlyMemory<byte>> { [frame] = new byte[] { 0 } });
        var data = new GameSpriteArchiveData([sprite], [palette], [], [], []);
        using var destination = new MemoryStream();

        InvalidDataException exception = Assert.Throws<InvalidDataException>(
            () => GameSpriteArchiveSaver.Save(destination, data));

        Assert.Contains("PNG conversion", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Reuses a decoded MOBD image buffer for repeated image pointers and flags.
    /// </summary>
    [Fact]
    public void MobdResourceCacheSharesDecodedImageBuffers()
    {
        byte[] data =
        [
            2, 0, 0, 0,
            1, 0, 0, 0,
            4, 5,
        ];
        var cache = new MobdResourceCache();
        var first = new MobdImage(0, 0, 0, Faction.None);
        var second = new MobdImage(0, 1, 0, Faction.None);

        first.Read(data, 0, 0, cache);
        second.Read(data, 0, 0, cache);

        Assert.True(first.Pixels.Equals(second.Pixels));
        Assert.Equal(new byte[] { 4, 5 }, second.Pixels.ToArray());
    }

    /// <summary>Creates one frame using the test palette.</summary>
    /// <param name="width">The frame width.</param>
    /// <param name="height">The frame height.</param>
    /// <returns>The frame metadata.</returns>
    private static GameSpriteFrame CreateFrame(int width, int height) =>
        new(
            0,
            new Rectangle(0, 0, width, height),
            0,
            0,
            [],
            [],
            GameSpritePaletteBinding.LpkDefault,
            ["local/test"]);

    /// <summary>Creates a palette containing transparent, red, and green entries.</summary>
    /// <returns>The test palette.</returns>
    private static GameSpritePalette CreatePalette()
    {
        var colors = new uint[256];
        colors[1] = 0xFFFF0000;
        colors[2] = 0xFF00FF00;
        return new GameSpritePalette(
            "local/test",
            "local/test",
            GameSpriteFaction.None,
            null,
            colors);
    }
}
