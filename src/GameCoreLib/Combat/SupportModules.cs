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

using GameCoreLib.Entity;
using GameCoreLib.Production.Prototypes;

namespace GameCoreLib.Combat;

/// <summary>
/// Reads the support modules a modular vehicle was built with.
/// </summary>
/// <remarks>
/// A prototype vehicle carries its design in a single configuration word rather than in its
/// definition, so every rule that depends on a mounted module has to unpack it from there.
/// </remarks>
public static class SupportModules
{
    /// <summary>The numerator of the speed module's movement factor.</summary>
    public const int SpeedBonusNumerator = 3;

    /// <summary>The denominator of the speed module's movement factor.</summary>
    public const int SpeedBonusDenominator = 2;

    /// <summary>
    /// Determines whether one unit was built with a support module.
    /// </summary>
    /// <param name="unit">The unit to inspect.</param>
    /// <param name="module">The support module to look for.</param>
    /// <returns>Whether the module is part of the unit's design.</returns>
    public static bool Has(MobileEntity unit, PrototypeSupportModules module)
    {
        ArgumentNullException.ThrowIfNull(unit);
        return TryGetConfiguration(unit, out PrototypeConfiguration configuration) &&
            configuration.HasSupportModule(module);
    }

    /// <summary>
    /// Reads the prototype design one unit was built from.
    /// </summary>
    /// <param name="unit">The unit to inspect.</param>
    /// <param name="configuration">Receives the design.</param>
    /// <returns>Whether the unit is a modular vehicle at all.</returns>
    public static bool TryGetConfiguration(
        MobileEntity unit,
        out PrototypeConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(unit);
        configuration = default;
        return unit.PrototypeConfigurationWord != 0 &&
            PrototypeConfiguration.TryFromConfigurationWord(
                (ushort)unit.PrototypeConfigurationWord,
                out configuration);
    }
}
