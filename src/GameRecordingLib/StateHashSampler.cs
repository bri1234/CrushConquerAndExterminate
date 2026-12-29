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

using GameCoreLib.Headless;
using GameCoreLib.Multiplayer;

namespace GameRecordingLib;

/// <summary>
/// Collects the state hash at fixed intervals, so that two runs of the same setup can be compared.
/// </summary>
public sealed class StateHashSampler : IMatchObserver
{
    private readonly int _intervalTicks;
    private readonly List<(int Tick, ulong Hash)> _hashes = [];

    /// <summary>Creates a sampler.</summary>
    /// <param name="intervalTicks">The ticks between two hashes.</param>
    public StateHashSampler(int intervalTicks)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(intervalTicks);
        _intervalTicks = intervalTicks;
    }

    /// <summary>Gets the collected hashes in tick order.</summary>
    public IReadOnlyList<(int Tick, ulong Hash)> Hashes => _hashes;

    /// <inheritdoc />
    public void OnStarted(HeadlessMatch match)
    {
        ArgumentNullException.ThrowIfNull(match);
        _hashes.Add((match.CurrentTick, GameStateHasher.Compute(match.State)));
    }

    /// <inheritdoc />
    public void OnTickApplied(HeadlessMatch match, IReadOnlyList<GameCommand> commands)
    {
        ArgumentNullException.ThrowIfNull(match);
        if (match.CurrentTick % _intervalTicks == 0)
        {
            _hashes.Add((match.CurrentTick, GameStateHasher.Compute(match.State)));
        }
    }

    /// <summary>
    /// Finds the first tick that both runs sampled and at which their state hashes differ.
    /// </summary>
    /// <param name="first">The hashes of the first run.</param>
    /// <param name="second">The hashes of the second run.</param>
    /// <returns>The first differing tick, or <see langword="null"/> when all common ticks match.</returns>
    public static int? FindFirstDifference(IReadOnlyList<(int Tick, ulong Hash)> first,
        IReadOnlyList<(int Tick, ulong Hash)> second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        Dictionary<int, ulong> secondByTick = second.ToDictionary(sample => sample.Tick, sample => sample.Hash);
        foreach ((int tick, ulong hash) in first.OrderBy(sample => sample.Tick))
        {
            if (secondByTick.TryGetValue(tick, out ulong other) && other != hash)
            {
                return tick;
            }
        }

        return null;
    }
}
