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

using GameAi.AiBotArgon;
using GameCoreLib.Multiplayer.Lobby;
using Xunit;

namespace GameHeadlessApp.Tests;

/// <summary>Verifies command-line parsing and validation of the headless application.</summary>
public sealed class HeadlessCommandLineOptionsTests
{
    /// <summary>Model selection is explicit and never changes the requested player slots.</summary>
    [Fact]
    public void NeonBundleSelectionIsExplicit()
    {
        Assert.Null(Parse().NeonModelsPath);
        var options = Parse("--players", "1:remnants:normal:1:neon,2:ashborn:none:2", "--neon-models", "bundle.json");
        Assert.Equal("bundle.json", options.NeonModelsPath);
        Assert.Equal("neon", options.Players[0].AiSelection?.FactoryId);
        Assert.Null(options.Players[1].AiSelection);
        Assert.Throws<ArgumentException>(() => Parse("--neon-models", "first.json", "--neon-models", "second.json"));
    }

    /// <summary>A combat balance file is optional, and writing the template needs no installation.</summary>
    [Fact]
    public void CombatBalanceOptionsAreParsed()
    {
        HeadlessCommandLineOptions defaults = Parse();
        Assert.Null(defaults.CombatBalancePath);
        Assert.Null(defaults.WriteCombatBalancePath);

        Assert.Equal("balance.json", Parse("--combat-balance", "balance.json").CombatBalancePath);
        Assert.Equal("balance.json", HeadlessMatchRules.From(Parse("--combat-balance", "balance.json")).CombatBalancePath);
        HeadlessCommandLineOptions template = HeadlessCommandLineOptions.Parse(["--write-combat-balance", "out.json"]);
        Assert.Equal("out.json", template.WriteCombatBalancePath);
        Assert.Equal(string.Empty, template.InstallationDirectory);
    }

    /// <summary>Verifies that every ordinary command-line slot selects the shipped Argon AI.</summary>
    [Fact]
    public void DefaultPlayersSelectArgonAiExplicitly()
    {
        HeadlessCommandLineOptions options = Parse();

        Assert.All(
            options.Players,
            player => Assert.Equal(
                ArgonPlayerAiFactory.FactoryId,
                player.AiSelection?.FactoryId));
    }

    /// <summary>Verifies that a passive command-line slot has no computer-player selection.</summary>
    [Fact]
    public void PassivePlayerHasNoAiSelection()
    {
        HeadlessCommandLineOptions options = Parse("--players", "1:remnants:none,2:ashborn:low");

        Assert.Null(options.Players[0].AiSelection);
        Assert.Equal(
            ArgonPlayerAiFactory.FactoryId,
            options.Players[1].AiSelection?.FactoryId);
    }

    /// <summary>Parses a factory and factory-owned configuration for each active slot.</summary>
    [Fact]
    public void PlayerCanSelectAiFactoryAndConfiguration()
    {
        HeadlessCommandLineOptions options = Parse(
            "--players",
            "1:remnants:high:3:argon:defensive,2:ashborn:none:2");

        Assert.Equal("argon", options.Players[0].AiSelection?.FactoryId);
        Assert.Equal("defensive", options.Players[0].AiSelection?.ConfigurationId);
        Assert.Equal(3, options.Players[0].TeamId);
        Assert.Null(options.Players[1].AiSelection);
    }

    /// <summary>Preserves a configuration literal containing colons inside the participant list.</summary>
    [Fact]
    public void ConfigurationMayContainColons()
    {
        const string configuration = "priorities:defense=0.5:attack=0:economy=1";
        HeadlessCommandLineOptions options = Parse("--players",
            $"1:remnants:high:1:argon:{configuration},2:ashborn:none:2");

        Assert.Equal(configuration, options.Players[0].AiSelection?.ConfigurationId);
        Assert.Null(options.Players[1].AiSelection);
    }

    /// <summary>Lists AI implementations without requiring a game installation.</summary>
    [Fact]
    public void AiListDoesNotRequireInstallationDirectory()
    {
        HeadlessCommandLineOptions options = HeadlessCommandLineOptions.Parse(["--list-ais"]);

        Assert.True(options.ListAis);
        Assert.Equal(string.Empty, options.InstallationDirectory);
    }

    /// <summary>Verifies that a match may intentionally start without resources.</summary>
    [Fact]
    public void ZeroResourcesAreAccepted()
    {
        HeadlessCommandLineOptions options = Parse("--resources", "0");

        Assert.Equal(0, options.Resources);
    }

    /// <summary>Verifies that technology levels outside the gameplay range fail during parsing.</summary>
    /// <param name="value">The invalid option value.</param>
    [Theory]
    [InlineData("0")]
    [InlineData("6")]
    public void InvalidTechnologyLevelIsRejected(string value)
    {
        Assert.Throws<ArgumentException>(() => Parse("--tech-level", value));
    }

