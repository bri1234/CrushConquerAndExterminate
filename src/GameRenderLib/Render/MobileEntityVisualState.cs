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
/// Contains the presentation-only animation state of a mobile entity.
/// </summary>
/// <param name="AnimationIndex">The direct animation index.</param>
/// <param name="DirectionTableIndex">The direction table index, or minus one.</param>
/// <param name="Direction">The selected direction within the table.</param>
/// <param name="FrameIndex">The initial animation frame.</param>
/// <param name="IsAnimated">Whether MOBD timing advances the selected animation.</param>
internal readonly record struct MobileEntityVisualState(
    int AnimationIndex,
    int DirectionTableIndex,
    int Direction,
    int FrameIndex,
    bool IsAnimated);
