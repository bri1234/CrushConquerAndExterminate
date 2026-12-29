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

namespace GameReviewLib;

/// <summary>The preliminary severity of a trigger; the reviewer confirms it from the impact.</summary>
public enum TriggerSeverity
{
    /// <summary>A crash, disabled play, or an unrecoverable core failure.</summary>
    Critical,

    /// <summary>Sustained harm to survival or the chance of winning.</summary>
    Major,

    /// <summary>A limited inefficiency.</summary>
    Minor,
}

/// <summary>
/// One fired trigger: a symptom worth investigating, not yet a verdict.
/// </summary>
/// <param name="Check">The review check name, for example <c>IncomeGap</c>.</param>
/// <param name="Category">The section of the check: economy, production, camp, or consistency.</param>
/// <param name="Severity">The preliminary severity.</param>
/// <param name="PlayerId">The reviewed player.</param>
/// <param name="Tick">The tick at which the symptom starts.</param>
/// <param name="EndTick">The tick at which it ends, or <see langword="null"/> when it lasts until the end.</param>
/// <param name="Summary">One sentence with the measured numbers.</param>
/// <param name="Evidence">The measured values behind the summary.</param>
public sealed record TriggerFinding(
    string Check,
    string Category,
    TriggerSeverity Severity,
    int PlayerId,
    int Tick,
    int? EndTick,
    string Summary,
    IReadOnlyDictionary<string, object?> Evidence);
