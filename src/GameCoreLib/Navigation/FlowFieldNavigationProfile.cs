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

using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>
/// Identifies unit definitions with identical static flow-field traversal behavior.
/// </summary>
/// <param name="MovementType">The air or ground movement type.</param>
/// <param name="MovementMask">The accepted terrain groups.</param>
/// <param name="SizeInTiles">The square navigation footprint size.</param>
internal readonly record struct FlowFieldNavigationProfile(
    UnitMovementType MovementType,
    int MovementMask,
    int SizeInTiles)
{
    /// <summary>
    /// Creates a profile from one unit definition.
    /// </summary>
    /// <param name="definition">The source movement definition.</param>
    /// <returns>The compatible flow-field profile.</returns>
    internal static FlowFieldNavigationProfile Create(UnitDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return new FlowFieldNavigationProfile(
            definition.MovementType,
            definition.MovementMask,
            definition.NavigationSizeInTiles);
    }
}
