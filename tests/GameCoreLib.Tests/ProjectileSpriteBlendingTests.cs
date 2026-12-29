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

using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Numerics;
using GameCoreLib.Render;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies additive projectile selection and its premultiplied-alpha pixel encoding.</summary>
public sealed class ProjectileSpriteBlendingTests
{
    /// <summary>Uses the weapon flag rather than a sprite ID shared by several weapons.</summary>
    [Theory]
    [InlineData(55, true)] // Pod cannon, sprite 100.
    [InlineData(43, false)] // Another weapon using sprite 100.
    [InlineData(7, false)]
    [InlineData(87, true)]
    public void FlightBlendingFollowsWeaponFlag(int weaponId, bool expected)
    {
        WeaponDefinition weapon = WeaponCatalog.Get(weaponId);
        var projectile = new Projectile(
            FixedVector2.Zero, 1, weapon.FlightSpriteId, weaponId, Guid.NewGuid(),
            Guid.Empty, FixedVector2.FromPixels(100, 0), new int[5]);

        Assert.Equal(expected, EntityRenderer.UsesAdditiveFlightSprite(projectile));
    }

    /// <summary>Does not infer an effect's blend mode from its source weapon or sprite ID.</summary>
    [Fact]
    public void FlightFlagDoesNotChangeOtherEntities()
    {
        var effect = new VisualEffectEntity(FixedVector2.Zero, 1, 100, 0, 8)
        {
            SourceWeaponId = 55,
        };

        Assert.False(EntityRenderer.UsesAdditiveFlightSprite(effect));
    }

    /// <summary>Preserves the terrain under the dark pod-cannon edge and clamps bright light.</summary>
    [Fact]
    public void AdditivePixelsKeepBackgroundAndAddLight()
    {
        (GameSprite sprite, GameSpriteFrame frame, GameSpritePalette palette) = CreateSprite();
        Color[] pixels = sprite.CreateColoredPixels(frame, palette, additive: true);
        var background = new Color(80, 100, 120);

        Assert.Equal(background, BlendOver(pixels[0], background));
        Assert.Equal(new Color(80, 108, 120), BlendOver(pixels[1], background));
        Assert.Equal(Color.White, BlendOver(pixels[2], background));
    }

    /// <summary>Keeps normal copies opaque even after requesting an additive copy of the same frame.</summary>
    [Fact]
    public void AdditiveConversionDoesNotChangePaletteOrNormalPixels()
    {
        (GameSprite sprite, GameSpriteFrame frame, GameSpritePalette palette) = CreateSprite();
        sprite.CreateColoredPixels(frame, palette, additive: true);
        Color[] normal = sprite.CreateColoredPixels(frame, palette);

        Assert.Equal(Color.Transparent, normal[0]);
        Assert.Equal(new Color(0, 8, 0), normal[1]);
        Assert.Equal(palette.GetColor(2), normal[2]);
        Assert.Equal(new Color(0, 8, 0), palette.GetColor(1));
    }

    /// <summary>Evaluates MonoGame's default premultiplied-alpha blend equation.</summary>
    /// <param name="source">The source color emitted by the texture.</param>
    /// <param name="background">The existing opaque terrain color.</param>
    /// <returns>The resulting opaque framebuffer color.</returns>
    private static Color BlendOver(Color source, Color background)
    {
        int remaining = 255 - source.A;
        return new Color(
            Math.Min(255, source.R + background.R * remaining / 255),
            Math.Min(255, source.G + background.G * remaining / 255),
            Math.Min(255, source.B + background.B * remaining / 255));
    }

    /// <summary>Creates transparent, dark pod-edge, and bright core pixels using a local palette.</summary>
    /// <returns>The indexed sprite, its frame, and its palette.</returns>
    private static (GameSprite Sprite, GameSpriteFrame Frame, GameSpritePalette Palette) CreateSprite()
    {
        var frame = new GameSpriteFrame(0, new Rectangle(0, 0, 3, 1), 0, 0, [], [],
            GameSpritePaletteBinding.LpkDefault, ["pod/test"]);
        var colors = new uint[256];
        colors[1] = 0xFF000800;
        colors[2] = 0xFFF0F8F0;
        var palette = new GameSpritePalette("pod/test", "pod/test", GameSpriteFaction.None, null, colors);
        var sprite = new GameSprite(100, "pod", GameSpriteCategory.Other, GameSpriteFaction.None,
            [new GameSpriteAnimation(0, 0, 0, -1, [frame])], [],
            new Dictionary<GameSpriteFrame, ReadOnlyMemory<byte>> { [frame] = new byte[] { 0, 1, 2 } });
        return (sprite, frame, palette);
    }
}
