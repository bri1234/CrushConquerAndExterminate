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

namespace GameCoreLib.Combat;

/// <summary>
/// Stores the position of one weapon muzzle relative to the entity carrying it.
/// </summary>
/// <remarks>
/// The offset is the attachment point of the frame the shooter shows while it fires, in the
/// same screen-pixel space as an entity position. It already contains the constant offset an
/// attached turret sprite is drawn at, so a muzzle can be added to the entity position
/// directly.
/// </remarks>
/// <param name="XInPixels">The horizontal offset in pixels.</param>
/// <param name="YInPixels">The vertical offset in pixels, negative towards the top.</param>
public readonly record struct MuzzleOffset(int XInPixels, int YInPixels);
