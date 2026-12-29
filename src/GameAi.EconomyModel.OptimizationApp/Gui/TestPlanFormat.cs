using System.Text.Json;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.OptimizationApp.Gui;

/// <summary>One search of a test plan file: its inputs and the files that receive its result.</summary>
internal sealed record TestPlanEntryData
{
    /// <summary>Gets the faction whose definitions the search uses.</summary>
    public required string Faction
    {
        get; init;
    }
    /// <summary>Gets the objective file path.</summary>
    public required string ObjectiveFile
    {
        get; init;
    }
    /// <summary>Gets the first scenario file path.</summary>
    public required string ScenarioFile
    {
        get; init;
    }
    /// <summary>Gets the optional second scenario file path; empty means a single-scenario search.</summary>
    public string SecondScenarioFile { get; init; } = "";
    /// <summary>Gets the path that receives the best build order.</summary>
    public required string BuildOrderFile
    {
        get; init;
    }
    /// <summary>Gets the optional path that receives the search report; empty means no report.</summary>
    public string ReportFile { get; init; } = "";
}

/// <summary>Stores the list of searches of one test plan file.</summary>
internal sealed record TestPlanData
{
    /// <summary>Gets the format identifier.</summary>
    public required string Schema
    {
        get; init;
    }
    /// <summary>Gets the searches in execution order.</summary>
    public required TestPlanEntryData[] Tests
    {
        get; init;
    }
}

/// <summary>One search of a loaded test plan with absolute paths.</summary>
/// <param name="Faction">The faction whose definitions the search uses.</param>
/// <param name="ObjectiveFile">The objective that rates the build orders.</param>
/// <param name="ScenarioFiles">The one or two scenarios of the search.</param>
/// <param name="BuildOrderFile">The file that receives the best build order.</param>
/// <param name="ReportFile">The file that receives the search report, or null.</param>
internal sealed record TestPlanTest(GameSpriteFaction Faction, string ObjectiveFile, string[] ScenarioFiles,
    string BuildOrderFile, string? ReportFile)
{
    /// <summary>Gets the name shown in the user interface: the build order file name.</summary>
    public string Name => Path.GetFileNameWithoutExtension(BuildOrderFile);
}

/// <summary>A loaded test plan.</summary>
/// <param name="File">The absolute path of the plan file.</param>
/// <param name="Tests">The searches in execution order.</param>
internal sealed record TestPlan(string File, IReadOnlyList<TestPlanTest> Tests);

/// <summary>Reads test plans: lists of searches that the Optimization tab runs one after another.</summary>
internal static class TestPlanFormat
{
    /// <summary>Identifies a test plan document.</summary>
    public const string Schema = "economy-test-plan-1";

    /// <summary>
    /// Reads a plan, resolves its paths against the plan's directory and checks every input file,
    /// so that a plan with a broken entry fails before its first search starts.
    /// </summary>
    public static TestPlan Read(string path)
    {
        string file = Path.GetFullPath(path);
        var data = JsonSerializer.Deserialize<TestPlanData>(File.ReadAllText(file), EconomyConfigurationFormat.JsonOptions)
            ?? throw new InvalidDataException("Test plan file is empty.");
        if (data.Schema != Schema)
        {
            throw new InvalidDataException($"Expected the schema {Schema}.");
        }

        if (data.Tests is null || data.Tests.Length == 0)
        {
            throw new InvalidDataException("A test plan needs at least one test.");
        }

        string directory = Path.GetDirectoryName(file)!;
        var tests = data.Tests.Select((entry, index) => Resolve(entry, index + 1, directory)).ToArray();
        var outputs = tests.SelectMany(test => test.ReportFile is null ? [test.BuildOrderFile] : new[] { test.BuildOrderFile, test.ReportFile });
        if (outputs.GroupBy(output => output, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1) is { } duplicate)
        {
            throw new InvalidDataException($"The output file {duplicate.Key} is used more than once.");
        }

        return new(file, tests);
    }

    /// <summary>Checks one entry, resolves its paths and reads its input files.</summary>
    private static TestPlanTest Resolve(TestPlanEntryData entry, int number, string directory)
    {
        if (entry is null || string.IsNullOrWhiteSpace(entry.ObjectiveFile) || string.IsNullOrWhiteSpace(entry.ScenarioFile) ||
            string.IsNullOrWhiteSpace(entry.BuildOrderFile) || entry.SecondScenarioFile is null || entry.ReportFile is null)
        {
            throw new InvalidDataException($"Test {number} lacks an objective, scenario or build order file.");
        }

        if (!Enum.TryParse<GameSpriteFaction>(entry.Faction, out var faction) ||
            faction is not (GameSpriteFaction.Remnants or GameSpriteFaction.Ashborn or GameSpriteFaction.Mechanoids))
        {
            throw new InvalidDataException($"Test {number} has an invalid faction.");
        }

        string objective = Path.GetFullPath(entry.ObjectiveFile, directory);
        string[] scenarios = string.IsNullOrWhiteSpace(entry.SecondScenarioFile)
            ? [Path.GetFullPath(entry.ScenarioFile, directory)]
            : [Path.GetFullPath(entry.ScenarioFile, directory), Path.GetFullPath(entry.SecondScenarioFile, directory)];
        try
        {
            EconomyConfigurationFormat.ReadObjective(File.ReadAllText(objective));
            EconomyConfigurationFormat.ReadScenarios(scenarios);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or JsonException)
        {
            throw new InvalidDataException($"Test {number}: {exception.Message}", exception);
        }
        return new(faction, objective, scenarios, Path.GetFullPath(entry.BuildOrderFile, directory),
            string.IsNullOrWhiteSpace(entry.ReportFile) ? null : Path.GetFullPath(entry.ReportFile, directory));
    }
}
