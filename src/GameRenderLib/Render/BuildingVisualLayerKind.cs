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

namespace GameCoreLib.Render;

/// <summary>
/// Identifies the draw order and anchoring role of one building visual layer.
/// </summary>
internal enum BuildingVisualLayerKind
{
    /// <summary>The ground shadow drawn below the structure.</summary>
    Shadow,

    /// <summary>The primary structure image.</summary>
    Base,

    /// <summary>An operating animation drawn over the primary image.</summary>
    Overlay,

    /// <summary>A secondary sprite attached to the current primary frame.</summary>
    Secondary,
}
