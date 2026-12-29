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

namespace GameAi.BuildingPlacement.Headquarters;

/// <summary>Contains the outcome of one headquarters site selection.</summary>
/// <param name="Selected">The chosen site, or null when the bounded search found no feasible layout.</param>
/// <param name="Candidates">All feasible sites that received a trial layout, best first.</param>
/// <param name="Rejections">The supply variants whose trial layout failed in the final pass, in probing order.</param>
/// <param name="UsedFallbackLimits">Whether the relaxed travel, tanker, and chokepoint limits were needed.</param>
/// <param name="LayoutProbeCount">The number of trial layouts computed across all selection passes.</param>
/// <param name="PairCheckCount">The headquarters and supply combinations examined across all generation passes.</param>
/// <param name="SearchWasTruncated">
/// Whether a supply, layout, or probe limit omitted alternatives. A failed search does not prove that
/// every site is infeasible when this is true.
/// </param>
public sealed record HeadquartersSiteSelection(
    HeadquartersSite? Selected,
    IReadOnlyList<HeadquartersSite> Candidates,
    IReadOnlyList<HeadquartersSiteRejection> Rejections,
    bool UsedFallbackLimits,
    int LayoutProbeCount,
    long PairCheckCount,
    bool SearchWasTruncated);
