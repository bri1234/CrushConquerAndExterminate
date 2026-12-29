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

namespace GameCoreLib.Ai;

/// <summary>
/// The two properties every observed object on the map has.
/// </summary>
/// <remarks>
/// Spatial helpers work on units, structures, and oil sources alike, and every one of them needs
/// exactly a position to measure and an identifier to break ties with. Naming that pair is what
/// lets one helper serve all three observation kinds without an overload per record.
/// </remarks>
public interface IAiObservation
{
    /// <summary>Gets the stable runtime identifier of the observed object.</summary>
    Guid Id
    {
        get;
    }

    /// <summary>Gets the observed world position in pixels.</summary>
    FixedVector2 Position
    {
        get;
    }
}
