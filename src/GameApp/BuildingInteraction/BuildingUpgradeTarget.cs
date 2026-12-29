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

namespace GameApp.BuildingInteraction;

/// <summary>
/// Describes the upgrade-mode action for the building below the pointer.
/// </summary>
/// <param name="Mode">The cursor and action mode.</param>
/// <param name="ResearchBuildingId">The selected research building.</param>
/// <param name="TargetBuildingId">The building below the pointer.</param>
/// <param name="OrderId">The active order to pause, when applicable.</param>
internal sealed record BuildingUpgradeTarget(
    BuildingUpgradeTargetMode Mode,
    Guid ResearchBuildingId,
    Guid TargetBuildingId,
    Guid? OrderId);
