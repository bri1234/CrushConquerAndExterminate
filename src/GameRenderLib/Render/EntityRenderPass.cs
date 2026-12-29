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
/// Identifies which side of the topmost map layer one entity pass draws on.
/// </summary>
/// <remarks>
/// The map is drawn in two layers with the entities between them, so that a unit walking
/// behind a treetop or a cliff edge disappears behind it. Anything in the air is above both
/// layers instead and must be drawn after the second one.
/// </remarks>
internal enum EntityRenderPass
{
    /// <summary>Everything that stands on the map, drawn below the topmost map layer.</summary>
    Ground,

    /// <summary>Aircraft and falling wrecks in the air, drawn above the topmost map layer.</summary>
    Airborne,
}
