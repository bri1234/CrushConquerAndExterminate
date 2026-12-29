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

namespace GameCoreLib.LevelFiles.Documents;

/// <summary>
/// Persists the counters of one electric arc of an energy fence.
/// </summary>
/// <remarks>
/// Which pylons are connected follows from their positions and is rebuilt in the first tick
/// after loading. Only the rhythm of the arc is real state and has to survive a save.
/// </remarks>
internal sealed class FenceArcDocument
{
    /// <summary>Gets or sets the required identifier of the pylon at the other end.</summary>
    public Guid? PartnerId
    {
        get; set;
    }

    /// <summary>Gets or sets whether the arc is switched off by an own unit.</summary>
    public bool? IsSuppressed
    {
        get; set;
    }

    /// <summary>Gets or sets the required ticks left before a switched-off arc comes back.</summary>
    public int? RemainingRearmTicks
    {
        get; set;
    }

    /// <summary>Gets or sets the required ticks left before the next damage sweep.</summary>
    public int? RemainingDamageTicks
    {
        get; set;
    }
}
