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

using GameAi.BuildingPlacement.CampLayout;
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Headquarters;

/// <summary>Describes a failed trial layout; other layouts at the same site may still be feasible.</summary>
/// <param name="HeadquartersAnchor">The anchor tile of the rejected headquarters.</param>
/// <param name="PowerStationAnchor">The anchor tile of the power station it was paired with.</param>
/// <param name="RegionId">The terrain region of the site.</param>
/// <param name="Failure">The reason of the deepest failed layout attempt.</param>
/// <param name="BuildingDefinitionId">The building that found no position or whose route failed, if any.</param>
public sealed record HeadquartersSiteRejection(
    Point HeadquartersAnchor,
    Point PowerStationAnchor,
    int RegionId,
    CampLayoutFailure Failure,
    int? BuildingDefinitionId);
