using System.Text.Json;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.OptimizationApp.Gui;

/// <summary>Reads and writes the complete set of Optimization tab inputs.</summary>
internal static class OptimizationSettingsFormat
{
    private const string Schema = "economy-optimization-settings-1";

    /// <summary>Writes paths relative to the settings file so nearby input files can move with it.</summary>
    public static void Write(SearchGuiSettings settings, string path)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var data = new OptimizationSettingsData
        {
            Schema = Schema,
            ObjectiveFile = Relative(settings.ObjectiveFile, directory),
            Faction = settings.Faction.ToString(),
            ScenarioFile = Relative(settings.ScenarioFile, directory),
            SecondScenarioFile = Relative(settings.SecondScenarioFile, directory),
            StrategyFiles = settings.StrategyFiles.Select(file => Relative(file, directory)).ToArray(),
            Seed = settings.Seed,
            Generations = settings.Generations,
            Parents = settings.Parents,
            Children = settings.Children,
            TournamentSize = settings.TournamentSize,
            CrossoverRate = settings.CrossoverRate,
            MaximumSteps = settings.MaximumSteps,
            CreditStep = settings.CreditStep,
            UseStagnation = settings.UseStagnation,
            Stagnation = settings.Stagnation,
            UseRestart = settings.UseRestart,
            RestartAfter = settings.RestartAfter,
            Tokens = settings.Tokens.Order(StringComparer.Ordinal).ToArray(),
        };
        File.WriteAllText(path, JsonSerializer.Serialize(data, EconomyConfigurationFormat.JsonOptions));
    }

    /// <summary>Reads one settings file and resolves its paths without changing the current form.</summary>
    public static OptimizationSettingsData Read(string path)
    {
        var data = JsonSerializer.Deserialize<OptimizationSettingsData>(File.ReadAllText(path), EconomyConfigurationFormat.JsonOptions)
            ?? throw new InvalidDataException("Settings file is empty.");
        if (data.Schema != Schema)
        {
            throw new InvalidDataException($"Expected the schema {Schema}.");
        }

        if (string.IsNullOrWhiteSpace(data.ObjectiveFile) || string.IsNullOrWhiteSpace(data.ScenarioFile) ||
            data.SecondScenarioFile is null || data.StrategyFiles is null || data.Tokens is null ||
            data.StrategyFiles.Any(string.IsNullOrWhiteSpace) || data.Tokens.Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidDataException("Settings file contains a missing path or token.");
        }

        if (!Enum.TryParse<GameSpriteFaction>(data.Faction, out var faction) ||
            faction is not (GameSpriteFaction.Remnants or GameSpriteFaction.Ashborn or GameSpriteFaction.Mechanoids))
        {
            throw new InvalidDataException("Settings file contains an invalid faction.");
        }

        string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        return data with
        {
            ObjectiveFile = Absolute(data.ObjectiveFile, directory),
            ScenarioFile = Absolute(data.ScenarioFile, directory),
            SecondScenarioFile = Absolute(data.SecondScenarioFile, directory),
            StrategyFiles = data.StrategyFiles.Select(file => Absolute(file, directory)).ToArray(),
        };
    }

    /// <summary>Resolves a selected path against the settings file directory.</summary>
    private static string Absolute(string path, string directory) => string.IsNullOrWhiteSpace(path)
        ? "" : Path.GetFullPath(path, directory);

    /// <summary>Makes a selected path relative to the settings file directory.</summary>
    private static string Relative(string path, string directory) => string.IsNullOrWhiteSpace(path)
        ? "" : Path.GetRelativePath(directory, Path.GetFullPath(path));
}
