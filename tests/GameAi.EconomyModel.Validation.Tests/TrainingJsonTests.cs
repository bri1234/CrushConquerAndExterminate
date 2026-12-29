using System.Text;
using System.Text.Json;
using GameAi.EconomyModel.TrainingApp;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Protects the JSON formats of configurations and retained experiment artifacts.</summary>
public sealed class TrainingJsonTests
{
    /// <summary>Strict configurations reject unknown fields while report readers tolerate added metadata.</summary>
    [Fact]
    public void UnknownPropertyRulesRemainDistinct()
    {
        const string json = "{\"Value\":7,\"Day\":1,\"AdditionalEvidence\":true}";
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Artifact>(json, TrainingJson.Strict));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Artifact>(json, TrainingJson.StrictWithEnums));
        Assert.Equal(new Artifact(7, DayOfWeek.Monday), JsonSerializer.Deserialize<Artifact>(json, TrainingJson.Reports));
        Assert.Equal(new Artifact(7, DayOfWeek.Monday), JsonSerializer.Deserialize<Artifact>(json, TrainingJson.ReportsWithEnums));
    }

    /// <summary>All shared settings are immutable and retain their established numeric or named enum format.</summary>
    [Theory]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    public void ArtifactBytesAndSharedSettingsRemainStable(bool strict, bool stringEnums, bool indented)
    {
        var options = (strict, stringEnums) switch
        {
            (true, true) => TrainingJson.StrictWithEnums,
            (true, false) => TrainingJson.Strict,
            (false, true) => TrainingJson.ReportsWithEnums,
            _ => TrainingJson.Reports,
        };
        if (!indented)
        {
            options = strict ? TrainingJson.CompactStrictWithEnums : TrainingJson.CompactReportsWithEnums;
        }

        Assert.Throws<InvalidOperationException>(() => options.WriteIndented = !indented);
        string name = "training-json-test-" + Guid.NewGuid().ToString("N") + ".json";
        string path = Path.Combine(Path.GetTempPath(), name);
        try
        {
            TrainingJson.Write(Path.GetTempPath(), name, new Artifact(7, DayOfWeek.Monday), options);

            string expected = "{\n  \"Value\": 7,\n  \"Day\": " + (stringEnums ? "\"Monday\"" : "1") + "\n}";
            expected = indented
                ? expected.Replace("\n", Environment.NewLine)
                : expected.Replace("\n", "").Replace(" ", "");
            Assert.Equal(Encoding.UTF8.GetBytes(expected), File.ReadAllBytes(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>A minimal artifact exercising both scalar and enum representation.</summary>
    private sealed record Artifact(int Value, DayOfWeek Day);
}
