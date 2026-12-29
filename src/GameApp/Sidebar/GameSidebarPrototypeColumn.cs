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

using GameCoreLib.Production.Prototypes;

namespace GameApp.Sidebar;

/// <summary>
/// Represents the prototype column of one vehicle factory.
/// </summary>
/// <param name="FactoryId">The vehicle factory owning the column.</param>
/// <param name="ColumnNumber">The one-based column label shown in the sidebar and on the map.</param>
/// <param name="FactoryUpgradeLevel">The upgrade level unlocking chassis and support modules.</param>
/// <param name="IsConfiguratorAvailable">
/// Whether the configurator can assemble a design from the currently unlocked modules.
/// </param>
/// <param name="Designs">The designs currently saved on the factory slots.</param>
/// <remarks>
/// The column always shows the configurator button followed by the seven design slots, so an empty
/// slot keeps its position instead of closing the gap.
/// </remarks>
internal readonly record struct GameSidebarPrototypeColumn(
    Guid FactoryId,
    int ColumnNumber,
    int FactoryUpgradeLevel,
    bool IsConfiguratorAvailable,
    IReadOnlyList<PrototypeDesign> Designs)
{
    /// <summary>Gets the number of tiles the column occupies.</summary>
    internal static int TileCount => PrototypeDesignStore.SlotCount + 1;

    /// <summary>
    /// Gets the design saved on one slot.
    /// </summary>
    /// <param name="slotIndex">The zero-based design slot.</param>
    /// <returns>The saved design, or <see langword="null"/> for an empty slot.</returns>
    internal PrototypeDesign? GetDesign(int slotIndex)
    {
        foreach (PrototypeDesign design in Designs)
        {
            if (design.SlotIndex == slotIndex)
            {
                return design;
            }
        }

        return null;
    }
}
