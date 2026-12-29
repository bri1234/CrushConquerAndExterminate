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

namespace GameCoreLib.Headless;

/// <summary>Describes whether a headless match reached a decision.</summary>
/// <remarks>
/// When a run stops without a decision is up to its caller: the match itself knows only the
/// configured victory condition, not the tick budget or wall-clock limit a training tool applies.
/// </remarks>
public enum HeadlessMatchOutcome
{
    /// <summary>The configured victory condition decided the match.</summary>
    Decided,

    /// <summary>The match was still running when the caller stopped it.</summary>
    Undecided,
}
