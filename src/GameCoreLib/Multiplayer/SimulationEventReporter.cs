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

using GameCoreLib.Combat;
using GameCoreLib.Entity;

namespace GameCoreLib.Multiplayer;

/// <summary>
/// Forwards the transient events of one tick to an <see cref="ISimulationEventSink"/>.
/// </summary>
/// <remarks>
/// A reporter exists only while a sink is attached, so systems hold a nullable reference and
/// pay nothing when nobody listens. It binds the tick being applied and translates internal
/// damage sources into the public sink signature.
/// </remarks>
/// <param name="sink">The receiver of the events.</param>
/// <param name="tick">The tick being applied.</param>
internal sealed class SimulationEventReporter(ISimulationEventSink sink, int tick)
{
    /// <summary>Reports the validation result of one command.</summary>
    /// <param name="command">The command in its authoritative order.</param>
    /// <param name="accepted">Whether the command was executed.</param>
    internal void CommandApplied(GameCommand command, bool accepted) =>
        sink.OnCommandApplied(tick, command, accepted);

    /// <summary>Reports hit points removed from one entity.</summary>
    /// <param name="target">The damaged entity.</param>
    /// <param name="amount">The hit points actually removed.</param>
    /// <param name="source">The credited owner and attacker, when known.</param>
    internal void Damage(DamageableEntity target, int amount, DamageSource? source) =>
        sink.OnDamage(tick, target, amount, source?.OwnerId, source?.Attacker);

    /// <summary>Reports an entity destroyed by damage.</summary>
    /// <param name="victim">The destroyed entity.</param>
    /// <param name="cause">The visual cause of death.</param>
    /// <param name="source">The credited owner and attacker, when known.</param>
    internal void Destroyed(DamageableEntity victim, EntityDeathCause cause, DamageSource? source) =>
        sink.OnDestroyed(tick, victim, cause, source?.OwnerId, source?.Attacker);
}
