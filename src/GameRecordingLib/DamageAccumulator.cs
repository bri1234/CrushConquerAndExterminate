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

using GameCoreLib.Ai.Support;
using GameCoreLib.Entity;
using GameRecordingLib.Records;
using Microsoft.Xna.Framework;

namespace GameRecordingLib;

/// <summary>
/// Sums the damage between two samples per attacker and target, so that a long fight produces
/// a few lines instead of one per hit.
/// </summary>
internal sealed class DamageAccumulator
{
    private readonly Dictionary<(Guid AttackerId, Guid TargetId), DamageTotal> _totals = [];

    /// <summary>The damage one attacker dealt to one target since the last flush.</summary>
    private sealed class DamageTotal
    {
        /// <summary>Gets or sets the tick of the first hit.</summary>
        public int FirstTick { get; set; }

        /// <summary>Gets or sets the tick of the last hit.</summary>
        public int LastTick { get; set; }

        /// <summary>Gets or sets the attacking entity, when known.</summary>
        public Guid? AttackerId { get; set; }

        /// <summary>Gets or sets the credited player, when known.</summary>
        public int? AttackerOwner { get; set; }

        /// <summary>Gets or sets the attacker definition, when known.</summary>
        public int? AttackerDefinitionId { get; set; }

        /// <summary>Gets or sets the damaged entity.</summary>
        public Guid TargetId { get; set; }

        /// <summary>Gets or sets the owner of the damaged entity.</summary>
        public int TargetOwner { get; set; }

        /// <summary>Gets or sets the definition of the damaged entity.</summary>
        public int TargetDefinitionId { get; set; }

        /// <summary>Gets or sets the tile the attacker's position lay inside at the first hit, when it is known.</summary>
        public Point? AttackerTile { get; set; }

        /// <summary>Gets or sets the tile the target's position lay inside at the first hit.</summary>
        public Point TargetTile { get; set; }

        /// <summary>Gets or sets the summed hit points.</summary>
        public int Amount { get; set; }

        /// <summary>Gets or sets the number of hits.</summary>
        public int Hits { get; set; }
    }

    /// <summary>Adds one hit.</summary>
    /// <param name="tick">The tick of the hit.</param>
    /// <param name="target">The damaged entity.</param>
    /// <param name="amount">The hit points removed.</param>
    /// <param name="attackerOwnerId">The credited player, when known.</param>
    /// <param name="attacker">The attacking entity, when it still exists.</param>
    internal void Add(int tick, DamageableEntity target, int amount, int? attackerOwnerId, DamageableEntity? attacker)
    {
        (Guid, Guid) key = (attacker?.Id ?? Guid.Empty, target.Id);
        if (!_totals.TryGetValue(key, out DamageTotal? total))
        {
            total = new DamageTotal
            {
                FirstTick = tick,
                AttackerId = attacker?.Id,
                AttackerOwner = attackerOwnerId,
                AttackerDefinitionId = attacker is null ? null : EntityFacts.DefinitionId(attacker),
                TargetId = target.Id,
                TargetOwner = target.OwnerId,
                TargetDefinitionId = EntityFacts.DefinitionId(target),
                AttackerTile = attacker is null ? null : AiGeometry.GetTile(attacker.Position),
                TargetTile = AiGeometry.GetTile(target.Position),
            };
            _totals.Add(key, total);
        }

        total.LastTick = tick;
        total.Amount += amount;
        total.Hits++;
    }

    /// <summary>Writes the summed damage in the order of the first hit and starts a new interval.</summary>
    /// <param name="events">The receiver of the damage events.</param>
    internal void Flush(Action<RecordedEvent> events)
    {
        foreach (DamageTotal total in _totals.Values
            .OrderBy(total => total.FirstTick)
            .ThenBy(total => total.TargetId)
            .ThenBy(total => total.AttackerId))
        {
            events(new DamageEvent(total.LastTick, total.FirstTick, total.AttackerId, total.AttackerOwner,
                total.AttackerDefinitionId, total.TargetId, total.TargetOwner, total.TargetDefinitionId, total.Amount,
                total.Hits, total.AttackerTile, total.TargetTile));
        }

        _totals.Clear();
    }
}
