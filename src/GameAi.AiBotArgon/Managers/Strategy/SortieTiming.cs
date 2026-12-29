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
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Strategy;

/// <summary>Projects the army's strength and the defense of every place one minute ahead.</summary>
/// <remarks>
/// Both grow as they grew over the last <see cref="WindowTicks"/>. The army counts only its growth: a sortie's losses
/// do not mean that it will keep shrinking. The defense of a place may grow or fall, as towers rise or the enemy's army
/// leaves. The projection lets the attack decision compare attacking now with attacking a minute later: an enemy that
/// fortifies faster than the army grows is attacked before it is done, one that falls behind is attacked with more.
/// </remarks>
internal sealed class SortieTiming
{
    /// <summary>The period over which the growth is measured: two minutes.</summary>
    internal const int WindowTicks = 2 * 60 * GameRules.TicksPerSecond;

    /// <summary>How far ahead the projection looks: one minute.</summary>
    internal const int HorizonTicks = 60 * GameRules.TicksPerSecond;

    /// <summary>The interval between two samples: ten seconds.</summary>
    private const int SampleTicks = 10 * GameRules.TicksPerSecond;

    /// <summary>The largest factor by which a projection exceeds the current value.</summary>
    private const int MaximumGrowthFactor = 2;

    /// <summary>The samples of the window, oldest first.</summary>
    private readonly Queue<(int Tick, int ArmyPower, Dictionary<Point, int> Defenses)> _samples = new();

    /// <summary>Takes a sample when the last one is old enough and forgets those outside the window.</summary>
    /// <param name="tick">The tick of the current decision.</param>
    /// <param name="armyPower">The army's strength.</param>
    /// <param name="candidates">The places the army may attack, with their defenses.</param>
    internal void Observe(int tick, int armyPower, IReadOnlyList<AttackCandidate> candidates)
    {
        if (_samples.Count == 0 || tick - _samples.Last().Tick >= SampleTicks)
        {
            var defenses = new Dictionary<Point, int>();
            foreach (AttackCandidate candidate in candidates)
            {
                defenses.TryAdd(candidate.Tile, candidate.Defense);
            }

            _samples.Enqueue((tick, armyPower, defenses));
        }

        while (_samples.Count > 1 && tick - _samples.Peek().Tick > WindowTicks)
        {
            _samples.Dequeue();
        }
    }

    /// <summary>Projects the army's strength, which counts only its growth.</summary>
    /// <param name="tick">The tick of the current decision.</param>
    /// <param name="armyPower">The army's strength now.</param>
    /// <returns>The strength one minute ahead.</returns>
    internal int ProjectArmy(int tick, int armyPower)
    {
        if (_samples.Count == 0)
        {
            return armyPower;
        }

        (int sampleTick, int before, _) = _samples.Peek();
        return Project(armyPower, Math.Min(before, armyPower), tick - sampleTick);
    }

    /// <summary>Projects the defense of a place.</summary>
    /// <param name="tick">The tick of the current decision.</param>
    /// <param name="candidate">The place with its defense now.</param>
    /// <returns>The defense one minute ahead, the current one without an earlier sample of the place.</returns>
    internal int ProjectDefense(int tick, AttackCandidate candidate)
    {
        foreach ((int sampleTick, _, Dictionary<Point, int> defenses) in _samples)
        {
            if (defenses.TryGetValue(candidate.Tile, out int before))
            {
                return Project(candidate.Defense, before, tick - sampleTick);
            }
        }

        return candidate.Defense;
    }

    /// <summary>Extends the change since an earlier value over the horizon.</summary>
    private static int Project(int now, int before, int elapsedTicks)
    {
        if (elapsedTicks <= 0)
        {
            return now;
        }

        long projected = now + (long)(now - before) * HorizonTicks / elapsedTicks;
        return (int)Math.Clamp(projected, 0, (long)Math.Max(now, 1) * MaximumGrowthFactor);
    }
}
