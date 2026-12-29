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
/// Holds the palette source and color variants for one rendering role.
/// </summary>
public sealed class GameSpritePaletteSelection
{
    /// <summary>Creates a palette selection for one rendering role.</summary>
    public GameSpritePaletteSelection(
        GameSpritePaletteRole role,
        GameSpritePaletteBinding binding,
        IEnumerable<string> paletteIds)
    {
        ArgumentNullException.ThrowIfNull(paletteIds);

        Role = role;
        Binding = binding;
        PaletteIds = Array.AsReadOnly(paletteIds.ToArray());
    }

    /// <summary>Gets the rendering role.</summary>
    public GameSpritePaletteRole Role { get; }

    /// <summary>Gets the palette source and color selection rule.</summary>
    public GameSpritePaletteBinding Binding { get; }

    /// <summary>Gets palette IDs in player-color order, grouped by faction when needed.</summary>
    public IReadOnlyList<string> PaletteIds { get; }

    /// <summary>Gets the palette ID for one player faction and color.</summary>
    /// <param name="playerColor">The zero-based player-color identifier.</param>
    /// <param name="playerFaction">The owner's faction when this sprite has no fixed faction.</param>
    public string GetPaletteId(
        int playerColor,
        GameSpriteFaction playerFaction = GameSpriteFaction.None)
    {
        if ((uint)playerColor >= GameRules.PlayerColorCount)
        {
            throw new ArgumentOutOfRangeException(nameof(playerColor));
        }

        int index = Binding == GameSpritePaletteBinding.LpkDefault ? 0 : playerColor;
        if (PaletteIds.Count == 3 * GameRules.PlayerColorCount)
        {
            if (playerFaction is not (GameSpriteFaction.Remnants or
                GameSpriteFaction.Ashborn or GameSpriteFaction.Mechanoids))
            {
                throw new ArgumentOutOfRangeException(nameof(playerFaction));
            }

            index += ((int)playerFaction - (int)GameSpriteFaction.Remnants) *
                GameRules.PlayerColorCount;
        }

        return PaletteIds[index];
    }
}
