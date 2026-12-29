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

namespace GameApp.Application;

/// <summary>
/// Contains command-line options for the game application.
/// </summary>
internal sealed class ApplicationCommandLineOptions
{
    /// <summary>Gets the command-line usage text.</summary>
    internal const string UsageText = """
        Usage: GameApp [options]

        Options:
          --help                         Show this help and exit.
          --disable-flow-fields          Disable group flow fields for matches hosted by
                                         this process.

        Debug-build options:
          --terrain-preview              Show the terrain samples (T, 1/2/3, Space, Esc).
          --start-multi                  Start a local multiplayer match immediately.
          --testarena[=placement|bot]    Open the multiplayer maps in the test arena,
                                         starting on map 2 by default; placement is the default
                                         scenario. Bot mode first shows map and bot settings and
                                         records bot thinking by default.
          --debug                        Enable debug gameplay accelerations (10x building
                                         construction and upgrades) and I/A/V unit hotkeys;
                                         Shift/Ctrl/Alt select unit variants.
          --record=<dir>                 Record every bot-arena match into a new subdirectory
                                         of <dir>; F9 writes an extra
                                         snapshot of the current tick.
        """;

    /// <summary>Gets whether command-line usage should be shown.</summary>
    internal bool ShowHelp
    {
        get;
    }

    /// <summary>Gets whether the local debug multiplayer match starts immediately.</summary>
    internal bool StartDebugMultiplayer
    {
        get;
    }

    /// <summary>Opens the standalone scenery preview without loading a match.</summary>
    internal bool TerrainPreview { get; private init; }

    /// <summary>Gets the selected test-arena scenario.</summary>
    internal TestArenaMode TestArenaMode
    {
        get;
    }

    /// <summary>Gets whether debug gameplay features are enabled.</summary>
    internal bool DebugMode
    {
        get;
    }

    /// <summary>Gets whether hosted matches must use A* without group flow fields.</summary>
    internal bool DisableFlowFields
    {
        get;
    }

    /// <summary>Gets the directory that receives bot-arena recordings, or <see langword="null"/>.</summary>
    internal string? RecordDirectory
    {
        get;
    }

    /// <summary>
    /// Creates an immutable command-line option set.
    /// </summary>
    /// <param name="showHelp">Whether command-line usage should be shown.</param>
    /// <param name="startDebugMultiplayer">Whether debug multiplayer starts immediately.</param>
    /// <param name="testArenaMode">The selected test-arena scenario.</param>
    /// <param name="debugMode">Whether debug gameplay features are enabled.</param>
    /// <param name="disableFlowFields">Whether hosted matches disable group flow fields.</param>
    /// <param name="recordDirectory">The directory that receives bot-arena recordings, if any.</param>
    private ApplicationCommandLineOptions(
        bool showHelp,
        bool startDebugMultiplayer,
        TestArenaMode testArenaMode,
        bool debugMode,
        bool disableFlowFields,
        string? recordDirectory)
    {
        ShowHelp = showHelp;
        StartDebugMultiplayer = startDebugMultiplayer;
        TestArenaMode = testArenaMode;
        DebugMode = debugMode;
        DisableFlowFields = disableFlowFields;
        RecordDirectory = recordDirectory;
    }

    /// <summary>
    /// Parses general options and ignores development-only options in release builds.
    /// </summary>
    /// <param name="arguments">The process command-line arguments.</param>
    /// <returns>The effective options for the current build configuration.</returns>
    internal static ApplicationCommandLineOptions Parse(IEnumerable<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        string[] values = arguments.ToArray();
        bool showHelp = values.Contains("--help", StringComparer.Ordinal);
        bool disableFlowFields = values.Contains("--disable-flow-fields", StringComparer.Ordinal);
#if DEBUG
        TestArenaMode testArenaMode = ParseTestArenaMode(values);
        return new ApplicationCommandLineOptions(
            showHelp,
            testArenaMode == TestArenaMode.None &&
                values.Contains("--start-multi", StringComparer.Ordinal),
            testArenaMode,
            values.Contains("--debug", StringComparer.Ordinal),
            disableFlowFields,
            ParseRecordDirectory(values))
        {
            TerrainPreview = values.Contains("--terrain-preview", StringComparer.Ordinal),
        };
#else
        return new ApplicationCommandLineOptions(
            showHelp,
            false,
            TestArenaMode.None,
            false,
            disableFlowFields,
            null);
#endif
    }

#if DEBUG
    /// <summary>Reads the optional <c>--record=&lt;dir&gt;</c> recording directory.</summary>
    /// <param name="arguments">The materialized command-line arguments.</param>
    /// <returns>The directory, or <see langword="null"/> when recording is off.</returns>
    private static string? ParseRecordDirectory(IReadOnlyList<string> arguments)
    {
        const string prefix = "--record=";
        string? argument = arguments.LastOrDefault(value => value.StartsWith(prefix, StringComparison.Ordinal));
        return string.IsNullOrWhiteSpace(argument?[prefix.Length..]) ? null : argument[prefix.Length..];
    }

    /// <summary>Resolves the optional test-arena scenario from the command line.</summary>
    /// <param name="arguments">The materialized command-line arguments.</param>
    /// <returns>The selected scenario, or <see cref="TestArenaMode.None"/>.</returns>
    private static TestArenaMode ParseTestArenaMode(IReadOnlyList<string> arguments)
    {
        if (arguments.Contains("--testarena=bot", StringComparer.Ordinal))
        {
            return TestArenaMode.Bot;
        }

        return arguments.Contains("--testarena", StringComparer.Ordinal) ||
            arguments.Contains("--testarena=placement", StringComparer.Ordinal)
            ? TestArenaMode.BuildingPlacement
            : TestArenaMode.None;
    }
#endif
}
