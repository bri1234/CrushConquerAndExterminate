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

namespace GameApp.Audio;

/// <summary>Resolves local gameplay events to sound identifiers.</summary>
internal static class GameplaySoundIdResolver
{
    /// <summary>The common valid in-game UI selection sound.</summary>
    internal const int ValidUiSelection = 165;

    /// <summary>The common sound of a rejected or blocked UI action.</summary>
    internal const int InvalidUiAction = 166;

    /// <summary>
    /// Resolves one semantic event for a playable faction.
    /// </summary>
    /// <param name="kind">The semantic gameplay event.</param>
    /// <param name="faction">The local player's faction.</param>
    /// <param name="isOilExtractor">Whether the event concerns an oil extractor.</param>
    /// <returns>The direct SOUN slot identifier.</returns>
    internal static int Resolve(
        GameplaySoundEventKind kind,
        GameSpriteFaction faction,
        bool isOilExtractor = false)
    {
        int factionOffset = faction switch
        {
            GameSpriteFaction.Remnants => 0,
            GameSpriteFaction.Ashborn => 41,
            GameSpriteFaction.Mechanoids => 82,
            _ => throw new ArgumentOutOfRangeException(nameof(faction)),
        };
        return kind switch
        {
            GameplaySoundEventKind.ConstructionStarted => 167,
            GameplaySoundEventKind.BuildingCompleted => factionOffset,
            GameplaySoundEventKind.BuildingDestroyed => factionOffset + (isOilExtractor ? 9 : 1),
            GameplaySoundEventKind.BuildingRecycled => factionOffset + 2,
            GameplaySoundEventKind.BuildingAttacked => factionOffset + (isOilExtractor ? 8 : 3),
            GameplaySoundEventKind.ResearchStarted => factionOffset + 12,
            GameplaySoundEventKind.ResearchPaused => factionOffset + 10,
            GameplaySoundEventKind.ResearchCompleted => factionOffset + 11,
            GameplaySoundEventKind.ResourceLow => factionOffset + 5,
            GameplaySoundEventKind.ResourceDepleted => factionOffset + 6,

            // Weapon sounds come from the weapon descriptor, not from the faction table.
            GameplaySoundEventKind.WeaponFired or
                GameplaySoundEventKind.WeaponImpact or
                GameplaySoundEventKind.Destruction or
                GameplaySoundEventKind.FenceArcSwitched =>
                throw new ArgumentException(
                    $"The sound of {kind} is carried by the event itself.",
                    nameof(kind)),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }
}
