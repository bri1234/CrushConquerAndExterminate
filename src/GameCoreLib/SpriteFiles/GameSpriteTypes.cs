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
/// Identifies the gameplay category associated with a sprite resource.
/// </summary>
public enum GameSpriteCategory
{
    /// <summary>
    /// The sprite has no supported entity category.
    /// </summary>
    Other,

    /// <summary>
    /// The sprite represents a building or a building component.
    /// </summary>
    Building,

    /// <summary>
    /// The sprite represents a ground vehicle or a vehicle component.
    /// </summary>
    Vehicle,

    /// <summary>
    /// The sprite represents an aircraft or an aircraft component.
    /// </summary>
    Aircraft,
}

/// <summary>
/// Identifies the palette source and selection rule used to color a sprite frame.
/// </summary>
public enum GameSpritePaletteBinding
{
    /// <summary>Uses the frame palette without modification.</summary>
    LpkDefault,

    /// <summary>Selects a player color block from the frame palette.</summary>
    LpkPlayerColor,

    /// <summary>
    /// Selects a palette from <c>spritet.pal</c> by faction and player color.
    /// </summary>
    SpriteT,

    /// <summary>
    /// Selects a palette from <c>spriteb.pal</c> by faction and player color.
    /// </summary>
    SpriteB,
}

/// <summary>
/// Identifies the rendering use that selects a frame palette.
/// </summary>
public enum GameSpritePaletteRole
{
    /// <summary>The normal object or sprite use.</summary>
    Primary,

    /// <summary>A projectile, impact, death, or other visual effect.</summary>
    Effect,
}

/// <summary>
/// Identifies a faction used by faction-colored sprites.
/// </summary>
public enum GameSpriteFaction
{
    /// <summary>
    /// The sprite is not associated with a faction.
    /// </summary>
    None,

    /// <summary>
    /// The sprite belongs to the Remnants faction.
    /// </summary>
    Remnants,

    /// <summary>
    /// The sprite belongs to the Ashborn faction.
    /// </summary>
    Ashborn,

    /// <summary>
    /// The sprite belongs to the Mechanoids faction.
    /// </summary>
    Mechanoids,
}

/// <summary>
/// Stores a three-dimensional integer point used to attach sprite components.
/// </summary>
/// <param name="Id">The format-specific point identifier.</param>
/// <param name="X">The horizontal coordinate in pixels.</param>
/// <param name="Y">The vertical coordinate in pixels.</param>
/// <param name="Z">The depth coordinate in pixels.</param>
public readonly record struct GameSpriteAttachmentPoint(uint Id, int X, int Y, int Z);

/// <summary>
/// Stores a three-dimensional collision box associated with a sprite frame.
/// </summary>
/// <param name="CollisionType">The collision channel or special collision type.</param>
/// <param name="MinX">The minimum horizontal coordinate in pixels.</param>
/// <param name="MinY">The minimum vertical coordinate in pixels.</param>
/// <param name="MinZ">The minimum depth coordinate in pixels.</param>
/// <param name="MaxX">The maximum horizontal coordinate in pixels.</param>
/// <param name="MaxY">The maximum vertical coordinate in pixels.</param>
/// <param name="MaxZ">The maximum depth coordinate in pixels.</param>
public readonly record struct GameSpriteCollisionBox(
    int CollisionType,
    int MinX,
    int MinY,
    int MinZ,
    int MaxX,
    int MaxY,
    int MaxZ);
