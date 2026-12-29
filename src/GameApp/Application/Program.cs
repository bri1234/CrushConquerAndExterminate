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

using System.Runtime.InteropServices;
using GameApp.Application;
using GameApp.Application.Screens;
using GameAi.AiBotArgon;
using GameAi.AiBotHelium;
using GameAi.AiBotNeon;
using GameCoreLib.Ai;
using GameDiagnosticsLib;
using Microsoft.Extensions.Logging;

using ILoggerFactory loggerFactory = ApplicationLogging.CreateLoggerFactory();
ILogger logger = loggerFactory.CreateLogger("GameApp.Startup");

try
{
    PlayerAiCatalog.Register(new ArgonPlayerAiFactory());
    PlayerAiCatalog.Register(new HeliumPlayerAiFactory());
    PlayerAiCatalog.Register(new NeonPlayerAiFactory());
    ApplicationCommandLineOptions options = ApplicationCommandLineOptions.Parse(args);
    if (options.ShowHelp)
    {
        Console.WriteLine(ApplicationCommandLineOptions.UsageText);
        return;
    }

#if DEBUG
    if (options.TerrainPreview)
    {
        using var preview = new GameApp.Diagnostics.Terrain.TerrainPreviewGame();
        preview.Run();
        return;
    }
#endif

    logger.LogInformation(
        "Starting game application with debug multiplayer {DebugMultiplayerEnabled}, " +
        "test arena {TestArenaMode}, debug mode {DebugModeEnabled}, and flow fields {FlowFieldsEnabled}",
        options.StartDebugMultiplayer,
        options.TestArenaMode,
        options.DebugMode,
        !options.DisableFlowFields);
    using var game = new GameApplication(
        loggerFactory,
        options.StartDebugMultiplayer,
        options.DebugMode,
        flowFieldsEnabled: !options.DisableFlowFields,
        testArenaMode: options.TestArenaMode,
        recordDirectory: options.RecordDirectory);

    // A shell or session manager asks the game to end with these signals. They used to arrive as a
    // close request, which a running match answers with its pause menu so that a stray click on the
    // window frame cannot end it, and only a forced kill stopped the process.
    using PosixSignalRegistration termination = PosixSignalRegistration.Create(
        PosixSignal.SIGTERM,
        context => ExitOnSignal(game, context));
    using PosixSignalRegistration interruption = PosixSignalRegistration.Create(
        PosixSignal.SIGINT,
        context => ExitOnSignal(game, context));
    game.Run();
}
catch (Exception exception)
{
    // Everything the running game can absorb has been absorbed by the time control arrives
    // here, so this is a genuine startup or shutdown failure. The player gets the cause and the
    // place to look rather than a stack trace, and the process ends with a non-zero exit code.
    logger.LogCritical(exception, "The game application terminated unexpectedly");
    Console.Error.WriteLine("The game could not continue and has to close.");
    Console.Error.WriteLine($"Cause: {exception.GetType().Name}: {exception.Message}");
    Console.Error.WriteLine(
        $"The full report is in the log directory: {RollingFileLoggerFactory.GetDefaultLogDirectory()}");
    Environment.ExitCode = 1;
}
finally
{
    logger.LogInformation("Game application stopped");
}

/// <summary>Ends the game the way its Exit button does after a termination signal.</summary>
/// <param name="shell">The running game.</param>
/// <param name="context">The received signal, whose default handling is cancelled.</param>
static void ExitOnSignal(IApplicationShell shell, PosixSignalContext context)
{
    context.Cancel = true;
    shell.RequestExit();
}
