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

namespace GameCoreLib.Multiplayer.Lobby;

/// <summary>
/// Identifies one match option in the same stable order as the lobby buttons.
/// </summary>
public enum MultiplayerMatchOption
{
    /// <summary>The starting resource amount.</summary>
    Resources,

    /// <summary>The computer-player difficulty.</summary>
    AiSkill,

    /// <summary>The maximum available technology level.</summary>
    MaximumTech,

    /// <summary>Whether bunkers are enabled.</summary>
    Bunkers,

    /// <summary>The unit-data rule set.</summary>
    UnitData,

    /// <summary>The amount of oil deposits.</summary>
    OilDeposits,

    /// <summary>The fog-of-war mode.</summary>
    FogOfWar,

    /// <summary>The match victory condition.</summary>
    VictoryMode,

    /// <summary>The selected map.</summary>
    MapSelection,

    /// <summary>The start-position assignment mode.</summary>
    StartPositions,

    /// <summary>Whether the map preview is currently visible.</summary>
    MapPreview,
}

/// <summary>
/// Identifies the available amount of oil deposits.
/// </summary>
public enum MultiplayerOilDeposits
{
    /// <summary>Provides a low amount of oil deposits.</summary>
    Low,

    /// <summary>Provides the normal amount of oil deposits.</summary>
    Normal,

    /// <summary>Provides a high amount of oil deposits.</summary>
    High,

    /// <summary>Provides unlimited oil.</summary>
    Unlimited,
}

/// <summary>
/// Identifies how unexplored terrain and units outside the current sight range are displayed.
/// </summary>
public enum MultiplayerFogOfWarMode
{
    /// <summary>Displays the entire map and every unit.</summary>
    Off,

    /// <summary>Hides unexplored terrain but displays every unit in explored areas.</summary>
    Explored,

    /// <summary>Hides unexplored terrain and displays enemy units only in the current sight range.</summary>
    LineOfSight,
}

/// <summary>
/// Identifies the playing strength of computer-controlled participants.
/// </summary>
public enum MultiplayerAiSkill
{
    /// <summary>The lowest computer-player skill.</summary>
    Minimal,

    /// <summary>A low computer-player skill.</summary>
    Low,

    /// <summary>The normal computer-player skill.</summary>
    Normal,

    /// <summary>A high computer-player skill.</summary>
    High,

    /// <summary>The highest computer-player skill.</summary>
    Extreme,
}

/// <summary>
/// Identifies the unit-data rule set used by a match.
/// </summary>
public enum MultiplayerUnitDataMode
{
    /// <summary>Uses the standard unit data.</summary>
    Units,
}

/// <summary>
/// Identifies the condition that ends a multiplayer match.
/// </summary>
public enum MultiplayerVictoryMode
{
    /// <summary>The last surviving player wins after remaining alliances are dissolved.</summary>
    DeathMatch,

    /// <summary>The last surviving allied team wins together.</summary>
    AllyWin,
}

/// <summary>
/// Identifies how player start positions are assigned.
/// </summary>
public enum MultiplayerStartPositionMode
{
    /// <summary>Assigns start positions randomly.</summary>
    Random,

    /// <summary>Places allied team members near each other.</summary>
    Group,

    /// <summary>Uses a custom start-position assignment.</summary>
    Custom,
}

/// <summary>
/// Holds the configurable rules displayed beside the multiplayer match-option buttons.
/// </summary>
public sealed class MultiplayerMatchOptions
{
    private static readonly int[] ResourceValues = [2000, 3000, 5000, 7000, 10000, 15000, 500000];

    /// <summary>Gets or sets the starting resource amount.</summary>
    public int Resources { get; set; } = 5000;

    /// <summary>Gets or sets the computer-player difficulty.</summary>
    public MultiplayerAiSkill AiSkill { get; set; } = MultiplayerAiSkill.Normal;

    /// <summary>Gets or sets the maximum available technology level.</summary>
    public int MaximumTechLevel { get; set; } = 5;

    /// <summary>Gets or sets whether bunkers are enabled.</summary>
    public bool BunkersEnabled
    {
        get; set;
    }

