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

using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Multiplayer;

/// <summary>Calculates the multiplayer rating and resolves its faction rank name.</summary>
public static class MatchRating
{
    /// <summary>The eleven rank labels per faction, from worst to best.</summary>
    private static readonly string[][] RankNames =
    [
        ["11. Potato Peeler", "10. Pacifist", "9. Cannon Fodder", "8. Sergeant Major",
         "7. GSG 9", "6. Veteran", "5. War Hero", "4. General", "3. Supremo",
         "2. Presidente", "1. Superman"],
        ["11. Symmetrical", "10. Barely Mutated", "9. Beast Keeper", "8. Young Tough",
         "7. Scourge Rat", "6. Warrior", "5. Leader", "4. Great Chief",
         "3. Skull Splitter", "2. Great Stinker", "1. Totally Mutated"],
        ["11. Run of the Mill", "10. Number Cruncher", "9. Word Processor", "8. Vending Machine",
         "7. Chess Computer", "6. RISC Processor", "5. AI Strategist", "4. Deep Thought",
         "3. Mainframe", "2. Deep Blue", "1. Self-Aware"],
    ];

    /// <summary>Gets the rank index, truncating the kill/loss ratio and capping at ten.</summary>
    public static int GetRankIndex(int kills, int losses)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(kills);
        ArgumentOutOfRangeException.ThrowIfNegative(losses);
        return (int)Math.Min(10, 4L * kills / ((long)losses + 1));
    }

    /// <summary>Gets the faction-specific name for a validated rank index.</summary>
    public static string GetRankName(GameSpriteFaction faction, int rankIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rankIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rankIndex, 10);
        int factionIndex = faction switch
        {
            GameSpriteFaction.Remnants => 0,
            GameSpriteFaction.Ashborn => 1,
            GameSpriteFaction.Mechanoids => 2,
            _ => throw new ArgumentOutOfRangeException(nameof(faction)),
        };
        return RankNames[factionIndex][rankIndex];
    }
}
