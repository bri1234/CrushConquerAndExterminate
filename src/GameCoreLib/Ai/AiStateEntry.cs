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
/// Describes one published fact of a computer player's internal state.
/// </summary>
/// <param name="Source">The component that owns the state, for example a manager name.</param>
/// <param name="Name">The kind of fact, for example <c>OilRoute</c>; several entries may share it.</param>
/// <param name="Values">
/// The named values of the fact. Values are strings, numbers, booleans, identifiers, tile points,
/// or lists of these.
/// </param>
public sealed record AiStateEntry(string Source, string Name, IReadOnlyDictionary<string, object?> Values);
