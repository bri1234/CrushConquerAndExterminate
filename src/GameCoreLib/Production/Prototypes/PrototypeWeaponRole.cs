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
/// Identifies the runtime behavior supplied by a modular-vehicle upper assembly.
/// </summary>
public enum PrototypeWeaponRole
{
    /// <summary>The assembly carries infantry.</summary>
    Transport,

    /// <summary>The assembly repairs friendly targets.</summary>
    Repair,

    /// <summary>The assembly extends radar coverage.</summary>
    Radar,

    /// <summary>The assembly fires a regular weapon.</summary>
    Weapon,

    /// <summary>The assembly disrupts nearby enemy units.</summary>
    Jammer,

    /// <summary>The assembly applies the Ashborn berserker effect.</summary>
    Berserker,

    /// <summary>The assembly projects the Mechanoids shield effect.</summary>
    Shield,
}
