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

namespace GameAi.BuildingPlacement.CampLayout;

/// <summary>Names the rule of <see cref="CampSiteFinder"/> that chose a construction site.</summary>
public enum CampSiteRule
{
    /// <summary>The planned anchor of a core building from the trial layout.</summary>
    PlannedAnchor,

    /// <summary>A reserved tower site.</summary>
    TowerSite,

    /// <summary>The closest spaced anchor in the camp's region that keeps the traffic open.</summary>
    CampSearch,

    /// <summary>
    /// The first fallback: a spaced anchor in the camp's region that keeps the traffic open, but lies close to one of
    /// its chokepoints.
    /// </summary>
    RelaxedSearch,

    /// <summary>The last fallback: the position the game permits closest to the headquarters, ignoring the camp.</summary>
    NearestPermittedPosition,
}
