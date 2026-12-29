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

namespace GameCoreLib.Actions;

/// <summary>
/// Identifies an entity-targeted action prepared for one or more selected mobile units.
/// </summary>
public enum UnitActionKind
{
    /// <summary>Attacks an enemy unit or structure.</summary>
    Attack,

    /// <summary>Deploys a mobile oil extractor on an oil patch.</summary>
    DeployOilExtractor,

    /// <summary>Sends a technician into an owned damaged structure to repair it.</summary>
    RepairBuilding,

    /// <summary>Directs an oil tanker to an owned compatible structure.</summary>
    AssignTankerTarget,

    /// <summary>Sends a damaged owned vehicle to an owned repair bay.</summary>
    RepairVehicle,

    /// <summary>Lets a modular vehicle with a repair assembly repair a neighbour.</summary>
    RepairUnit,

    /// <summary>Sends an owned unit into an owned transport assembly.</summary>
    EnterTransport,
}
