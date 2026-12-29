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

using GameApp.Saves;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies how a save the player asked for is named.
/// </summary>
public sealed class SaveGameLabelTests
{
    /// <summary>
    /// Names a manual save after the map and the clock time it was made at.
    /// </summary>
    /// <remarks>
    /// The time of day is what a player remembers about a save they made deliberately. The
    /// elapsed match time belongs to automatic saves, where nobody chose the moment.
    /// </remarks>
    [Fact]
    public void ManualLabelCarriesTheClockTime()
    {
        string label = MatchSaveController.CreateManualLabel(
            "MLTI_02",
            new DateTimeOffset(2026, 8, 29, 21, 4, 7, TimeSpan.FromHours(2)));

        Assert.Equal("MLTI_02 21:04:07", label);
    }

    /// <summary>
    /// Uses the local time exactly as given, without converting it.
    /// </summary>
    /// <remarks>
    /// The header stores the save time in UTC, so the label has to show the player's own clock
    /// rather than repeating what the list already renders from the header.
    /// </remarks>
    [Fact]
    public void ManualLabelDoesNotConvertToUtc()
    {
        string label = MatchSaveController.CreateManualLabel(
            "MLTI_02",
            new DateTimeOffset(2026, 8, 29, 0, 30, 0, TimeSpan.FromHours(2)));

        Assert.Equal("MLTI_02 00:30:00", label);
    }

    /// <summary>
    /// Produces a label the save format accepts.
    /// </summary>
    [Fact]
    public void ManualLabelFitsTheSaveFormat()
    {
        string label = MatchSaveController.CreateManualLabel(
            new string('M', 40),
            DateTimeOffset.Now);

        Assert.InRange(label.Length, 1, GameSaveCodec.MaximumLabelLength);
    }

    /// <summary>
    /// Refuses to build a label without a map.
    /// </summary>
    [Fact]
    public void ManualLabelNeedsAMap()
    {
        Assert.Throws<ArgumentException>(
            () => MatchSaveController.CreateManualLabel("  ", DateTimeOffset.Now));
    }
}
