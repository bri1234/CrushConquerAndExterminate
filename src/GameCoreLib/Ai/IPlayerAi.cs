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

namespace GameCoreLib.Ai;

/// <summary>
/// A computer player that turns the current match situation into commands.
/// </summary>
/// <remarks>
/// <para>
/// Implementations run on the host alone and never touch the simulation. Everything they decide
/// leaves through <see cref="AiCommandIssuer"/> and enters the same tick batch as a human
/// player's commands, which is what keeps every peer in step. An implementation is therefore
/// free to use hash sets, floating point, or its own random source.
/// </para>
/// <para>
/// <see cref="Think"/> must not throw over the <em>match</em>. A situation an implementation
/// cannot handle is a situation in which it does nothing and returns; it never reports a
/// judgement it got wrong as an exception. A violated argument contract is the exception to
/// that, because a view or a command sink belonging to another slot is a host defect rather than
/// a situation, and letting it pass would spend a foreign player's command budget. Either way
/// <see cref="AiDirector"/> records the failure and continues with the next player.
/// </para>
/// </remarks>
public interface IPlayerAi
{
    /// <summary>Gets the player slot this instance controls.</summary>
    int PlayerId
    {
        get;
    }

    /// <summary>Gets the decision rate and command budget derived from the lobby skill.</summary>
    AiSkillProfile Profile
    {
        get;
    }

    /// <summary>
    /// Prepares the match once before the first decision, for work too large for a decision.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The host calls this through <see cref="AiDirector.Prepare"/> right after it has created the
    /// computer players, before the first tick is applied. Expensive planning, such as a build order
    /// for the start conditions, belongs here: its time falls into loading rather than into a tick,
    /// and its result is ready before the first decision, whatever the machine speed.
    /// </para>
    /// <para>
    /// The match need not be at its start. A host resuming a restored match creates new computer
    /// players and prepares them in the running match. Nothing can be commanded here; the first
    /// commands follow in <see cref="Think"/>. The same failure rules as for <see cref="Think"/> apply.
    /// The default does nothing.
    /// </para>
    /// </remarks>
    /// <param name="world">
    /// The read-only match situation from this player's perspective, valid only for this
    /// synchronous call under the same rules as in <see cref="Think"/>.
    /// </param>
    void Prepare(AiWorldView world)
    {
    }

    /// <summary>
    /// Decides what to do in the current situation.
    /// </summary>
    /// <param name="world">
    /// The read-only match situation from this player's perspective. Its live-backed query
    /// services are valid only for this synchronous call and must not be retained or shared with
    /// another thread. Immutable observations and query results may be retained.
    /// </param>
    /// <param name="commands">
    /// The command sink for this decision, limited by the profile budget and valid only for this
    /// synchronous call.
    /// </param>
    void Think(AiWorldView world, AiCommandIssuer commands);
}
