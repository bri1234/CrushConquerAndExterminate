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

using GameCoreLib.Combat;

namespace GameCoreLib.Ai;

/// <summary>
/// Provides the armour and damage values of the match a computer player is deciding in.
/// </summary>
public static class AiCombatBalance
{
    [ThreadStatic]
    private static CombatBalance? _current;

    /// <summary>Gets the balance of the decision in progress, or the default values outside one.</summary>
    public static CombatBalance Current => _current ?? CombatBalance.Default;

    /// <summary>
    /// Makes one balance current until the returned scope is disposed.
    /// </summary>
    /// <param name="balance">The balance of the match the decision belongs to.</param>
    /// <returns>The scope that restores the previous balance.</returns>
    public static Scope Enter(CombatBalance balance)
    {
        ArgumentNullException.ThrowIfNull(balance);
        CombatBalance? previous = _current;
        _current = balance;
        return new Scope(previous);
    }

    /// <summary>
    /// Restores the balance that was current before <see cref="Enter"/>.
    /// </summary>
    /// <param name="previous">The balance to restore.</param>
    public readonly struct Scope(CombatBalance? previous) : IDisposable
    {
        /// <summary>Restores the previous balance.</summary>
        public void Dispose() => _current = previous;
    }
}
