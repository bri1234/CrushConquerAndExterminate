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
/// Describes one prototype design saved on a numbered slot of a vehicle factory.
/// </summary>
/// <param name="SlotIndex">The zero-based slot holding the design.</param>
/// <param name="Configuration">The mounted chassis, weapon, and support modules.</param>
public readonly record struct PrototypeDesign(int SlotIndex, PrototypeConfiguration Configuration)
{
    /// <summary>Gets the price the configurator charges for the design.</summary>
    public int Cost => Configuration.TotalCost;

    /// <summary>Gets the production duration of the design in seconds.</summary>
    public int ProductionTimeSeconds => Configuration.TotalProductionTimeSeconds;

    /// <summary>Gets the combined chassis and weapon icon shown on the slot.</summary>
    public int SidebarIconIndex => PrototypeIconTable.GetIconIndex(Configuration);

    /// <summary>Gets the composed display name of the design.</summary>
    public string Name => PrototypeNameBuilder.Build(Configuration);

    /// <summary>Gets the configuration word identifying the product of a build order.</summary>
    public ushort ConfigurationWord => Configuration.ToConfigurationWord();
}
