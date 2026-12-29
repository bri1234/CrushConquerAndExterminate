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

namespace GameApp.GameScreen;

/// <summary>
/// Identifies the custom map cursor selected by the current interaction state.
/// </summary>
internal enum GameCursorMode
{
    /// <summary>Uses the operating-system cursor.</summary>
    Default,

    /// <summary>Shows the map-drag cursor.</summary>
    MapDrag,

    /// <summary>Shows the selectable-entity cursor.</summary>
    EntitySelection,

    /// <summary>Shows the free-ground movement-target cursor.</summary>
    MoveTarget,

    /// <summary>Shows the entity action-target cursor.</summary>
    ActionTarget,

    /// <summary>Shows an owned damaged building that a selected repair unit can enter.</summary>
    RepairTarget,

    /// <summary>Shows a valid oil-industry target for a selected mobile unit.</summary>
    TankerTarget,

    /// <summary>Shows that a mobile headquarters can transform at its current position.</summary>
    HeadquartersDeployment,

    /// <summary>Shows that recycling is active without a valid building target.</summary>
    RecycleBuildingUnavailable,

    /// <summary>Shows that an owned building can be recycled.</summary>
    RecycleBuilding,

    /// <summary>Shows that the pointed-at building can be upgraded.</summary>
    UpgradeBuilding,

    /// <summary>Shows that the pointed-at building cannot currently be upgraded.</summary>
    UpgradeBuildingUnavailable,

    /// <summary>Shows that the pointed-at active upgrade can be paused.</summary>
    CancelBuildingUpgrade,
}
