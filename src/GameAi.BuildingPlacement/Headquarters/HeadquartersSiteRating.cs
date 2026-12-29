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

/// <summary>Contains the partial ratings of one headquarters site, each from zero to one.</summary>
/// <param name="DefenseScore">The defense rating of the site's region.</param>
/// <param name="TravelScore">The rating of the mobile headquarters' route.</param>
/// <param name="TankerScore">The rating of the tanker route.</param>
/// <param name="ReserveScore">The rating of the free building room around the headquarters.</param>
/// <param name="Total">The weighted mean of all partial ratings.</param>
public readonly record struct HeadquartersSiteRating(
    double DefenseScore,
    double TravelScore,
    double TankerScore,
    double ReserveScore,
    double Total);
