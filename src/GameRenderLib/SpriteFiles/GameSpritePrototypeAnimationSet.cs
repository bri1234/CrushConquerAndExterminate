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

namespace GameCoreLib.SpriteFiles;

/// <summary>
/// Contains the directional animations of one modular-vehicle upper assembly.
/// </summary>
public sealed class GameSpritePrototypeAnimationSet
{
    /// <summary>Creates one upper-assembly animation set.</summary>
    /// <param name="weaponIndex">The prototype module-table index.</param>
    /// <param name="layer">The upper sprite and its state-dependent banks.</param>
    public GameSpritePrototypeAnimationSet(
        int weaponIndex,
        GameSpriteDirectionalAnimationLayer layer)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(weaponIndex);
        ArgumentNullException.ThrowIfNull(layer);
        WeaponIndex = weaponIndex;
        Layer = layer;
    }

    /// <summary>Gets the prototype module-table index.</summary>
    public int WeaponIndex
    {
        get;
    }

    /// <summary>Gets the upper sprite and its directional banks.</summary>
    public GameSpriteDirectionalAnimationLayer Layer
    {
        get;
    }
}
