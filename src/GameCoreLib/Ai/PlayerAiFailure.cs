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
/// Describes one recoverable failure raised by a computer player while it was deciding.
/// </summary>
/// <param name="PlayerId">The slot whose computer player failed.</param>
/// <param name="Tick">The host tick for which the player was deciding.</param>
/// <param name="Exception">The failure reported by the implementation.</param>
/// <param name="ConsecutiveFailureCount">The number of decisions this player failed in a row.</param>
/// <param name="IsDisabled">
/// Whether the failure reached the limit after which the director stops invoking this player.
/// </param>
public sealed record PlayerAiFailure(
    int PlayerId,
    int Tick,
    Exception Exception,
    int ConsecutiveFailureCount,
    bool IsDisabled);