    /// <summary>Gets or sets the unit-data rule set.</summary>
    public MultiplayerUnitDataMode UnitData { get; set; } = MultiplayerUnitDataMode.Units;

    /// <summary>Gets or sets the amount of oil deposits.</summary>
    public MultiplayerOilDeposits OilDeposits { get; set; } = MultiplayerOilDeposits.Normal;

    /// <summary>Gets or sets how unexplored terrain and units outside sight range are displayed.</summary>
    public MultiplayerFogOfWarMode FogOfWar { get; set; } = MultiplayerFogOfWarMode.LineOfSight;

    /// <summary>Gets or sets the victory condition.</summary>
    public MultiplayerVictoryMode VictoryMode { get; set; } = MultiplayerVictoryMode.DeathMatch;

    /// <summary>Gets or sets the selected map name.</summary>
    public string MapSelection { get; set; } = "NONE";

    /// <summary>Gets or sets the start-position assignment mode.</summary>
    public MultiplayerStartPositionMode StartPositions { get; set; } = MultiplayerStartPositionMode.Random;

    /// <summary>Gets or sets whether the map preview is visible.</summary>
    public bool IsPreviewMapVisible
    {
        get; set;
    }

    /// <summary>
    /// Applies one user-selectable match-option change.
    /// </summary>
    /// <param name="option">The option selected in the lobby.</param>
    /// <param name="direction">One to select the next value or minus one for the previous value.</param>
    /// <param name="mapNames">The loaded map names available to map selection.</param>
    /// <returns><see langword="true"/> when the option changed.</returns>
    public bool Change(
        MultiplayerMatchOption option,
        int direction,
        IReadOnlyList<string> mapNames)
    {
        ArgumentNullException.ThrowIfNull(mapNames);
        if (direction is not (-1 or 1))
        {
            throw new ArgumentOutOfRangeException(nameof(direction));
        }

        switch (option)
        {
            case MultiplayerMatchOption.Resources:
                CycleResources(direction);
                break;
            case MultiplayerMatchOption.AiSkill:
                AiSkill = (MultiplayerAiSkill)CycleValue(
                    (int)AiSkill,
                    (int)MultiplayerAiSkill.Minimal,
                    (int)MultiplayerAiSkill.Extreme,
                    direction);
                break;
            case MultiplayerMatchOption.MaximumTech:
                MaximumTechLevel = CycleValue(MaximumTechLevel, 1, 5, direction);
                break;
            case MultiplayerMatchOption.Bunkers:
                BunkersEnabled = !BunkersEnabled;
                break;
            case MultiplayerMatchOption.UnitData:
                return false;
            case MultiplayerMatchOption.OilDeposits:
                OilDeposits = (MultiplayerOilDeposits)CycleValue(
                    (int)OilDeposits,
                    (int)MultiplayerOilDeposits.Low,
                    (int)MultiplayerOilDeposits.Unlimited,
                    direction);
                break;
            case MultiplayerMatchOption.FogOfWar:
                FogOfWar = (MultiplayerFogOfWarMode)CycleValue(
                    (int)FogOfWar,
                    (int)MultiplayerFogOfWarMode.Off,
                    (int)MultiplayerFogOfWarMode.LineOfSight,
                    direction);
                break;
            case MultiplayerMatchOption.VictoryMode:
                VictoryMode = VictoryMode == MultiplayerVictoryMode.DeathMatch
                    ? MultiplayerVictoryMode.AllyWin
                    : MultiplayerVictoryMode.DeathMatch;
                break;
            case MultiplayerMatchOption.MapSelection:
                if (mapNames.Count == 0)
                {
                    return false;
                }

                CycleMapSelection(mapNames, direction);
                break;
            case MultiplayerMatchOption.StartPositions:
                StartPositions = (MultiplayerStartPositionMode)CycleValue(
                    (int)StartPositions,
                    (int)MultiplayerStartPositionMode.Random,
                    (int)MultiplayerStartPositionMode.Custom,
                    direction);
                break;
            case MultiplayerMatchOption.MapPreview:
                IsPreviewMapVisible = !IsPreviewMapVisible;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(option));
        }

