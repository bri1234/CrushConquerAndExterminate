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

using System.Text;

namespace GameCoreLib.Production.Prototypes;

/// <summary>
/// Composes the display name of one saved prototype design.
/// </summary>
public static class PrototypeNameBuilder
{
    /// <summary>The marker character appended for the first support module.</summary>
    private const char FirstSupportModuleMarker = '\u008B';

    /// <summary>
    /// Composes the display name of one design.
    /// </summary>
    /// <param name="configuration">The saved design.</param>
    /// <returns>The composed name shown on the saved design slot.</returns>
    public static string Build(PrototypeConfiguration configuration)
    {
        var name = new StringBuilder()
            .Append(PrototypeModuleCatalog.Get(
                PrototypeModuleCatalog.GetChassisIndex(configuration.ChassisSize)).Name)
            .Append(PrototypeModuleCatalog.Get(configuration.WeaponIndex).Name);
        foreach (PrototypeModule module in configuration.GetSupportModules())
        {
            name.Append((char)(FirstSupportModuleMarker +
                module.Index - PrototypeModuleCatalog.FirstSupportIndex));
        }

        return name.ToString();
    }
}
