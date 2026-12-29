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

namespace GameCoreLib.Production;

/// <summary>
/// Identifies the runtime result and sidebar category of a production definition.
/// </summary>
public enum ProductionProductKind
{
    /// <summary>An infantry unit produced by a barracks-class building.</summary>
    Infantry,

    /// <summary>A ground unit produced by a vehicle- or beast-production building.</summary>
    Vehicle,

    /// <summary>An aircraft produced by a vehicle- or beast-production building.</summary>
    Aircraft,

    /// <summary>
    /// A modular vehicle assembled in the prototype configurator instead of a fixed product.
    /// </summary>
    Prototype,

    /// <summary>A regular building placed directly on the map.</summary>
    Building,

    /// <summary>A defensive tower placed directly on the map.</summary>
    Tower,

    /// <summary>A wall, barrier, or trap placed directly on the map.</summary>
    Barrier,
}
