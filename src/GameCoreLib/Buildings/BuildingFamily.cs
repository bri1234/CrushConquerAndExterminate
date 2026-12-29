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

namespace GameCoreLib.Buildings;

/// <summary>
/// Identifies a building family's visual state model.
/// </summary>
public enum BuildingFamily
{
    /// <summary>
    /// A building with construction phases, damage images, and an optional operating overlay.
    /// </summary>
    Normal,

    /// <summary>
    /// A defensive tower with a separate directional head sprite.
    /// </summary>
    Tower,

    /// <summary>
    /// A wall whose completed image depends on connected neighbors.
    /// </summary>
    Wall,

    /// <summary>
    /// A barrier or trap with inactive and active completed images.
    /// </summary>
    Barrier,
}
