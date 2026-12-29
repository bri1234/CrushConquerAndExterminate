/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameCoreLib.Ai;

/// <summary>
/// Restricts live-backed AI services to the synchronous decision that created them.
/// </summary>
internal sealed class AiDecisionScope
{
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private int _isActive = 1;

    /// <summary>Ensures that a live-backed service is used by its active decision thread.</summary>
    internal void EnsureActive()
    {
        if (Volatile.Read(ref _isActive) == 0)
        {
            throw new InvalidOperationException(
                "The AI decision has ended. Retain observations and query results instead of " +
                "its live services.");
        }

        if (Environment.CurrentManagedThreadId != _threadId)
        {
            throw new InvalidOperationException(
                "AI world queries and commands must stay on the synchronous decision thread.");
        }
    }

    /// <summary>Ends the decision and prevents further live queries or commands.</summary>
    internal void Invalidate() => Volatile.Write(ref _isActive, 0);
}
