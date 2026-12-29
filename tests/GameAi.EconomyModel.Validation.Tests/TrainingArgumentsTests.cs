using GameAi.EconomyModel.TrainingApp;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Checks common command-line failures before commands can load models or create output.</summary>
public sealed class TrainingArgumentsTests
{
    /// <summary>Required named values can be reordered and preserve paths containing spaces.</summary>
    [Fact]
    public void RequiredOptionsAreIndependentOfOrder()
    {
        var options = TrainingArguments.ParseRequired(
            ["command", "--output", "experiment directory", "--config", "configuration file.json"],
            "--config", "--output");

        Assert.Equal("configuration file.json", options["--config"]);
        Assert.Equal("experiment directory", options["--output"]);
    }

    /// <summary>Malformed pairs, unknown options, duplicates and absent required values are rejected.</summary>
    [Theory]
    [InlineData()]
    [InlineData("command", "--config")]
    [InlineData("command", "--config", "first", "--config", "second")]
    [InlineData("command", "--unknown", "value")]
    [InlineData("command", "--Config", "value")]
    [InlineData("command")]
    [InlineData("command", "--config", " ")]
    public void InvalidOptionsAreRejected(params string[] args) =>
        Assert.Throws<ArgumentException>(() => TrainingArguments.ParseRequired(args, "--config"));

    /// <summary>Optional arguments may be omitted without introducing a default value.</summary>
    [Fact]
    public void OptionalValuesRemainAbsent()
    {
        var options = TrainingArguments.Parse(["command", "--config", "config.json"],
            ["--config", "--anchors"], "--config");

        Assert.False(options.ContainsKey("--anchors"));
    }
}
