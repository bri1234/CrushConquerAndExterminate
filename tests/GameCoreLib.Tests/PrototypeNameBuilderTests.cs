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
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the composed display names of saved prototype designs.
/// </summary>
public sealed class PrototypeNameBuilderTests
{
    /// <summary>
    /// Verifies that the chassis and weapon names are concatenated without a separator.
    /// </summary>
    [Fact]
    public void NameConcatenatesChassisAndWeapon()
    {
        Assert.Equal(
            "SmallRadar",
            PrototypeNameBuilder.Build(new PrototypeConfiguration(PrototypeChassisSize.Small, 9)));
        Assert.Equal(
            "LargeSpirit Arrow Turret",
            PrototypeNameBuilder.Build(new PrototypeConfiguration(PrototypeChassisSize.Large, 22)));
    }

    /// <summary>
    /// Verifies that every mounted support module appends its marker character.
    /// </summary>
    [Fact]
    public void NameAppendsOneMarkerPerSupportModule()
    {
        PrototypeConfiguration design = new PrototypeConfiguration(PrototypeChassisSize.Small, 9)
            .WithSupportModule(37, true)
            .WithSupportModule(33, true);
        Assert.Equal("SmallRadar\u008B\u008F", PrototypeNameBuilder.Build(design));

        PrototypeConfiguration complete = new PrototypeConfiguration(PrototypeChassisSize.Large, 9)
            .WithSupportModule(33, true)
            .WithSupportModule(34, true)
            .WithSupportModule(35, true)
            .WithSupportModule(36, true)
            .WithSupportModule(37, true);
        Assert.Equal(
            "LargeRadar\u008B\u008C\u008D\u008E\u008F",
            PrototypeNameBuilder.Build(complete));
    }
}
