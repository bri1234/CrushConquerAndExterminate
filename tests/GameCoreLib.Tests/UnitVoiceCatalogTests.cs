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

using GameCoreLib.Audio;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies unit voice responses by action.</summary>
public sealed class UnitVoiceCatalogTests
{
    /// <summary>
    /// Answers a selection and an order from the confirmed pools of each faction.
    /// </summary>
    /// <param name="definitionId">A representative infantry definition.</param>
    /// <param name="firstSelectionSound">The first entry of its selection pool.</param>
    /// <param name="firstOrderSound">The first entry of its order pool.</param>
    [Theory]
    [InlineData(6, 24, 19)]
    [InlineData(7, 65, 60)]
    [InlineData(8, 106, 101)]
    public void EachFactionAnswersFromItsOwnPool(
        int definitionId,
        int firstSelectionSound,
        int firstOrderSound)
    {
        Assert.True(UnitVoiceCatalog.TryGet(definitionId, out UnitVoiceProfile? profile));
        IReadOnlyList<int> selection = profile.GetSounds(UnitVoiceKind.Selected, veteranRank: 0);
        IReadOnlyList<int> order = profile.GetSounds(UnitVoiceKind.Ordered, veteranRank: 0);

        Assert.Equal(4, selection.Count);
        Assert.Equal(4, order.Count);
        Assert.Equal(
            [firstSelectionSound, firstSelectionSound + 1, firstSelectionSound + 2, firstSelectionSound + 3],
            selection);
        Assert.Equal(
            [firstOrderSound, firstOrderSound + 1, firstOrderSound + 2, firstOrderSound + 3],
            order);
    }

    /// <summary>
    /// Switches to the second pool as soon as a veteran takes part.
    /// </summary>
    [Fact]
    public void AVeteranAnswersFromTheSecondPool()
    {
        Assert.True(UnitVoiceCatalog.TryGet(6, out UnitVoiceProfile? gunner));

        Assert.Equal([24, 25, 26, 27], gunner.GetSounds(UnitVoiceKind.Selected, 0));
        Assert.Equal([36, 37, 38, 39], gunner.GetSounds(UnitVoiceKind.Selected, 1));
        Assert.Equal([36, 37, 38, 39], gunner.GetSounds(UnitVoiceKind.Selected, 2));
    }

    /// <summary>
    /// Answers an order onto an object from the third pool.
    /// </summary>
    [Fact]
    public void AnOrderOntoAnObjectUsesItsOwnPool()
    {
        Assert.True(UnitVoiceCatalog.TryGet(6, out UnitVoiceProfile? gunner));
        Assert.Equal([13, 14, 15, 16], gunner.GetSounds(UnitVoiceKind.OrderedToEntity, 0));
    }

    /// <summary>Checks the veteran response pool for Ashborn units.</summary>
    [Fact]
    public void TheAshbornVeteranPoolFollowsItsOwnFaction()
    {
        Assert.True(UnitVoiceCatalog.TryGet(6, out UnitVoiceProfile? remnant));
        Assert.True(UnitVoiceCatalog.TryGet(7, out UnitVoiceProfile? ashborn));
        Assert.True(UnitVoiceCatalog.TryGet(8, out UnitVoiceProfile? mechanoids));

        Assert.Equal([28, 29, 30], remnant.GetSounds(UnitVoiceKind.OrderedToEntity, 1));
        Assert.Equal([69, 70, 71], ashborn.GetSounds(UnitVoiceKind.OrderedToEntity, 1));
        Assert.Equal([110, 111, 112], mechanoids.GetSounds(UnitVoiceKind.OrderedToEntity, 1));
    }

    /// <summary>
    /// Answers with the single line of a beast rather than a four-entry pool.
    /// </summary>
    /// <remarks>
    /// The beasts are the only users of the sound slots 123 through 132, which exist in the
    /// Ashborn package alone.
    /// </remarks>
    [Fact]
    public void ABeastAnswersWithItsSingleLine()
    {
        Assert.True(UnitVoiceCatalog.TryGet(58, out UnitVoiceProfile? wolfBeast));
        Assert.Equal([126], wolfBeast.GetSounds(UnitVoiceKind.Selected, 0));
        Assert.Equal([125], wolfBeast.GetSounds(UnitVoiceKind.Ordered, 0));
        Assert.Equal([125], wolfBeast.GetSounds(UnitVoiceKind.OrderedToEntity, 0));
    }

    /// <summary>
    /// Leaves buildings and scenery without any spoken response.
    /// </summary>
    /// <param name="definitionId">A definition that never answers.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(75)]
    [InlineData(103)]
    public void SilentDefinitionsHaveNoProfile(int definitionId) =>
        Assert.False(UnitVoiceCatalog.TryGet(definitionId, out _));

    /// <summary>Checks the number of voice table entries.</summary>
    [Fact]
    public void TheCatalogCoversEverySpeakingDefinition() =>
        Assert.Equal(81, UnitVoiceCatalog.Count);

    /// <summary>Checks the weighting of the rare response for Mechanoids special units.</summary>
    /// <remarks>
    /// The order pool of these units has 22 entries: 141, 142, and 143 seven times each and
    /// 145 once, so the last one is heard about one time in twenty-two.
    /// </remarks>
    [Fact]
    public void TheRareSpecialLineKeepsItsOriginalWeight()
    {
        Assert.True(UnitVoiceCatalog.TryGet(149, out UnitVoiceProfile? mechanoid));
        IReadOnlyList<int> order = mechanoid.GetSounds(UnitVoiceKind.Ordered, 0);

        Assert.Equal(22, order.Count);
        Assert.Equal(7, order.Count(sound => sound == 141));
        Assert.Equal(7, order.Count(sound => sound == 142));
        Assert.Equal(7, order.Count(sound => sound == 143));
        Assert.Equal(1, order.Count(sound => sound == 145));
    }
}
