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

using GameCoreLib.Ai;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the implementation-neutral selection of a computer player and its configuration.
/// </summary>
public sealed class PlayerAiSelectionTests
{
    /// <summary>Verifies that both identifiers are retained without being interpreted by the core.</summary>
    [Fact]
    public void SelectionRetainsFactoryAndConfigurationIdentifiers()
    {
        var selection = new PlayerAiSelection("cody", "aggressive-v3");

        Assert.Equal("cody", selection.FactoryId);
        Assert.Equal("aggressive-v3", selection.ConfigurationId);
    }

    /// <summary>Verifies that omitting a configuration selects the factory's default.</summary>
    [Fact]
    public void ConfigurationIdentifierIsOptional()
    {
        var selection = new PlayerAiSelection("basic");

        Assert.Null(selection.ConfigurationId);
    }

    /// <summary>Verifies that a factory identifier always contains a usable catalog key.</summary>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void FactoryIdentifierMustNotBeBlank(string factoryId)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() =>
            new PlayerAiSelection(factoryId));

        Assert.Equal("factoryId", exception.ParamName);
    }

    /// <summary>Verifies that a present configuration identifier is usable by its factory.</summary>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void ConfigurationIdentifierMustNotBeBlank(string configurationId)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() =>
            new PlayerAiSelection("cody", configurationId));

        Assert.Equal("configurationId", exception.ParamName);
    }
}
