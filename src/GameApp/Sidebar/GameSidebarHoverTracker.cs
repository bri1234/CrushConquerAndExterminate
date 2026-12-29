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

namespace GameApp.Sidebar;

/// <summary>
/// Delays a sidebar popup until the pointer has remained over one icon.
/// </summary>
internal sealed class GameSidebarHoverTracker
{
    /// <summary>Delay before displaying the hover text.</summary>
    internal static readonly TimeSpan HoverDelay = TimeSpan.FromSeconds(10d / 30d);

    /// <summary>Shows secondary shortcuts only after a longer look at the same product.</summary>
    internal bool ShowDetails => _candidateDuration >= TimeSpan.FromSeconds(1);

    private GameSidebarHoverTarget? _candidate;
    private TimeSpan _candidateDuration;

    /// <summary>Gets the target whose popup may currently be drawn.</summary>
    internal GameSidebarHoverTarget? VisibleTarget
    {
        get; private set;
    }

    /// <summary>
    /// Advances the hover delay for the current pointer target.
    /// </summary>
    /// <param name="target">The icon currently below the pointer, or <see langword="null"/>.</param>
    /// <param name="elapsed">The non-negative elapsed interface time.</param>
    internal void Update(GameSidebarHoverTarget? target, TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(elapsed));
        }

        if (target is not GameSidebarHoverTarget current)
        {
            Reset();
            return;
        }

        if (_candidate is not GameSidebarHoverTarget candidate ||
            !candidate.HasSameIdentity(current))
        {
            _candidate = current;
            _candidateDuration = TimeSpan.Zero;
            VisibleTarget = null;
            return;
        }

        _candidate = current;
        _candidateDuration += elapsed;
        if (_candidateDuration >= HoverDelay)
        {
            VisibleTarget = current;
        }
    }

    /// <summary>Clears the candidate and any visible popup.</summary>
    internal void Reset()
    {
        _candidate = null;
        _candidateDuration = TimeSpan.Zero;
        VisibleTarget = null;
    }
}
