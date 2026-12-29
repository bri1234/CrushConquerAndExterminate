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

using GameApp.Audio;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies the confirmed faction-relative mappings from gameplay events to SOUN slots.
/// </summary>
public sealed class GameplaySoundIdResolverTests
{
    /// <summary>
    /// Resolves all faction-specific building and research messages.
    /// </summary>
    /// <param name="kindValue">The numeric semantic event kind.</param>
    /// <param name="remnantId">The Remnant SOUN slot.</param>
    /// <param name="ashbornId">The Ashborn SOUN slot.</param>
    /// <param name="mechanoidsId">The Mechanoids SOUN slot.</param>
    [Theory]
    [InlineData((int)GameplaySoundEventKind.BuildingCompleted, 0, 41, 82)]
    [InlineData((int)GameplaySoundEventKind.BuildingDestroyed, 1, 42, 83)]
    [InlineData((int)GameplaySoundEventKind.BuildingRecycled, 2, 43, 84)]
    [InlineData((int)GameplaySoundEventKind.ResearchStarted, 12, 53, 94)]
    [InlineData((int)GameplaySoundEventKind.ResearchPaused, 10, 51, 92)]
    [InlineData((int)GameplaySoundEventKind.ResearchCompleted, 11, 52, 93)]
    [InlineData((int)GameplaySoundEventKind.BuildingAttacked, 3, 44, 85)]
    [InlineData((int)GameplaySoundEventKind.ResourceLow, 5, 46, 87)]
    [InlineData((int)GameplaySoundEventKind.ResourceDepleted, 6, 47, 88)]
    public void FactionEventsResolveConfirmedIds(
        int kindValue,
        int remnantId,
        int ashbornId,
        int mechanoidsId)
    {
        var kind = (GameplaySoundEventKind)kindValue;
        Assert.Equal(
            remnantId,
            GameplaySoundIdResolver.Resolve(kind, GameSpriteFaction.Remnants));
        Assert.Equal(
            ashbornId,
            GameplaySoundIdResolver.Resolve(kind, GameSpriteFaction.Ashborn));
        Assert.Equal(
            mechanoidsId,
            GameplaySoundIdResolver.Resolve(kind, GameSpriteFaction.Mechanoids));
    }

    /// <summary>
    /// Keeps the common construction and UI sounds independent of faction offsets.
    /// </summary>
    [Fact]
    public void CommonEventsUseCommonIds()
    {
        foreach (GameSpriteFaction faction in new[]
                 {
                     GameSpriteFaction.Remnants,
                     GameSpriteFaction.Ashborn,
                     GameSpriteFaction.Mechanoids,
                 })
        {
            Assert.Equal(
                167,
                GameplaySoundIdResolver.Resolve(
                    GameplaySoundEventKind.ConstructionStarted,
                    faction));
        }

        Assert.Equal(165, GameplaySoundIdResolver.ValidUiSelection);
        Assert.Equal(166, GameplaySoundIdResolver.InvalidUiAction);
    }

    /// <summary>
    /// Selects the separate attack and destruction messages of the oil-extractor building type.
    /// </summary>
    /// <param name="kindValue">The numeric semantic event kind.</param>
    /// <param name="remnantId">The Remnant SOUN slot.</param>
    /// <param name="ashbornId">The Ashborn SOUN slot.</param>
    /// <param name="mechanoidsId">The Mechanoids SOUN slot.</param>
    [Theory]
    [InlineData((int)GameplaySoundEventKind.BuildingAttacked, 8, 49, 90)]
    [InlineData((int)GameplaySoundEventKind.BuildingDestroyed, 9, 50, 91)]
    public void OilExtractorEventsUseTheirOwnRow(
        int kindValue,
        int remnantId,
        int ashbornId,
        int mechanoidsId)
    {
        var kind = (GameplaySoundEventKind)kindValue;
        Assert.Equal(
            remnantId,
            GameplaySoundIdResolver.Resolve(
                kind,
                GameSpriteFaction.Remnants,
                isOilExtractor: true));
        Assert.Equal(
            ashbornId,
            GameplaySoundIdResolver.Resolve(
                kind,
                GameSpriteFaction.Ashborn,
                isOilExtractor: true));
        Assert.Equal(
            mechanoidsId,
            GameplaySoundIdResolver.Resolve(
                kind,
                GameSpriteFaction.Mechanoids,
                isOilExtractor: true));
    }

    /// <summary>
    /// Keeps every other building message independent of the extractor table.
    /// </summary>
    [Fact]
    public void OtherBuildingEventsIgnoreTheExtractorRow()
    {
        foreach (GameplaySoundEventKind kind in new[]
                 {
                     GameplaySoundEventKind.BuildingCompleted,
                     GameplaySoundEventKind.BuildingRecycled,
                 })
        {
            Assert.Equal(
                GameplaySoundIdResolver.Resolve(kind, GameSpriteFaction.Remnants),
                GameplaySoundIdResolver.Resolve(
                    kind,
                    GameSpriteFaction.Remnants,
                    isOilExtractor: true));
        }
    }
}
