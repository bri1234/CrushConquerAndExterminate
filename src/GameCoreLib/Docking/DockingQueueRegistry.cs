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

namespace GameCoreLib.Docking;

/// <summary>
/// Tracks the occupant and the waiting queue of every structure units drive into.
/// </summary>
internal class DockingQueueRegistry
{
    private readonly Dictionary<Guid, Guid> _occupants = [];
    private readonly Dictionary<Guid, List<QueuedUnit>> _queues = [];

    /// <summary>
    /// Rebuilds the occupant and queue state from the current units.
    /// </summary>
    /// <param name="occupancies">The docking claims of the living units.</param>
    internal DockingQueueRegistry(IEnumerable<DockingClaim> occupancies)
    {
        ArgumentNullException.ThrowIfNull(occupancies);
        foreach (DockingClaim claim in occupancies)
        {
            if (claim.IsDocked)
            {
                _occupants.TryAdd(claim.StructureId, claim.UnitId);
            }
            else
            {
                GetQueue(claim.StructureId).Add(new QueuedUnit(claim.QueueTicket, claim.UnitId));
            }
        }

        foreach (List<QueuedUnit> queue in _queues.Values)
        {
            queue.Sort();
        }
    }

    /// <summary>
    /// Gets the unit that currently occupies the entrance of a structure.
    /// </summary>
    /// <param name="structureId">The docking structure.</param>
    /// <returns>The occupying unit, or <see langword="null"/> while the entrance is free.</returns>
    internal Guid? GetOccupant(Guid structureId) =>
        _occupants.TryGetValue(structureId, out Guid occupant) ? occupant : null;

    /// <summary>
    /// Claims the entrance of a structure for one unit.
    /// </summary>
    /// <param name="structureId">The docking structure.</param>
    /// <param name="unitId">The unit requesting the entrance.</param>
    /// <returns>Whether the unit owns the entrance after this call.</returns>
    internal bool TryOccupy(Guid structureId, Guid unitId)
    {
        if (_occupants.TryGetValue(structureId, out Guid occupant))
        {
            return occupant == unitId;
        }

        _occupants[structureId] = unitId;
        return true;
    }

    /// <summary>
    /// Releases the entrance of a structure after its occupant has cleared the docking lane.
    /// </summary>
    /// <param name="structureId">The docking structure.</param>
    /// <param name="unitId">The unit that occupied the entrance.</param>
    internal void Release(Guid structureId, Guid unitId)
    {
        if (_occupants.TryGetValue(structureId, out Guid occupant) && occupant == unitId)
        {
            _occupants.Remove(structureId);
        }
    }

    /// <summary>
    /// Appends a unit to the waiting queue of a structure.
    /// </summary>
    /// <param name="structureId">The docking structure.</param>
    /// <param name="unitId">The waiting unit.</param>
    /// <param name="queueTicket">The positive arrival ticket of the unit.</param>
    internal void Enqueue(Guid structureId, Guid unitId, int queueTicket)
    {
        List<QueuedUnit> queue = GetQueue(structureId);
        var entry = new QueuedUnit(queueTicket, unitId);
        if (queue.Contains(entry))
        {
            return;
        }

        queue.Add(entry);
        queue.Sort();
    }

    /// <summary>
    /// Removes a unit from the waiting queue of a structure.
    /// </summary>
    /// <param name="structureId">The docking structure.</param>
    /// <param name="unitId">The unit leaving the queue.</param>
    internal void Dequeue(Guid structureId, Guid unitId)
    {
        if (_queues.TryGetValue(structureId, out List<QueuedUnit>? queue))
        {
            queue.RemoveAll(entry => entry.UnitId == unitId);
        }
    }

    /// <summary>
    /// Gets the zero-based place of a unit in the waiting queue of a structure.
    /// </summary>
    /// <param name="structureId">The docking structure.</param>
    /// <param name="unitId">The waiting unit.</param>
    /// <returns>The queue place, or minus one when the unit does not wait here.</returns>
    internal int GetQueuePosition(Guid structureId, Guid unitId) =>
        _queues.TryGetValue(structureId, out List<QueuedUnit>? queue)
            ? queue.FindIndex(entry => entry.UnitId == unitId)
            : -1;

    /// <summary>
    /// Gets whether a unit is the next one allowed to enter a structure.
    /// </summary>
    /// <param name="structureId">The docking structure.</param>
    /// <param name="unitId">The waiting unit.</param>
    /// <returns>Whether the unit heads the waiting queue.</returns>
    internal bool IsQueueHead(Guid structureId, Guid unitId) =>
        GetQueuePosition(structureId, unitId) == 0;

    /// <summary>
    /// Gets the units currently queued at a structure.
    /// </summary>
    /// <param name="structureId">The docking structure.</param>
    /// <returns>The queued unit identifiers.</returns>
    internal IReadOnlySet<Guid> GetWaitingUnits(Guid structureId) =>
        _queues.TryGetValue(structureId, out List<QueuedUnit>? queue)
            ? queue.Select(entry => entry.UnitId).ToHashSet()
            : new HashSet<Guid>();

    /// <summary>
    /// Gets the mutable waiting queue of one structure.
    /// </summary>
    /// <param name="structureId">The docking structure.</param>
    /// <returns>The existing or newly created queue.</returns>
    private List<QueuedUnit> GetQueue(Guid structureId)
    {
        if (!_queues.TryGetValue(structureId, out List<QueuedUnit>? queue))
        {
            queue = [];
            _queues[structureId] = queue;
        }

        return queue;
    }

    /// <summary>
    /// Orders one waiting unit by arrival ticket and then by identifier.
    /// </summary>
    /// <param name="Ticket">The tick the unit joined the queue.</param>
    /// <param name="UnitId">The waiting unit.</param>
    private readonly record struct QueuedUnit(int Ticket, Guid UnitId)
        : IComparable<QueuedUnit>
    {
        /// <summary>
        /// Compares two queue entries deterministically.
        /// </summary>
        /// <param name="other">The entry to compare with.</param>
        /// <returns>The relative order of both entries.</returns>
        public int CompareTo(QueuedUnit other)
        {
            int ticketOrder = Ticket.CompareTo(other.Ticket);
            return ticketOrder != 0 ? ticketOrder : UnitId.CompareTo(other.UnitId);
        }
    }
}
