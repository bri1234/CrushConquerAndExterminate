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

/// <summary>Names the failure of one layout attempt, without ruling out other layouts at the same site.</summary>
public enum CampLayoutFailure
{
    /// <summary>No legal position inside construction range remained in this layout branch.</summary>
    NoBuildingPosition,

    /// <summary>The entrance of the power station is blocked or unreachable.</summary>
    PowerStationEntranceBlocked,

    /// <summary>No route connects the power station with the oil extractor.</summary>
    TankerRouteBlocked,

    /// <summary>A vehicle cannot reach the door of a factory.</summary>
    FactoryDoorBlocked,

    /// <summary>A two by two ground vehicle cannot reach a tanker stop.</summary>
    TankerStopUnreachable,

    /// <summary>No route leaves the camp.</summary>
    CampExitBlocked,

    /// <summary>The planned buildings cut vehicles off from a chokepoint they reached before.</summary>
    CampEntranceBlocked,
}
