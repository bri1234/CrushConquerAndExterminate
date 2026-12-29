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

namespace GameCoreLib.Production.Prototypes;

/// <summary>
/// Identifies the optional support modules mounted on a prototype vehicle.
/// </summary>
[Flags]
public enum PrototypeSupportModules
{
    /// <summary>No support module is mounted.</summary>
    None = 0,

    /// <summary>The demolition charge is mounted.</summary>
    Demolition = 0x0400,

    /// <summary>The stealth module is mounted.</summary>
    Stealth = 0x0800,

    /// <summary>The self-repair module is mounted.</summary>
    SelfRepair = 0x1000,

    /// <summary>The armor module is mounted.</summary>
    Armor = 0x2000,

    /// <summary>The speed module is mounted.</summary>
    Speed = 0x4000,
}
