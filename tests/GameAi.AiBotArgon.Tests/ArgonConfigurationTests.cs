/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using Xunit;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies how Argon reads the configuration identifier of its lobby slot.</summary>
public sealed class ArgonConfigurationTests
{
    /// <summary>Each preset, and no configuration at all, yields its relative priorities.</summary>
    [Theory]
    [InlineData(null, 1, 1, 1)]
    [InlineData("balanced", 1, 1, 1)]
    [InlineData("economy", 0, 0, 1)]
    [InlineData("defensive", 1, 0, 1)]
    [InlineData("aggressive", 0, 1, 1)]
    public void PresetsYieldTheirPriorities(string? id, double defense, double attack, double economy) =>
        Assert.Equal(new ArgonConfiguration(defense, attack, economy), ArgonConfiguration.Parse(id));

    /// <summary>A literal gives explicit priorities in invariant notation.</summary>
    [Fact]
    public void LiteralGivesExplicitPriorities() =>
        Assert.Equal(new ArgonConfiguration(0.5, 0, 1), ArgonConfiguration.Parse("priorities:0.5:0:1"));

    /// <summary>Unknown presets, the removed strategy configurations and malformed or out-of-range literals are rejected.</summary>
    [Theory]
    [InlineData("Balanced")]
    [InlineData("xenon")]
    [InlineData("priorities:1:1")]
    [InlineData("priorities:1:1:1:1")]
    [InlineData("priorities:0,5:0:1")]
    [InlineData("priorities:a:0:1")]
    [InlineData("priorities:1:1:2")]
    [InlineData("priorities:-1:0:1")]
    [InlineData("strategy:random")]
    [InlineData("strategy:oil-expansion")]
    public void InvalidConfigurationsAreRejected(string id) =>
        Assert.ThrowsAny<ArgumentException>(() => ArgonConfiguration.Parse(id));

    /// <summary>The factory offers the four presets to the lobby, the default first.</summary>
    [Fact]
    public void FactoryOffersThePresets() =>
        Assert.Equal(["balanced", "economy", "defensive", "aggressive"],
            new ArgonPlayerAiFactory().Configurations.Select(configuration => configuration.Id));
}
