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
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies sprite-link CCS persistence and runtime behavior.
/// </summary>
public sealed class GameSpriteLinkTests
{
    /// <summary>
    /// Verifies that normalized relationships survive a complete CPU-side CCS roundtrip.
    /// </summary>
    [Fact]
    public void SpriteLinksRoundTripThroughCcs()
    {
        GameSpritePalette palette = CreatePalette();
        var directionalSet = new GameSpriteDirectionalAnimationSet(
            52,
            new GameSpriteDirectionalAnimationLayer(
                11,
                [new GameSpriteDirectionalAnimationBank(
                    GameSpriteDirectionalAnimationState.Move,
                    Enumerable.Repeat<int?>(0, 8))]),
            secondary: null);
        var prototypeSet = new GameSpritePrototypeAnimationSet(
            12,
            new GameSpriteDirectionalAnimationLayer(
                12,
                [new GameSpriteDirectionalAnimationBank(
                    GameSpriteDirectionalAnimationState.Normal,
                    Enumerable.Repeat<int?>(0, 16))]));
        var data = new GameSpriteArchiveData(
            [CreateValidSpriteData(11, palette.Id), CreateValidSpriteData(12, palette.Id)],
            [palette],
            [new GameSpriteLink(52, 11, 12)],
            [directionalSet],
            [prototypeSet]);
        using var archive = new MemoryStream();

        GameSpriteArchiveSaver.Save(archive, data);
        archive.Position = 0;
        GameSpriteArchiveData restored = GameSpriteArchiveLoader.ReadArchiveData(archive);

        GameSpriteLink link = Assert.Single(restored.SpriteLinks);
        Assert.Equal(52, link.DefinitionId);
        Assert.Equal(11, link.PrimarySpriteId);
        Assert.Equal(12, link.SecondarySpriteId);
        GameSpriteDirectionalAnimationSet restoredSet = Assert.Single(
            restored.DirectionalAnimationSets);
        Assert.Equal(52, restoredSet.DefinitionId);
        Assert.Equal(
            Enumerable.Repeat<int?>(0, 8),
            restoredSet.Primary.GetBank(GameSpriteDirectionalAnimationState.Move)
                .AnimationIndicesByDirection);
        GameSpritePrototypeAnimationSet restoredPrototypeSet = Assert.Single(
            restored.PrototypeAnimationSets);
        Assert.Equal(12, restoredPrototypeSet.WeaponIndex);
        Assert.Equal(12, restoredPrototypeSet.Layer.SpriteId);
    }

    /// <summary>
    /// Verifies that attaching a CCS archive initializes missing entity secondary sprite state once.
    /// </summary>
    [Fact]
    public void RuntimeArchiveInitializesMissingSecondarySpriteState()
    {
        using var archive = new GameSpriteArchive(
            new Dictionary<int, GameSprite>(),
            new Dictionary<string, GameSpritePalette>(),
            [new GameSpriteLink(52, 11, 12)],
            [],
            []);
        var entity = new Vehicle(FixedVector2.Zero, 10, 1, 0, 11)
        {
            Direction = 6,
        };

        archive.InitializeSecondarySpriteStates([entity]);

        Assert.NotNull(entity.SecondarySprite);
        Assert.Equal(12, entity.SecondarySprite.SpriteId);
        Assert.Equal(6, entity.SecondarySprite.Direction);
        Assert.Equal(-1, entity.SecondarySprite.DirectionTableIndex);

        SecondarySpriteState explicitState = new(13);
        entity.SecondarySprite = explicitState;
        archive.InitializeSecondarySpriteStates([entity]);
        Assert.Same(explicitState, entity.SecondarySprite);
    }

    /// <summary>
    /// Creates one valid single-frame sprite for CCS persistence tests.
    /// </summary>
    /// <param name="id">The sprite identifier.</param>
    /// <param name="paletteId">The frame palette identifier.</param>
    /// <returns>The valid sprite data.</returns>
    private static GameSpriteData CreateValidSpriteData(int id, string paletteId)
    {
        var frame = new GameSpriteFrame(
            0,
            new Rectangle(0, 0, 1, 1),
            0,
            0,
            [],
            [],
            GameSpritePaletteBinding.LpkDefault,
            [paletteId]);
        var animation = new GameSpriteAnimation(0, 0, 0, 0, [frame]);
        return new GameSpriteData(
            id,
            string.Empty,
            GameSpriteCategory.Other,
            GameSpriteFaction.None,
            1,
            1,
            PngWriter.WriteGrayscale8(1, 1, [0]),
            [animation],
            []);
    }

    /// <summary>
    /// Creates the default local palette used by CCS persistence tests.
    /// </summary>
    /// <returns>A valid 256-entry palette.</returns>
    private static GameSpritePalette CreatePalette()
    {
        return new GameSpritePalette(
            "local/test",
            "local/test",
            GameSpriteFaction.None,
            null,
            Enumerable.Repeat(0xFF000000u, 256));
    }
}
