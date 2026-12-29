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

using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies player-color and rendering-role palette selection.</summary>
public sealed class GameSpritePaletteSelectionTests
{
    /// <summary>Checks the palette sources for representative game objects.</summary>
    [Theory]
    [InlineData(216, GameSpritePaletteBinding.SpriteT)]
    [InlineData(64, GameSpritePaletteBinding.SpriteT)]
    [InlineData(142, GameSpritePaletteBinding.SpriteT)]
    [InlineData(230, GameSpritePaletteBinding.LpkPlayerColor)]
    [InlineData(180, GameSpritePaletteBinding.LpkPlayerColor)]
    [InlineData(188, GameSpritePaletteBinding.SpriteB)]
    public void PrimaryPaletteFollowsOriginalObjectDefinition(
        int spriteId,
        GameSpritePaletteBinding expected)
    {
        Assert.Equal(expected, GameSpritePaletteRuleCatalog.GetPrimaryBinding(spriteId));
    }

    /// <summary>Every producible infantry definition uses the external team palette.</summary>
    [Fact]
    public void ProducibleInfantryUsesSpriteTPalette()
    {
        foreach (UnitDefinition definition in UnitDefinitionCatalog.All.Where(
                     definition => definition.Kind == ProductionProductKind.Infantry))
        {
            Assert.Equal(GameSpritePaletteBinding.SpriteT,
                GameSpritePaletteRuleCatalog.GetPrimaryBinding(definition.SpriteId));
        }
    }

    /// <summary>The special ashborn building has a faction despite its low sprite ID.</summary>
    [Fact]
    public void AshbornAltarHasAshbornFaction()
    {
        Assert.Equal(GameSpriteFaction.Ashborn, SpriteClassifier.ClassifyFaction(23));
    }

    /// <summary>Checks sprites whose normal object and effect uses differ.</summary>
    [Theory]
    [InlineData(60, GameSpritePaletteRole.Effect, GameSpritePaletteBinding.LpkDefault)]
    [InlineData(63, GameSpritePaletteRole.Effect, GameSpritePaletteBinding.LpkDefault)]
    [InlineData(215, GameSpritePaletteRole.Effect, GameSpritePaletteBinding.LpkDefault)]
    public void AlternatePaletteFollowsRenderRole(
        int spriteId,
        GameSpritePaletteRole role,
        GameSpritePaletteBinding expected)
    {
        Assert.Equal(expected, GameSpritePaletteRuleCatalog.GetAlternateBinding(spriteId, role));
    }

    /// <summary>Uses the owner's faction for sprites with no fixed faction of their own.</summary>
    [Fact]
    public void FactionlessSpriteSelectsExternalPaletteFromOwner()
    {
        string[] paletteIds =
        [
            .. new[]
            {
                GameSpriteFaction.Remnants,
                GameSpriteFaction.Ashborn,
                GameSpriteFaction.Mechanoids,
            }.SelectMany(faction => Enumerable.Range(0, GameRules.PlayerColorCount)
                .Select(color => $"spritet/{faction}/{color}")),
        ];
        var selection = new GameSpritePaletteSelection(
            GameSpritePaletteRole.Primary,
            GameSpritePaletteBinding.SpriteT,
            paletteIds);

        Assert.Equal("spritet/Remnants/2",
            selection.GetPaletteId(2, GameSpriteFaction.Remnants));
        Assert.Equal("spritet/Ashborn/2",
            selection.GetPaletteId(2, GameSpriteFaction.Ashborn));
        Assert.Equal("spritet/Mechanoids/2",
            selection.GetPaletteId(2, GameSpriteFaction.Mechanoids));
    }

    /// <summary>Preserves the selectable player palettes and fixed effect palette in CCS.</summary>
    [Fact]
    public void RolePalettesRoundTripThroughCcs()
    {
        string[] playerPaletteIds = Enumerable.Range(0, GameRules.PlayerColorCount)
            .Select(color => $"spritet/remnants/{color}")
            .ToArray();
        var frame = new GameSpriteFrame(
            0,
            new Rectangle(0, 0, 1, 1),
            0,
            0,
            [],
            [],
            [
                new GameSpritePaletteSelection(
                    GameSpritePaletteRole.Primary,
                    GameSpritePaletteBinding.SpriteT,
                    playerPaletteIds),
                new GameSpritePaletteSelection(
                    GameSpritePaletteRole.Effect,
                    GameSpritePaletteBinding.LpkDefault,
                    ["local/215/source"]),
            ]);
        var sprite = new GameSpriteData(
            215,
            "215",
            GameSpriteCategory.Other,
            GameSpriteFaction.Remnants,
            1,
            1,
            PngWriter.WriteGrayscale8(1, 1, [1]),
            [new GameSpriteAnimation(0, 0, 0, 0, [frame])],
            []);
        GameSpritePalette[] palettes =
        [
            .. Enumerable.Range(0, GameRules.PlayerColorCount).Select(color =>
                new GameSpritePalette(playerPaletteIds[color], "spritet",
                    GameSpriteFaction.Remnants, color, new uint[256])),
            new GameSpritePalette("local/215/source", "local/215",
                GameSpriteFaction.Remnants, null, new uint[256]),
        ];
        var data = new GameSpriteArchiveData([sprite], palettes, [], [], []);
        using var archive = new MemoryStream();

        GameSpriteArchiveSaver.Save(archive, data);
        archive.Position = 0;
        GameSpriteArchiveData restored = GameSpriteArchiveLoader.ReadArchiveData(archive);
        GameSpriteData restoredSprite = Assert.Single(restored.Sprites);
        GameSpriteAnimation restoredAnimation = Assert.Single(restoredSprite.Animations);
        GameSpriteFrame restoredFrame = Assert.Single(restoredAnimation.Frames);

        Assert.Equal(playerPaletteIds[0], restoredFrame.GetPaletteId(0));
        Assert.Equal(playerPaletteIds[3], restoredFrame.GetPaletteId(3));
        Assert.Equal("local/215/source",
            restoredFrame.GetPaletteId(3, GameSpritePaletteRole.Effect));
    }
}
