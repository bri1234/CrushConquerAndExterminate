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

using System.Globalization;
using System.Text.Json;
using GameAi.AiBotArgon;
using GameAi.AiBotHelium;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Models;
using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameHeadlessApp;
using GameCoreLib.Combat;

// Reports are read by people and by scripts, so numbers must not depend on the machine locale.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;

try
{
    PlayerAiCatalog.Register(new ArgonPlayerAiFactory());
    PlayerAiCatalog.Register(new HeliumPlayerAiFactory());
    HeadlessCommandLineOptions options = HeadlessCommandLineOptions.Parse(args);
    if (options.ShowHelp)
    {
        Console.WriteLine(HeadlessCommandLineOptions.UsageText);
        return 0;
    }

    PlayerAiCatalog.Register(new NeonPlayerAiFactory(
        options.NeonModelsPath is null ? null : NeonModelBundle.Load(options.NeonModelsPath)));

    if (options.ListAis)
    {
        foreach (IPlayerAiFactory factory in PlayerAiCatalog.All)
        {
            Console.WriteLine($"{factory.Id}\t{factory.DisplayName}");
            if (factory is IPlayerAiConfigurationCatalog configurations)
            {
                foreach (PlayerAiConfiguration configuration in configurations.Configurations)
                {
                    Console.WriteLine($"  {configuration.Id}\t{configuration.DisplayName}");
                }
            }
        }

        return 0;
    }

    if (options.WriteCombatBalancePath is not null)
    {
        CombatBalanceFile.Save(options.WriteCombatBalancePath, CombatBalance.Default);
        Console.WriteLine($"Combat balance written to {options.WriteCombatBalancePath}");
        return 0;
    }

    if (options.ListMaps)
    {
        HeadlessMatchRunner.ListMaps(options);
        return 0;
    }

    if (options.ReviewDirectory is not null)
    {
        return ReviewCommand.Run(options);
    }

    if (options.MatrixPlanPath is not null)
    {
        return MatrixRunner.Run(options);
    }

    HeadlessRun run = HeadlessMatchRunner.Run(options);
    if (options.JsonOutput)
    {
        Console.WriteLine(HeadlessResultJson.Serialize(run.Result));
    }

    // Notes go to the error stream in JSON mode, so the standard output stays one JSON object.
    TextWriter notes = options.JsonOutput ? Console.Error : Console.Out;
    if (run.RecordDirectory is not null)
    {
        notes.WriteLine($"Recording written to {run.RecordDirectory}");
    }

    if (run.Determinism is { } determinism)
    {
        if (determinism.FirstDifferenceTick is int tick)
        {
            Console.Error.WriteLine($"Error: the replay differs from the first run at tick {tick}.");
            return HeadlessExitCode.Nondeterministic;
        }

        notes.WriteLine($"Determinism verified at {determinism.ComparedHashes} sampled ticks.");
    }

    return HeadlessExitCode.FromResult(run.Result);
}
catch (Exception exception) when (
    exception is ArgumentException or InvalidOperationException or InvalidDataException or JsonException or
        IOException or NotSupportedException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"Error: {exception.Message}");
    return 1;
}
