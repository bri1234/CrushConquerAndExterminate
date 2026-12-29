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

namespace GameCoreLib.Multiplayer;

/// <summary>
/// Receives transient simulation events that leave no trace in the game state afterwards.
/// </summary>
/// <remarks>
/// The simulation calls the sink synchronously while it applies a tick. An implementation may
/// only read the passed values and must never change the game state, so that a match with and
/// without a sink stays identical. The sink is neither saved nor hashed.
/// </remarks>
public interface ISimulationEventSink
{
    /// <summary>
    /// Reports one command after the tick decided whether it was still valid.
    /// </summary>
    /// <param name="tick">The tick being applied.</param>
    /// <param name="command">The command in its authoritative order.</param>
    /// <param name="accepted">Whether the command passed validation and was executed.</param>
    void OnCommandApplied(int tick, GameCommand command, bool accepted);

    /// <summary>
    /// Reports hit points removed from one entity.
    /// </summary>
    /// <param name="tick">The tick being applied.</param>
    /// <param name="target">The damaged entity.</param>
    /// <param name="amount">The hit points actually removed.</param>
    /// <param name="attackerOwnerId">The player credited with the damage, when known.</param>
    /// <param name="attacker">The attacking entity, when it still exists.</param>
    void OnDamage(int tick, DamageableEntity target, int amount, int? attackerOwnerId,
        DamageableEntity? attacker);

    /// <summary>
    /// Reports an entity that damage has just destroyed.
    /// </summary>
    /// <param name="tick">The tick being applied.</param>
    /// <param name="victim">The destroyed entity.</param>
    /// <param name="cause">The visual cause of death.</param>
    /// <param name="killerOwnerId">The player credited with the kill, when known.</param>
    /// <param name="killer">The killing entity, when it still exists.</param>
    void OnDestroyed(int tick, DamageableEntity victim, EntityDeathCause cause, int? killerOwnerId,
        DamageableEntity? killer);
}