        return true;
    }

    /// <summary>
    /// Determines whether a resource amount is supported by the lobby.
    /// </summary>
    /// <param name="resources">The resource amount to validate.</param>
    /// <returns><see langword="true"/> for one of the seven supported values.</returns>
    public static bool IsValidResources(int resources) => ResourceValues.Contains(resources);

    /// <summary>
    /// Gets the compact English display value for one lobby option.
    /// </summary>
    /// <param name="option">The option whose value should be displayed.</param>
    /// <returns>The compact display value.</returns>
    public string GetDisplayValue(MultiplayerMatchOption option) => option switch
    {
        MultiplayerMatchOption.Resources => Resources.ToString(),
        MultiplayerMatchOption.AiSkill => AiSkill.ToString().ToUpperInvariant(),
        MultiplayerMatchOption.MaximumTech => MaximumTechLevel.ToString(),
        MultiplayerMatchOption.Bunkers => BunkersEnabled ? "ON" : "OFF",
        MultiplayerMatchOption.UnitData => UnitData.ToString().ToUpperInvariant(),
        MultiplayerMatchOption.OilDeposits => OilDeposits.ToString().ToUpperInvariant(),
        MultiplayerMatchOption.FogOfWar => FogOfWar switch
        {
            MultiplayerFogOfWarMode.Off => "OFF",
            MultiplayerFogOfWarMode.Explored => "EXPLORED",
            MultiplayerFogOfWarMode.LineOfSight => "LINE OF SIGHT",
            _ => throw new ArgumentOutOfRangeException(nameof(FogOfWar)),
        },
        MultiplayerMatchOption.VictoryMode => VictoryMode == MultiplayerVictoryMode.DeathMatch
            ? "DEATH MATCH"
            : "ALLY WIN",
        MultiplayerMatchOption.MapSelection => MapSelection,
        MultiplayerMatchOption.StartPositions => StartPositions.ToString().ToUpperInvariant(),
        MultiplayerMatchOption.MapPreview => IsPreviewMapVisible ? "ON" : "OFF",
        _ => throw new ArgumentOutOfRangeException(nameof(option)),
    };

    /// <summary>
    /// Cycles the resource amount through the supported values.
    /// </summary>
    /// <param name="direction">One to advance or minus one to go back.</param>
    private void CycleResources(int direction)
    {
        int index = Array.IndexOf(ResourceValues, Resources);
        if (index < 0)
        {
            Resources = direction > 0 ? ResourceValues[0] : ResourceValues[^1];
            return;
        }

        Resources = ResourceValues[(index + direction + ResourceValues.Length) % ResourceValues.Length];
    }

    /// <summary>
    /// Cycles the selected map through the loaded multiplayer maps.
    /// </summary>
    /// <param name="mapNames">The loaded map names in selection order.</param>
    /// <param name="direction">One to advance or minus one to go back.</param>
    private void CycleMapSelection(IReadOnlyList<string> mapNames, int direction)
    {
        int selectedIndex = -1;
        for (int index = 0; index < mapNames.Count; index++)
        {
            if (string.Equals(MapSelection, mapNames[index], StringComparison.OrdinalIgnoreCase))
            {
                selectedIndex = index;
                break;
            }
        }

        int nextIndex = selectedIndex < 0
            ? direction > 0 ? 0 : mapNames.Count - 1
            : (selectedIndex + direction + mapNames.Count) % mapNames.Count;
        MapSelection = mapNames[nextIndex];
    }

    /// <summary>
    /// Cycles an integer through an inclusive range in either direction.
    /// </summary>
    /// <param name="value">The current value.</param>
    /// <param name="minimum">The inclusive minimum value.</param>
    /// <param name="maximum">The inclusive maximum value.</param>
    /// <param name="direction">One to advance or minus one to go back.</param>
    /// <returns>The adjacent value with wrap-around.</returns>
    private static int CycleValue(int value, int minimum, int maximum, int direction)
    {
        if (value < minimum || value > maximum)
        {
            return direction > 0 ? minimum : maximum;
        }

        int valueCount = maximum - minimum + 1;
        return minimum + (value - minimum + direction + valueCount) % valueCount;
    }
}
