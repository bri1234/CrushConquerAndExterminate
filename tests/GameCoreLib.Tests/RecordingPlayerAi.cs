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

namespace GameCoreLib.Tests;

/// <summary>
/// A computer player that records how often it was asked to decide.
/// </summary>
/// <param name="playerId">The controlled player slot.</param>
/// <param name="profile">The decision rate and command budget to report.</param>
/// <param name="onThink">An optional action performed on every decision.</param>
internal sealed class RecordingPlayerAi(
    int playerId,
    AiSkillProfile profile,
    Action<AiWorldView, AiCommandIssuer>? onThink = null) : IPlayerAi
{
    /// <summary>Gets how often this player was asked to decide.</summary>
    internal int ThinkCount
    {
        get; private set;
    }

    /// <summary>Gets how often this player was asked to prepare the match.</summary>
    internal int PrepareCount
    {
        get; private set;
    }

    /// <summary>Gets the situation of the most recent preparation.</summary>
    internal AiWorldView? PreparedWorld
    {
        get; private set;
    }

    /// <summary>Gets the situation of the most recent decision.</summary>
    internal AiWorldView? LastWorld
    {
        get; private set;
    }

    /// <inheritdoc/>
    public int PlayerId { get; } = playerId;

    /// <inheritdoc/>
    public AiSkillProfile Profile { get; } = profile;

    /// <inheritdoc/>
    public void Prepare(AiWorldView world)
    {
        PrepareCount++;
        PreparedWorld = world;
    }

    /// <inheritdoc/>
    public void Think(AiWorldView world, AiCommandIssuer commands)
    {
        ThinkCount++;
        LastWorld = world;
        onThink?.Invoke(world, commands);
    }
}
