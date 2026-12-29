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

namespace GameCoreLib.Production.Prototypes;

/// <summary>
/// Resolves the sidebar icon of one saved prototype design.
/// </summary>
public static class PrototypeIconTable
{
    /// <summary>Marks a chassis and weapon-group combination without a combined icon.</summary>
    private const int NoIcon = 0;

    private static readonly int[][] CombinedIcons =
    [
        [77, NoIcon, NoIcon, 78, NoIcon, NoIcon, 79, NoIcon, NoIcon, NoIcon, NoIcon],
        [80, NoIcon, 81, 82, 83, 84, 85, 86, NoIcon, NoIcon, NoIcon],
        [87, 88, 89, 90, 91, 92, 93, 94, 95, 96, 97],
    ];

    /// <summary>
    /// Gets the combined icon of one saved design.
    /// </summary>
    /// <param name="configuration">The saved design.</param>
    /// <returns>The BLIT slot-2 icon index of the chassis and weapon combination.</returns>
    public static int GetIconIndex(PrototypeConfiguration configuration)
    {
        if (!TryGetIconIndex(configuration, out int iconIndex))
        {
            throw new ArgumentOutOfRangeException(
                nameof(configuration),
                "The chassis and weapon combination has no combined icon.");
        }

        return iconIndex;
    }

    /// <summary>
    /// Tries to get the combined icon of one saved design.
    /// </summary>
    /// <param name="configuration">The saved design.</param>
    /// <param name="iconIndex">Receives the BLIT slot-2 icon index.</param>
    /// <returns>
    /// <see langword="true"/> when the combination has an icon. Every combination that stays within
    /// the load capacity of its chassis has one.
    /// </returns>
    public static bool TryGetIconIndex(PrototypeConfiguration configuration, out int iconIndex)
    {
        iconIndex = CombinedIcons[(int)configuration.ChassisSize][
            PrototypeModuleCatalog.GetWeaponGroup(configuration.WeaponIndex)];
        return iconIndex != NoIcon;
    }
}
