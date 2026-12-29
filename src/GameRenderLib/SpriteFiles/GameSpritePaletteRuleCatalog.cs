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

/// <summary>Selects a palette for each sprite role.</summary>
internal static class GameSpritePaletteRuleCatalog
{
    private static readonly HashSet<int> SpriteTIds =
    [
        27, 41, 55, 56, 57, 58, 59, 60, 61, 62, 63, 64,
        77, 78, 79, 80, 107, 120, 134, 135, 136, 137, 138, 139,
        140, 141, 142, 155, 156, 157, 158, 179, 192, 208, 209,
        210, 211, 212, 213, 214, 215, 216, 231, 232, 233, 234,
        256, 257,
    ];

    private static readonly HashSet<int> SpriteBIds =
    [
        23, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 95,
        110, 111, 112, 113, 114, 115, 116, 117, 118, 119, 176,
        182, 183, 184, 185, 186, 187, 188, 189, 190, 191, 249,
    ];

    private static readonly HashSet<int> LocalPlayerColorIds =
    [
        0, 3, 18, 19, 26, 28, 29, 30, 42, 43, 44,
        65, 66, 67, 68, 69, 70, 71, 72, 73, 74, 75, 76,
        81, 82, 83, 84, 85, 86, 87, 88, 93, 94, 96,
        106, 108, 109, 121, 122, 123, 144, 145, 146, 147, 148, 149,
        150, 151, 152, 153, 154, 159, 160, 161, 162, 163, 164, 165,
        166, 167, 168, 173, 174, 175, 177, 178, 180, 181,
        193, 194, 195, 217, 218, 219, 220, 221, 222, 223, 224,
        225, 226, 227, 228, 229, 230, 235, 236, 237, 238, 239, 240,
        241, 242, 243, 248, 250, 253, 258, 259, 260, 261, 262,
        263, 264, 265, 266,
    ];

    /// <summary>Gets the normal object palette source for a sprite.</summary>
    internal static GameSpritePaletteBinding GetPrimaryBinding(int spriteId)
    {
        if (SpriteTIds.Contains(spriteId))
        {
            return GameSpritePaletteBinding.SpriteT;
        }

        if (SpriteBIds.Contains(spriteId))
        {
            return GameSpritePaletteBinding.SpriteB;
        }

        return LocalPlayerColorIds.Contains(spriteId)
            ? GameSpritePaletteBinding.LpkPlayerColor
            : GameSpritePaletteBinding.LpkDefault;
    }

    /// <summary>Gets a role-specific palette source when it differs from the normal object.</summary>
    internal static GameSpritePaletteBinding? GetAlternateBinding(
        int spriteId,
        GameSpritePaletteRole role)
    {
        if (role == GameSpritePaletteRole.Effect && spriteId is 0 or 60 or 63 or 215)
        {
            return GameSpritePaletteBinding.LpkDefault;
        }

        return null;
    }
}
