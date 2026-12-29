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
using GameCoreLib.LevelFiles;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies deterministic oil-source content and persistence.
/// </summary>
public sealed class OilPatchTests
{
    /// <summary>
    /// Aligns an oil source to the containing tile boundary used by its even footprint.
    /// </summary>
    [Fact]
    public void PositionIsAlignedToTileGrid()
    {
        var oilPatch = new OilPatch(
            FixedVector2.FromPixels(7 * MapTile.WidthInPixels + 24, 7 * MapTile.HeightInPixels + 24),
            ownerId: 0,
            spriteId: 16);

        Assert.Equal(
            FixedVector2.FromPixels(7 * MapTile.WidthInPixels, 7 * MapTile.HeightInPixels),
            oilPatch.Position);
        Assert.Equal(new Point(7, 7), oilPatch.AnchorCell);
    }

    /// <summary>
    /// Defines the supported oil amounts and validates restored values.
    /// </summary>
    [Fact]
    public void OilContentUsesFixedMaximum()
    {
        var oilPatch = new OilPatch(FixedVector2.Zero, ownerId: 0, spriteId: 16);

        Assert.Equal(100_000, OilPatch.MaximumOilContent);
        Assert.Equal(2, OilPatch.FootprintSizeInTiles);
        Assert.Equal(new Rectangle(-1, -1, 2, 2), oilPatch.GetFootprintBounds());
        Assert.Equal(OilPatch.MaximumOilContent, oilPatch.OilContent);
        Assert.Equal(25_000, OilPatch.LowOilContent);
        Assert.Equal(50_000, OilPatch.NormalOilContent);
        oilPatch.RestoreOilState(42_500, isOilUnlimited: false);
        Assert.Equal(42_500, oilPatch.OilContent);
        Assert.False(oilPatch.IsOilUnlimited);
        Assert.Throws<ArgumentOutOfRangeException>(
            () => oilPatch.RestoreOilState(-1, isOilUnlimited: false));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => oilPatch.RestoreOilState(
                OilPatch.MaximumOilContent + 1,
                isOilUnlimited: false));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => oilPatch.RestoreOilState(42_500, isOilUnlimited: true));
    }

    /// <summary>
    /// Extracts only available oil and never allows the remaining counter to become negative.
    /// </summary>
    [Fact]
    public void OilExtractionReducesRemainingContent()
    {
        var oilPatch = new OilPatch(FixedVector2.Zero, ownerId: 0, spriteId: 16);
        oilPatch.RestoreOilState(250, isOilUnlimited: false);

        Assert.Equal(100, oilPatch.ExtractOil(100));
        Assert.Equal(150, oilPatch.OilContent);
        Assert.Equal(150, oilPatch.ExtractOil(500));
        Assert.Equal(0, oilPatch.OilContent);
        Assert.Equal(0, oilPatch.ExtractOil(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => oilPatch.ExtractOil(0));
    }

    /// <summary>
    /// Uses the multiplayer option to initialize every source on the attached map.
    /// </summary>
    /// <param name="option">The selected multiplayer oil option.</param>
    /// <param name="expectedContent">The expected initial content.</param>
    /// <param name="expectedUnlimited">Whether extraction must preserve the content.</param>
    [Theory]
    [InlineData(MultiplayerOilDeposits.Low, 25_000, false)]
    [InlineData(MultiplayerOilDeposits.Normal, 50_000, false)]
    [InlineData(MultiplayerOilDeposits.High, 100_000, false)]
    [InlineData(MultiplayerOilDeposits.Unlimited, 100_000, true)]
    public void MultiplayerOilOptionInitializesSources(
        MultiplayerOilDeposits option,
        int expectedContent,
        bool expectedUnlimited)
    {
        PlayerProductionState[] players =
        [
            new(1, GameSpriteFaction.Remnants, 5000),
        ];
        LockstepGameState state = LockstepGameState.CreateInitialState(players, randomSeed: 42);
        var map = new GameMap(40, 40);
        var source = new OilPatch(FixedVector2.FromPixels(900, 900), ownerId: 0, spriteId: 16);
        map.AddEntity(source);

        state.AttachGameplayMap(
            map,
            new Dictionary<int, StartPosition>
            {
                [1] = new() { PosX = 320, PosY = 320 },
            },
            option);

        Assert.Equal(expectedContent, source.OilContent);
        Assert.Equal(expectedUnlimited, source.IsOilUnlimited);
    }

    /// <summary>
    /// Supplies oil without reducing the displayed content in unlimited matches.
    /// </summary>
    [Fact]
    public void UnlimitedOilExtractionPreservesContent()
    {
        var source = new OilPatch(FixedVector2.Zero, ownerId: 0, spriteId: 16);
        source.RestoreOilState(OilPatch.MaximumOilContent, isOilUnlimited: true);

        Assert.Equal(250, source.ExtractOil(250));
        Assert.Equal(OilPatch.MaximumOilContent, source.OilContent);
        Assert.True(source.IsOilUnlimited);
    }

    /// <summary>
    /// Round-trips the remaining oil amount through the CCE entity document.
    /// </summary>
    [Fact]
    public void OilContentRoundTripsThroughEntityDocument()
    {
        var source = new OilPatch(FixedVector2.FromPixels(320, 640), ownerId: 0, spriteId: 16);
        source.RestoreOilState(73_250, isOilUnlimited: false);

        EntityDocument document = GameLevelArchiveData.CreateEntityDocument(source);
        OilPatch restored = Assert.IsType<OilPatch>(GameLevelArchiveData.CreateEntity(document));

        Assert.Equal(73_250, document.OilContent);
        Assert.False(document.IsOilUnlimited);
        Assert.Equal(73_250, restored.OilContent);
        Assert.False(restored.IsOilUnlimited);
    }

    /// <summary>
    /// Keeps runtime oil values out of source-map entity documents.
    /// </summary>
    [Fact]
    public void SourceMapDocumentDoesNotContainOilState()
    {
        var source = new OilPatch(FixedVector2.Zero, ownerId: 0, spriteId: 16);
        source.RestoreOilState(OilPatch.MaximumOilContent, isOilUnlimited: true);

        EntityDocument document = GameLevelArchiveData.CreateEntityDocument(
            source,
            includeOilState: false);
        OilPatch restored = Assert.IsType<OilPatch>(GameLevelArchiveData.CreateEntity(
            document,
            restoreOilState: false));

        Assert.Null(document.OilContent);
        Assert.Null(document.IsOilUnlimited);
        Assert.Equal(OilPatch.MaximumOilContent, restored.OilContent);
        Assert.False(restored.IsOilUnlimited);
    }

    /// <summary>
    /// Retains the current oil state when a CCE document contains live production state.
    /// </summary>
    [Fact]
    public void RuntimeLevelDocumentRetainsOilState()
    {
        var map = new GameMap(1, 1);
        var level = new GameLevel(map);
        level.AddPlayer(new GamePlayer(0, GameSpriteFaction.None, colorIndex: 0));
        level.AddPlayer(new GamePlayer(1, GameSpriteFaction.Remnants, colorIndex: 1));
        var source = new OilPatch(FixedVector2.Zero, ownerId: 0, spriteId: 16);
        source.RestoreOilState(37_500, isOilUnlimited: false);
        map.AddEntity(source);
        level.EnableProduction();

        LevelDocument document = GameLevelArchiveData.CreateLevelDocument(level, tilesetTileCount: 1);
        GameLevel restoredLevel = GameLevelArchiveData.CreateGameLevel(document, tilesetTileCount: 1);
        OilPatch restored = Assert.Single(restoredLevel.Map.Entities.OfType<OilPatch>());

        Assert.Equal(37_500, restored.OilContent);
        Assert.False(restored.IsOilUnlimited);
    }

    /// <summary>
    /// Includes remaining oil in deterministic snapshots and state hashes.
    /// </summary>
    [Fact]
    public void OilContentParticipatesInSnapshotAndHash()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, randomSeed: 42);
        var source = new OilPatch(FixedVector2.FromPixels(320, 640), ownerId: 0, spriteId: 16);
        source.RestoreOilState(OilPatch.MaximumOilContent, isOilUnlimited: true);
        state.Map.AddEntity(source);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        OilPatch restoredSource = Assert.Single(restored.Map.Entities.OfType<OilPatch>());

        Assert.Equal(OilPatch.MaximumOilContent, restoredSource.OilContent);
        Assert.True(restoredSource.IsOilUnlimited);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
        restoredSource.RestoreOilState(OilPatch.MaximumOilContent, isOilUnlimited: false);
        Assert.NotEqual(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }
}
