/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAssetConversionLib;
using GameCoreLib.SpriteFiles;

namespace GameSpriteExportApp;

/// <summary>Runs the command-line export of colored entity sprites and their modeling index.</summary>
internal static class Program
{
    private const string Usage = "Usage: GameSpriteExportApp <kknd2-directory> <output-directory>\n" +
        "       GameSpriteExportApp --calibrate-models <kknd2-directory> <models.json>";

    /// <summary>Exports PNG frames or updates the model catalog with offline measurements.</summary>
    /// <param name="args">The KKND2 installation directory and export directory.</param>
    /// <returns>Zero on success or help, and one on invalid arguments or export failure.</returns>
    internal static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] is "--help" or "-h")
        {
            Console.WriteLine(Usage);
            return 0;
        }

        bool calibrate = args.Length == 3 && args[0] == "--calibrate-models";
        if (!calibrate && args.Length != 2)
        {
            Console.Error.WriteLine(Usage);
            return 1;
        }

        try
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(args[^1]);
            string destination = Path.GetFullPath(args[^1]);
            Kknd2Installation installation = Kknd2Installation.Resolve(args[^2]);

            Console.WriteLine($"Loading sprites from {installation.BaseDirectory}");
            GameSpriteArchiveData data = Kknd2SpriteLoader.LoadIndexed(installation);
            if (calibrate)
            {
                using var archive = GameSpriteArchiveLoader.LoadIndexed(data);
                int count = ModelCalibrator.Update(archive, destination);
                Console.WriteLine($"Calibrated {count} models in {destination}");
                return 0;
            }

            int frameCount = UnitSpriteExporter.Export(data, destination);
            Console.WriteLine($"Exported {frameCount} PNG frames to {destination}");
            return 0;
        }
        catch (Exception exception) when (exception is System.Text.Json.JsonException or ArgumentException or IOException or InvalidDataException or
            InvalidOperationException or NotSupportedException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Error: {exception.Message}");
            return 1;
        }
    }
}
