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

using System.Diagnostics;
using GameCoreLib.Ai;

namespace GameAi.AiBotArgon;

/// <summary>
/// Measures how long the update of the world model and every manager take, and how often a manager finds the command
/// budget used up, for diagnostics only.
/// </summary>
/// <remarks>
/// The commander measures only while the match is recorded, so the game itself pays nothing for it.
/// The totals and maxima since the start are published as one state fact, and a decision that takes
/// at least <see cref="SlowDecisionMicroseconds"/> records the time of each part, so that a slow
/// decision can be traced to its manager. Wall-clock times differ between two runs of the same
/// match, so no decision may read them. A manager that starts without budget can issue no command in that decision;
/// the counts show which managers lose commands at a low skill level.
/// </remarks>
internal sealed class DecisionTiming
{
    /// <summary>A decision at least this long records its parts: one frame at 60 frames per second.</summary>
    internal const long SlowDecisionMicroseconds = 16_000;

    private const string Source = "GameCommander";

    private readonly string[] _partNames;
    private readonly long[] _decisionMicroseconds;
    private readonly long[] _totalMicroseconds;
    private readonly long[] _maximumMicroseconds;
    private readonly int[] _emptyBudgetDecisions;
    private long _partStart;
    private int _decisions;

    /// <summary>Creates the measurement for the given parts of a decision.</summary>
    /// <param name="partNames">The names of the parts in the order they run.</param>
    internal DecisionTiming(IReadOnlyList<string> partNames)
    {
        ArgumentNullException.ThrowIfNull(partNames);
        _partNames = [.. partNames];
        _decisionMicroseconds = new long[_partNames.Length];
        _totalMicroseconds = new long[_partNames.Length];
        _maximumMicroseconds = new long[_partNames.Length];
        _emptyBudgetDecisions = new int[_partNames.Length];
    }

    /// <summary>Starts the measurement of one decision with its first part.</summary>
    internal void Start()
    {
        Array.Clear(_decisionMicroseconds);
        _partStart = Stopwatch.GetTimestamp();
    }

    /// <summary>Counts a decision in which a part starts with the command budget used up.</summary>
    /// <param name="part">The index of the part in the names given to the constructor.</param>
    /// <param name="remainingBudget">The commands the decision may still issue when the part starts.</param>
    internal void NoteBudget(int part, int remainingBudget)
    {
        if (remainingBudget == 0)
        {
            _emptyBudgetDecisions[part]++;
        }
    }

    /// <summary>Ends one part of the current decision; the next part starts now.</summary>
    /// <param name="part">The index of the part in the names given to the constructor.</param>
    internal void EndPart(int part)
    {
        long now = Stopwatch.GetTimestamp();
        long microseconds = (long)Stopwatch.GetElapsedTime(_partStart, now).TotalMicroseconds;
        _decisionMicroseconds[part] = microseconds;
        _totalMicroseconds[part] += microseconds;
        _maximumMicroseconds[part] = Math.Max(_maximumMicroseconds[part], microseconds);
        _partStart = now;
    }

    /// <summary>Ends the current decision and records its parts when it was slow.</summary>
    /// <param name="log">The decision log of the current decision.</param>
    internal void Finish(AiDecisionLog log)
    {
        ArgumentNullException.ThrowIfNull(log);
        _decisions++;
        long total = 0;
        foreach (long microseconds in _decisionMicroseconds)
        {
            total += microseconds;
        }

        if (total < SlowDecisionMicroseconds)
        {
            return;
        }

        var values = new Dictionary<string, object?> { ["totalMicroseconds"] = total };
        for (int part = 0; part < _partNames.Length; part++)
        {
            values[_partNames[part]] = _decisionMicroseconds[part];
        }

        log.Record(Source, "SlowDecision", "the decision took at least 16 ms; microseconds per part",
            values: values);
    }

    /// <summary>
    /// Describes the number of measured decisions, the totals and maxima of every part, and the decisions in which a
    /// part found the command budget used up.
    /// </summary>
    /// <param name="entries">The list receiving the fact; nothing is added before the first measured decision.</param>
    internal void DescribeState(ICollection<AiStateEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (_decisions == 0)
        {
            return;
        }

        var totals = new Dictionary<string, long>();
        var maxima = new Dictionary<string, long>();
        var emptyBudget = new Dictionary<string, int>();
        for (int part = 0; part < _partNames.Length; part++)
        {
            totals[_partNames[part]] = _totalMicroseconds[part];
            maxima[_partNames[part]] = _maximumMicroseconds[part];
            emptyBudget[_partNames[part]] = _emptyBudgetDecisions[part];
        }

        entries.Add(new AiStateEntry(Source, "Timing", new Dictionary<string, object?>
        {
            ["decisions"] = _decisions,
            ["totalMicroseconds"] = totals,
            ["maximumMicroseconds"] = maxima,
            ["emptyBudgetDecisions"] = emptyBudget,
        }));
    }
}
