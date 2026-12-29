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
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies creation of runtime mobile-unit state from compiled unit definitions.
/// </summary>
public sealed class UnitFactoryTests
{
    /// <summary>
    /// Verifies every fixed mobile-unit sprite relationship.
    /// </summary>
    /// <param name="definitionId">The stable mobile-unit definition identifier.</param>
    /// <param name="secondarySpriteId">The expected attached sprite identifier.</param>
    [Theory]
    [InlineData(52, 239)]
    [InlineData(53, 242)]
    [InlineData(54, 240)]
    [InlineData(55, 238)]
    [InlineData(56, 243)]
    [InlineData(57, 248)]
    [InlineData(60, 86)]
    [InlineData(61, 93)]
    [InlineData(62, 87)]
    [InlineData(63, 94)]
    [InlineData(66, 174)]
    [InlineData(67, 167)]
    [InlineData(68, 175)]
    [InlineData(69, 164)]
    [InlineData(70, 168)]
    [InlineData(71, 173)]
    [InlineData(125, 29)]
    public void FixedCompositeUnitGetsSecondarySprite(
        int definitionId,
        int secondarySpriteId)
    {
        MobileEntity unit = CreateUnit(definitionId);

        Assert.Equal(secondarySpriteId, unit.SecondarySprite?.SpriteId);
        Assert.Equal(unit.Direction, unit.SecondarySprite?.Direction);
        Assert.Equal(unit.BodyAngle, unit.SecondarySprite?.Angle);
    }

    /// <summary>
    /// Verifies that definitions without an attachment remain single-sprite units.
    /// </summary>
    [Theory]
    [InlineData(51)]
    [InlineData(58)]
    [InlineData(124)]
    public void SingleSpriteUnitHasNoSecondarySprite(int definitionId)
    {
        MobileEntity unit = CreateUnit(definitionId);

        Assert.Null(unit.SecondarySprite);
    }

    /// <summary>
    /// Verifies that a modular vehicle receives the upper sprite selected by its configuration.
    /// </summary>
    [Fact]
    public void PrototypeGetsConfiguredUpperSprite()
    {
        var configuration = new PrototypeConfiguration(PrototypeChassisSize.Large, 24);

        MobileEntity unit = UnitFactory.Create(
            UnitDefinitionCatalog.Get(139),
            FixedVector2.Zero,
            ownerId: 1,
            new Guid("00000000-0000-0000-0000-000000000002"),
            armorUpgradeLevel: 0,
            configuration.ToConfigurationWord());

        Assert.Equal(198, unit.SecondarySprite?.SpriteId);
        Assert.Equal(unit.Direction, unit.SecondarySprite?.Direction);
        Assert.Equal(unit.BodyAngle, unit.SecondarySprite?.Angle);
    }

    /// <summary>Creates one mobile unit with deterministic test identity.</summary>
    /// <param name="definitionId">The stable unit-definition identifier.</param>
    /// <returns>The created mobile entity.</returns>
    private static MobileEntity CreateUnit(int definitionId) => UnitFactory.Create(
        UnitDefinitionCatalog.Get(definitionId),
        FixedVector2.Zero,
        ownerId: 1,
        new Guid("00000000-0000-0000-0000-000000000001"),
        armorUpgradeLevel: 0);
}
