using GameAi.EconomyModel.TrainingApp;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameAi.EconomyModel.TrainingApp.Composition;
using GameAi.EconomyModel.TrainingApp.Exploration;
using GameAi.EconomyModel.TrainingApp.Placement;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Protects the shared policy commands' frozen-model and held-out evaluation boundaries.</summary>
public sealed class PolicyTrainingOptionsTests
{
    /// <summary>Each trainer defaults to development while evaluation requires a model and defaults to final-test.</summary>
    [Theory]
    [InlineData("combat")]
    [InlineData("composition")]
    [InlineData("exploration")]
    [InlineData("placement")]
    public void DefaultsKeepTrainingSeparateFromFinalEvaluation(string policy)
    {
        string[] paths = ["--output", "output", "--bundle", "bundle.json", "--config", "config.json"];
        var train = PolicyTrainingOptions.Parse([policy + "-train", .. paths], policy);
        var evaluate = PolicyTrainingOptions.Parse(
            [policy + "-evaluate", "--model", "model.json", .. paths], policy);

        Assert.True(train.Train);
        Assert.Null(train.ModelPath);
        Assert.Equal("development", train.Split);
        Assert.False(evaluate.Train);
        Assert.Equal("model.json", evaluate.ModelPath);
        Assert.Equal("final-test", evaluate.Split);
        Assert.Equal("config.json", evaluate.ConfigurationPath);
        Assert.Equal("bundle.json", evaluate.BundlePath);
        Assert.Equal("output", evaluate.OutputDirectory);
    }

    /// <summary>Incomplete inputs and incompatible training/evaluation options cannot reach file operations.</summary>
    [Theory]
    [InlineData("combat-train", new[] { "--model", "model.json" })]
    [InlineData("combat-train", new[] { "--split", "final-test" })]
    [InlineData("combat-train", new[] { "--split", "training" })]
    [InlineData("combat-evaluate", new string[0])]
    [InlineData("combat-other", new string[0])]
    [InlineData("combat-evaluate", new[] { "--model", "model.json", "--case", "example" })]
    public void InvalidModesAreRejected(string command, string[] extra) =>
        Assert.Throws<ArgumentException>(() => PolicyTrainingOptions.Parse(
            [command, "--config", "config", "--bundle", "bundle", "--output", "output", .. extra], "combat"));

    /// <summary>Every common input path is mandatory.</summary>
    [Theory]
    [InlineData("--config")]
    [InlineData("--bundle")]
    [InlineData("--output")]
    public void MissingPathsAreRejected(string missing)
    {
        var args = new List<string> { "combat-train" };
        foreach (string option in new[] { "--config", "--bundle", "--output" })
        {
            if (option != missing)
            {
                args.AddRange([option, "path"]);
            }
        }

        Assert.Throws<ArgumentException>(() => PolicyTrainingOptions.Parse(args.ToArray(), "combat"));
    }

    /// <summary>Supported case filters are admitted only for development evaluation.</summary>
    [Fact]
    public void CaseFilterCannotSelectTrainingOrFinalCases()
    {
        string[] paths = ["--config", "config", "--bundle", "bundle", "--output", "output", "--case", "example"];
        var options = PolicyTrainingOptions.Parse(
            ["exploration-evaluate", .. paths, "--model", "model", "--split", "development"],
            "exploration", allowCaseFilter: true);

        Assert.Equal("example", options.Case);
        Assert.Throws<ArgumentException>(() => PolicyTrainingOptions.Parse(
            ["exploration-train", .. paths], "exploration", allowCaseFilter: true));
        Assert.Throws<ArgumentException>(() => PolicyTrainingOptions.Parse(
            ["exploration-evaluate", .. paths, "--model", "model"], "exploration", allowCaseFilter: true));
    }

    /// <summary>All four real command entry points enforce the split rule before reading a configuration.</summary>
    [Fact]
    public void CommandsRejectFinalTestTrainingBeforeLoadingFiles()
    {
        (string Policy, Action<string[], CancellationToken> Run)[] commands =
        [
            ("combat", CombatTrainingCommand.Run),
            ("composition", CompositionTrainingCommand.Run),
            ("exploration", ExplorationTrainingCommand.Run),
            ("placement", PlacementTrainingCommand.Run),
        ];

        foreach (var command in commands)
        {
            string[] args = [command.Policy + "-train", "--config", "missing-config.json",
                "--bundle", "missing-bundle.json", "--output", "unused-output", "--split", "final-test"];
            Assert.Throws<ArgumentException>(() => command.Run(args, CancellationToken.None));
        }
    }
}
