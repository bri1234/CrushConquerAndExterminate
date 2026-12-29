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
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies the built-in classifications of known sprites.</summary>
public sealed class SpriteClassifierTests
{
    /// <summary>
    /// Verifies that every modular prototype chassis is classified as a vehicle.
    /// </summary>
    /// <param name="spriteId">The prototype chassis sprite identifier.</param>
    [Theory]
    [InlineData(42)]
    [InlineData(43)]
    [InlineData(44)]
    [InlineData(121)]
    [InlineData(122)]
    [InlineData(123)]
    [InlineData(193)]
    [InlineData(194)]
    [InlineData(195)]
    public void PrototypeChassisSpriteIsVehicle(int spriteId)
    {
        var classifier = new SpriteClassifier();

        Assert.Equal(GameSpriteCategory.Vehicle, classifier.Classify(spriteId));
    }

    /// <summary>
    /// Verifies that every prototype unit definition references a vehicle sprite.
    /// </summary>
    [Fact]
    public void PrototypeUnitDefinitionsReferenceVehicleSprites()
    {
        var classifier = new SpriteClassifier();

        foreach (UnitDefinition definition in UnitDefinitionCatalog.All.Where(
            definition => PrototypeChassisResolver.IsChassisDefinition(definition.DefinitionId)))
        {
            Assert.Equal(ProductionProductKind.Vehicle, definition.Kind);
            Assert.Equal(GameSpriteCategory.Vehicle, classifier.Classify(definition.SpriteId));
        }
    }

    /// <summary>
    /// Verifies that the vehicles and aircraft of tech bunkers reference sprites of their kind, which the
    /// renderer requires before it draws them.
    /// </summary>
    [Fact]
    public void BunkerUnitDefinitionsReferenceSpritesOfTheirKind()
    {
        var classifier = new SpriteClassifier();
        foreach (UnitDefinition definition in UnitDefinitionCatalog.BunkerUnits)
        {
            GameSpriteCategory expected = definition.Kind == ProductionProductKind.Aircraft
                ? GameSpriteCategory.Aircraft
                : GameSpriteCategory.Vehicle;
            Assert.Equal(expected, classifier.Classify(definition.SpriteId));
            if (definition.SecondarySpriteId is int secondarySpriteId)
            {
                Assert.Equal(expected, classifier.Classify(secondarySpriteId));
            }
        }
    }
}
