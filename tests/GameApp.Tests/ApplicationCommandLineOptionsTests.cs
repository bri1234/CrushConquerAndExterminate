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

using GameApp.Application;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies build-configuration-dependent application command-line options.
/// </summary>
public sealed class ApplicationCommandLineOptionsTests
{
    /// <summary>
    /// Recognizes the help option in every build configuration.
    /// </summary>
    [Fact]
    public void HelpOptionIsRecognized()
    {
        ApplicationCommandLineOptions options = ApplicationCommandLineOptions.Parse(["--help"]);

        Assert.True(options.ShowHelp);
    }

    /// <summary>
    /// Does not request help when the help option is absent.
    /// </summary>
    [Fact]
    public void HelpIsNotRequestedByDefault()
    {
        ApplicationCommandLineOptions options = ApplicationCommandLineOptions.Parse([]);

        Assert.False(options.ShowHelp);
        Assert.False(options.DisableFlowFields);
        Assert.Equal(TestArenaMode.None, options.TestArenaMode);
    }

    /// <summary>
    /// Recognizes the general flow-field fallback option in every build configuration.
    /// </summary>
    [Fact]
    public void FlowFieldsCanBeDisabledFromCommandLine()
    {
        ApplicationCommandLineOptions options = ApplicationCommandLineOptions.Parse(
            ["--disable-flow-fields"]);

        Assert.True(options.DisableFlowFields);
        Assert.Contains("--disable-flow-fields", ApplicationCommandLineOptions.UsageText);
    }

    /// <summary>
    /// Enables development options only when the application is compiled as a debug build.
    /// </summary>
    [Fact]
    public void DevelopmentOptionsAreIgnoredOutsideDebugBuilds()
    {
        ApplicationCommandLineOptions options = ApplicationCommandLineOptions.Parse(
            ["--start-multi", "--debug"]);

#if DEBUG
        Assert.True(options.StartDebugMultiplayer);
        Assert.True(options.DebugMode);
#else
        Assert.False(options.StartDebugMultiplayer);
        Assert.False(options.DebugMode);
#endif
    }

    /// <summary>Reads the bot-arena recording directory only in debug builds.</summary>
    [Fact]
    public void RecordDirectoryIsADevelopmentOption()
    {
        ApplicationCommandLineOptions options = ApplicationCommandLineOptions.Parse(
            ["--testarena=bot", "--record=/tmp/arena"]);
#if DEBUG
        Assert.Equal("/tmp/arena", options.RecordDirectory);
#else
        Assert.Null(options.RecordDirectory);
#endif
        Assert.Null(ApplicationCommandLineOptions.Parse(["--record="]).RecordDirectory);
        Assert.Contains("--record=<dir>", ApplicationCommandLineOptions.UsageText);
    }

    /// <summary>Starts the placement scenario when the test arena has no explicit value.</summary>
    [Fact]
    public void TestArenaDefaultsToBuildingPlacement()
    {
        ApplicationCommandLineOptions options = ApplicationCommandLineOptions.Parse(
            ["--testarena"]);

#if DEBUG
        Assert.Equal(TestArenaMode.BuildingPlacement, options.TestArenaMode);
        Assert.False(options.StartDebugMultiplayer);
#else
        Assert.Equal(TestArenaMode.None, options.TestArenaMode);
#endif
        Assert.Contains("--testarena", ApplicationCommandLineOptions.UsageText);
    }

    /// <summary>Selects the bot scenario and gives it precedence over debug multiplayer.</summary>
    [Fact]
    public void BotTestArenaHasStartupPrecedence()
    {
        ApplicationCommandLineOptions options = ApplicationCommandLineOptions.Parse(
            ["--start-multi", "--testarena=bot"]);

#if DEBUG
        Assert.Equal(TestArenaMode.Bot, options.TestArenaMode);
        Assert.False(options.StartDebugMultiplayer);
#else
        Assert.Equal(TestArenaMode.None, options.TestArenaMode);
        Assert.False(options.StartDebugMultiplayer);
#endif
    }

    /// <summary>Accepts the explicit name of the placement scenario.</summary>
    [Fact]
    public void PlacementTestArenaCanBeNamedExplicitly()
    {
        ApplicationCommandLineOptions options = ApplicationCommandLineOptions.Parse(
            ["--testarena=placement"]);

#if DEBUG
        Assert.Equal(TestArenaMode.BuildingPlacement, options.TestArenaMode);
#else
        Assert.Equal(TestArenaMode.None, options.TestArenaMode);
#endif
    }

    /// <summary>
    /// Ignores the removed pathfinding selector instead of failing the application startup.
    /// </summary>
    [Fact]
    public void RemovedPathfindingOptionIsIgnored()
    {
        ApplicationCommandLineOptions options = ApplicationCommandLineOptions.Parse(
            ["--pathfinding=dijkstra"]);

        Assert.False(options.ShowHelp);
        Assert.False(options.StartDebugMultiplayer);
        Assert.False(options.DebugMode);
        Assert.False(options.DisableFlowFields);
        Assert.DoesNotContain("--pathfinding", ApplicationCommandLineOptions.UsageText);
    }
}
