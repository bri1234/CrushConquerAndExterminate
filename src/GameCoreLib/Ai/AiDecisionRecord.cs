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
/// Describes one decision of a computer player together with its reason.
/// </summary>
/// <param name="Tick">The tick whose commands the decision belongs to.</param>
/// <param name="PlayerId">The deciding player slot.</param>
/// <param name="Source">The component that decided, for example a manager name.</param>
/// <param name="Decision">A short stable name of the decision, for example <c>SelectOilSource</c>.</param>
/// <param name="Reason">Why the component decided this way, in a few words.</param>
/// <param name="SubjectId">The entity or request the decision is about, when there is one.</param>
/// <param name="TargetId">The entity the decision points to, when there is one.</param>
/// <param name="Values">
/// Named inputs and results of the decision. Values are strings, numbers, booleans, identifiers,
/// tile points, or lists of these.
/// </param>
public sealed record AiDecisionRecord(
    int Tick,
    int PlayerId,
    string Source,
    string Decision,
    string Reason,
    Guid? SubjectId,
    Guid? TargetId,
    IReadOnlyDictionary<string, object?> Values);
