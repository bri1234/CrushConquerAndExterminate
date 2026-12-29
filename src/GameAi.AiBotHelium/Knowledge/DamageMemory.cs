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
using GameCoreLib.Numerics;

namespace GameAi.AiBotHelium.Knowledge;

/// <summary>Velocity in world units per movement step.</summary>
/// <param name="X">The horizontal component.</param>
/// <param name="Y">The vertical component.</param>
internal readonly record struct Velocity(int X, int Y);

/// <summary>Tracks damage and movement between decisions.</summary>
internal sealed class DamageMemory
{
    /// <summary>Time window for tracking recent damage.</summary>
    public const int RecentHitTicks = 4 * GameRules.TicksPerSecond;

    /// <summary>World units per pixel.</summary>
    private const long WorldUnitsPerPixel = 256;

    /// <summary>Movement steps per second.</summary>
    private const long OriginalStepsPerSecond = 30;

    private readonly Dictionary<Guid, Record> _records = [];

    /// <summary>Records every object of one decision's snapshot.</summary>
    /// <param name="snapshot">The omniscient snapshot of the decision.</param>
    /// <param name="currentTick">The tick of the decision.</param>
    public void Update(AiMapSnapshot snapshot, int currentTick)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        Update(
            snapshot.MobileUnits
                .Select(unit => (unit.Id, unit.Position, unit.HitPoints))
                .Concat(snapshot.Structures.Select(structure => (structure.Id, structure.Position, structure.HitPoints))),
            currentTick);
    }

    /// <summary>Records the objects of one decision and forgets every object that is gone.</summary>
    /// <param name="objects">The identifier, position and hit points of every object on the map.</param>
    /// <param name="currentTick">The tick of the decision.</param>
    public void Update(IEnumerable<(Guid Id, FixedVector2 Position, int HitPoints)> objects, int currentTick)
    {
        ArgumentNullException.ThrowIfNull(objects);

        var seen = new HashSet<Guid>();
        foreach ((Guid id, FixedVector2 position, int hitPoints) in objects)
        {
            seen.Add(id);
            if (!_records.TryGetValue(id, out Record? record))
            {
                _records.Add(id, new Record(position, hitPoints, currentTick));
                continue;
            }

            if (hitPoints < record.HitPoints)
            {
                record.LastHitTick = currentTick;
            }

            int elapsedTicks = currentTick - record.Tick;
            if (elapsedTicks > 0)
            {
                record.Velocity = new Velocity(
                    GetVelocity(position.X.RawValue - record.Position.X.RawValue, elapsedTicks),
                    GetVelocity(position.Y.RawValue - record.Position.Y.RawValue, elapsedTicks));
            }

            record.Position = position;
            record.HitPoints = hitPoints;
            record.Tick = currentTick;
        }

        foreach (Guid gone in _records.Keys.Where(id => !seen.Contains(id)).ToArray())
        {
            _records.Remove(gone);
        }
    }

    /// <summary>Gets whether an object lost hit points within the last <see cref="RecentHitTicks"/>.</summary>
    /// <param name="id">The object identifier.</param>
    /// <param name="currentTick">The tick of the decision.</param>
    /// <returns>Whether the object was hit recently.</returns>
    public bool WasRecentlyHit(Guid id, int currentTick) =>
        _records.TryGetValue(id, out Record? record) &&
        record.LastHitTick is int lastHitTick &&
        currentTick - lastHitTick <= RecentHitTicks;

    /// <summary>Gets the velocity of an object between its last two observations.</summary>
    /// <param name="id">The object identifier.</param>
    /// <returns>The velocity, or zero for an object seen only once.</returns>
    public Velocity GetVelocity(Guid id) =>
        _records.TryGetValue(id, out Record? record) ? record.Velocity : default;

    /// <summary>Converts a displacement into world units per movement step.</summary>
    /// <param name="rawDisplacement">The displacement as a raw fixed-point pixel value.</param>
    /// <param name="elapsedTicks">The positive simulation ticks between both observations.</param>
    /// <returns>The velocity component.</returns>
    private static int GetVelocity(long rawDisplacement, int elapsedTicks) =>
        (int)(rawDisplacement * WorldUnitsPerPixel * GameRules.TicksPerSecond /
            ((OriginalStepsPerSecond * elapsedTicks) << Fixed64.FractionalBits));

    /// <summary>The last observation of one object.</summary>
    /// <param name="position">The observed position.</param>
    /// <param name="hitPoints">The observed hit points.</param>
    /// <param name="tick">The tick of the observation.</param>
    private sealed class Record(FixedVector2 position, int hitPoints, int tick)
    {
        /// <summary>Gets or sets the last observed position.</summary>
        public FixedVector2 Position { get; set; } = position;

        /// <summary>Gets or sets the last observed hit points.</summary>
        public int HitPoints { get; set; } = hitPoints;

        /// <summary>Gets or sets the tick of the last observation.</summary>
        public int Tick { get; set; } = tick;

        /// <summary>Gets or sets the tick at which a hit-point loss was last observed.</summary>
        public int? LastHitTick { get; set; }

        /// <summary>Gets or sets the velocity between the last two observations.</summary>
        public Velocity Velocity { get; set; }
    }
}