    /// <summary>Verifies that explicit start-position assignments cover all participants.</summary>
    [Fact]
    public void ExplicitStartPositionsAreParsed()
    {
        HeadlessCommandLineOptions options = Parse(
            "--start-positions",
            "1:5,2:3",
            "--json");

        Assert.True(options.JsonOutput);
        Assert.Equal(5, options.StartPositionIndices![1]);
        Assert.Equal(3, options.StartPositionIndices[2]);
    }

    /// <summary>Verifies that incomplete start-position assignments fail during parsing.</summary>
    [Fact]
    public void IncompleteStartPositionsAreRejected()
    {
        Assert.Throws<ArgumentException>(() => Parse("--start-positions", "1:0"));
    }

    /// <summary>Verifies that recording stays off and uses the default interval unless requested.</summary>
    [Fact]
    public void RecordingIsOffByDefault()
    {
        HeadlessCommandLineOptions options = Parse();

        Assert.Null(options.RecordDirectory);
        Assert.Equal(GameRecordingLib.MatchRecorderOptions.DefaultSampleIntervalTicks, options.SampleIntervalTicks);
        Assert.Empty(options.SnapshotTicks);
        Assert.False(options.VerifyDeterminism);
    }

    /// <summary>Verifies that the recording and determinism options are parsed.</summary>
    [Fact]
    public void RecordingOptionsAreParsed()
    {
        HeadlessCommandLineOptions options = Parse(
            "--record", "/tmp/match",
            "--sample-interval", "50",
            "--snapshot-ticks", "300, 100,300",
            "--verify-determinism");

        Assert.Equal("/tmp/match", options.RecordDirectory);
        Assert.Equal(50, options.SampleIntervalTicks);
        Assert.Equal([100, 300], options.SnapshotTicks);
        Assert.True(options.VerifyDeterminism);
    }

    /// <summary>Verifies that invalid snapshot ticks and sample intervals fail during parsing.</summary>
    /// <param name="option">The option to test.</param>
    /// <param name="value">The invalid value.</param>
    [Theory]
    [InlineData("--snapshot-ticks", "100,-5")]
    [InlineData("--snapshot-ticks", "ten")]
    [InlineData("--sample-interval", "0")]
    public void InvalidRecordingValuesAreRejected(string option, string value)
    {
        Assert.Throws<ArgumentException>(() => Parse(option, value));
    }

    /// <summary>Verifies that reviewing a recording needs no game installation.</summary>
    [Fact]
    public void ReviewDoesNotRequireInstallationDirectory()
    {
        HeadlessCommandLineOptions options = HeadlessCommandLineOptions.Parse(
            ["--review", "/tmp/match", "--thresholds", "/tmp/thresholds.json"]);

        Assert.Equal("/tmp/match", options.ReviewDirectory);
        Assert.Equal("/tmp/thresholds.json", options.ThresholdsPath);
        Assert.Equal(string.Empty, options.InstallationDirectory);
    }

    /// <summary>Verifies that a matrix plan is named on the command line.</summary>
    [Fact]
    public void MatrixPlanIsParsed()
    {
        HeadlessCommandLineOptions options = Parse("--matrix", "plan.json");

        Assert.Equal("plan.json", options.MatrixPlanPath);
        Assert.Null(options.ReviewDirectory);
    }

    /// <summary>
    /// Parses options with a placeholder installation directory that is not accessed by parsing.
    /// </summary>
    /// <param name="arguments">The additional options to parse.</param>
    /// <returns>The parsed options.</returns>
    private static HeadlessCommandLineOptions Parse(params string[] arguments) =>
        HeadlessCommandLineOptions.Parse(["--kknd2-dir", "/unused/kknd2", .. arguments]);

    /// <summary>Verifies that a run is fully visible unless a visibility rule is named.</summary>
    /// <remarks>
    /// Without a stated rule a headless run stays lit, which keeps every existing run and every
    /// recorded result unchanged. A run that means to exercise what a player cannot see has to
    /// ask for it.
    /// </remarks>
    [Fact]
    public void FogOfWarIsOffUnlessRequested() =>
        Assert.Equal(MultiplayerFogOfWarMode.Off, Parse().FogOfWarMode);

    /// <summary>Verifies that every visibility rule of the lobby is selectable headlessly.</summary>
    [Theory]
    [InlineData("off", MultiplayerFogOfWarMode.Off)]
    [InlineData("explored", MultiplayerFogOfWarMode.Explored)]
    [InlineData("lineofsight", MultiplayerFogOfWarMode.LineOfSight)]
    public void FogOfWarModeIsParsed(string value, MultiplayerFogOfWarMode expected) =>
        Assert.Equal(expected, Parse("--fog", value).FogOfWarMode);

    /// <summary>Verifies that an unknown visibility rule is refused rather than ignored.</summary>
    [Fact]
    public void UnknownFogOfWarModeIsRejected() =>
        Assert.ThrowsAny<ArgumentException>(() => Parse("--fog", "sometimes"));
}
