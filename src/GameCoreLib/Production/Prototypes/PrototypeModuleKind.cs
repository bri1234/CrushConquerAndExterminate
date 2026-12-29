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

/// <summary>Identifies the role of one entry in the modular-vehicle module table.</summary>
public enum PrototypeModuleKind
{
    /// <summary>
    /// A weapon module. Exactly one weapon is mounted on every prototype.
    /// </summary>
    Weapon = 1,

    /// <summary>
    /// A chassis. It carries the load capacity that limits all mounted modules.
    /// </summary>
    Chassis = 2,

    /// <summary>
    /// An optional support module. Any combination of them can be mounted.
    /// </summary>
    Support = 3,
}
