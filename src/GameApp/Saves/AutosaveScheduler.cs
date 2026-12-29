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

namespace GameApp.Saves;

/// <summary>
/// Decides when the next automatic save is due.
/// </summary>
/// <remarks>
/// The interval counts simulation ticks, not elapsed wall-clock time. A paused match, a match
/// waiting in a menu, and a match nobody is playing therefore write nothing, and the configured
/// interval means the time the player actually spent in the match.
/// </remarks>
internal sealed class AutosaveScheduler
{
    private int _lastSavedTick;
    private bool _hasMatch;

    /// <summary>Gets the tick the most recent automatic save was taken at.</summary>
    internal int LastSavedTick => _lastSavedTick;

    /// <summary>Gets whether the scheduler is counting for a running match.</summary>
    internal bool IsRunning => _hasMatch;

    /// <summary>
    /// Starts counting for a newly entered match.
    /// </summary>
    /// <param name="currentTick">The tick the match starts or resumes at.</param>
    /// <remarks>
    /// A loaded match starts counting from the tick it was restored to, so resuming a save does
    /// not immediately write another one.
    /// </remarks>
    internal void Reset(int currentTick)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(currentTick);
        _lastSavedTick = currentTick;
        _hasMatch = true;
    }

    /// <summary>
    /// Stops counting after a match ended.
    /// </summary>
    internal void Stop()
    {
        _hasMatch = false;
        _lastSavedTick = 0;
    }

    /// <summary>
    /// Determines whether an automatic save is due and records it as taken.
    /// </summary>
    /// <param name="currentTick">The most recently completed simulation tick.</param>
    /// <param name="intervalMinutes">The configured interval, or zero when autosave is off.</param>
    /// <returns>Whether a save should be written now.</returns>
    internal bool TryTakeDueSave(int currentTick, int intervalMinutes)
    {
        if (!_hasMatch || intervalMinutes <= 0)
        {
            return false;
        }

        // A restored match can move the tick backwards. Counting from the new position keeps
        // the next save one full interval away instead of firing on every following frame.
        if (currentTick < _lastSavedTick)
        {
            _lastSavedTick = currentTick;
            return false;
        }

        int intervalTicks = checked(intervalMinutes * 60 * GameRules.TicksPerSecond);
        if (currentTick - _lastSavedTick < intervalTicks)
        {
            return false;
        }

        _lastSavedTick = currentTick;
        return true;
    }
}
