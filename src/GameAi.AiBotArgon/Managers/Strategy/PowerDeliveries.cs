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

using GameCoreLib;
using GameCoreLib.Ai;

namespace GameAi.AiBotArgon.Managers.Strategy;

/// <summary>Remembers the oil every power station received during the last <see cref="WindowTicks"/>.</summary>
/// <remarks>
/// A tanker's tank only empties at a power station, so every drop of its content between two decisions is oil
/// delivered to the station of its route.
/// </remarks>
internal sealed class PowerDeliveries
{
    /// <summary>The period over which deliveries are kept: five minutes.</summary>
    internal const int WindowTicks = 5 * 60 * GameRules.TicksPerSecond;

    private readonly Dictionary<Guid, int> _tankContents = [];
    private readonly Queue<(int Tick, Guid StationId, int Oil)> _deliveries = new();
    private int? _firstTick;

    /// <summary>Gets whether the deliveries cover a full window.</summary>
    /// <param name="tick">The current tick.</param>
    /// <returns>Whether the tracking has run for at least <see cref="WindowTicks"/>.</returns>
    internal bool IsWindowFull(int tick) => _firstTick is int first && tick - first >= WindowTicks;

    /// <summary>Records the tank contents of this decision and the deliveries since the previous one.</summary>
    /// <param name="world">The world view of the current decision.</param>
    internal void Update(AiWorldView world)
    {
        _firstTick ??= world.CurrentTick;
        var present = new HashSet<Guid>();
        foreach (AiMobileObservation tanker in world.OwnUnitObservations.Where(unit => unit.IsOilTanker))
        {
            present.Add(tanker.Id);
            if (_tankContents.TryGetValue(tanker.Id, out int previous) && tanker.TankContent < previous &&
                tanker.TankerPowerStationId is Guid stationId)
            {
                _deliveries.Enqueue((world.CurrentTick, stationId, previous - tanker.TankContent));
            }

            _tankContents[tanker.Id] = tanker.TankContent;
        }

        foreach (Guid lost in _tankContents.Keys.Where(id => !present.Contains(id)).ToArray())
        {
            _tankContents.Remove(lost);
        }

        while (_deliveries.Count > 0 && _deliveries.Peek().Tick < world.CurrentTick - WindowTicks)
        {
            _deliveries.Dequeue();
        }
    }

    /// <summary>Gets the oil a station received during the window.</summary>
    /// <param name="stationId">The power station.</param>
    /// <returns>The delivered oil.</returns>
    internal int Delivered(Guid stationId) =>
        _deliveries.Where(delivery => delivery.StationId == stationId).Sum(delivery => delivery.Oil);
}
