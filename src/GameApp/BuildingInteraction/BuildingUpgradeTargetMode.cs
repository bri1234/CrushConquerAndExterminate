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
/// Identifies the upgrade action represented by the cursor over a building.
/// </summary>
internal enum BuildingUpgradeTargetMode
{
    /// <summary>The pointed-at building can start or resume its upgrade.</summary>
    Available,

    /// <summary>The pointed-at building cannot currently be upgraded.</summary>
    Unavailable,

    /// <summary>The pointed-at building owns the active upgrade and can pause it.</summary>
    Cancel,
}
