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

using GameCoreLib.Ai;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies what one computer player learns about its slot before the first tick.
/// </summary>
public sealed class AiPlayerSetupTests
{
    /// <summary>
    /// Verifies that the start positions of the other slots are handed over.
    /// </summary>
    /// <remarks>
    /// Under fog of war a computer player sees no enemy until it has met one, so without the
    /// start positions its army would have nowhere to walk.
    /// </remarks>
    [Fact]
    public void TheStartPositionsOfEveryParticipantAreKept()
    {
        AiPlayerSetup setup = CreateSetup(new Dictionary<int, StartPosition>
        {
            [1] = new() { PosX = 100, PosY = 200 },
            [2] = new() { PosX = 900, PosY = 800 },
        });

        Assert.Equal(2, setup.StartPositions.Count);
        Assert.Equal(900, setup.StartPositions[2].PosX);
        Assert.Equal(800, setup.StartPositions[2].PosY);
    }

    /// <summary>
    /// Verifies that the controlled slot's own position is always part of the list.
    /// </summary>
    [Fact]
    public void TheOwnStartPositionIsAlwaysKnown()
    {
        AiPlayerSetup setup = CreateSetup(startPositions: null);

        StartPosition own = Assert.Contains(1, setup.StartPositions);
        Assert.Equal(100, own.PosX);
        Assert.Equal(200, own.PosY);
    }

    /// <summary>
    /// Verifies that the controlled slot's own position wins over a contradicting entry.
    /// </summary>
    /// <remarks>
    /// The single position is the one the starting force was actually created at, so it is the
    /// one that has to survive.
    /// </remarks>
    [Fact]
    public void TheOwnPositionWinsOverTheList()
    {
        AiPlayerSetup setup = CreateSetup(new Dictionary<int, StartPosition>
        {
            [1] = new() { PosX = 500, PosY = 500 },
        });

        Assert.Equal(100, setup.StartPositions[1].PosX);
        Assert.Equal(200, setup.StartPositions[1].PosY);
    }

    /// <summary>
    /// Creates a setup of slot one standing at a known position.
    /// </summary>
    /// <param name="startPositions">The start positions of all participating slots.</param>
    /// <returns>The computer-player setup.</returns>
    private static AiPlayerSetup CreateSetup(
        IReadOnlyDictionary<int, StartPosition>? startPositions) =>
        new(
            playerId: 1,
            GameSpriteFaction.Remnants,
            MultiplayerAiSkill.Normal,
            new StartPosition { PosX = 100, PosY = 200 },
            randomSeed: 42,
            startPositions);
}
