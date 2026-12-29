using System.Text.Json.Nodes;
using GameCoreLib.Ai;
using GameCoreLib.Multiplayer.Lobby;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Checks editable skill files, precise timing and actionable configuration errors.</summary>
public sealed class AiSkillSettingsTests
{
    /// <summary>Uses custom settings rather than silently retaining the hard-coded default profile.</summary>
    [Fact]
    public void CustomValuesAreLoadedAndConvertedToSimulationTicks()
    {
        JsonObject json = ValidSettings();
        json["normal"]!["thinkMs"] = 350;
        json["normal"]!["commands"] = 3;
        json["normal"]!["costPercent"] = 72;
        json["normal"]!["timePercent"] = 43;

        AiSkillSettings settings = Load(json.ToJsonString())[MultiplayerAiSkill.Normal];
        AiSkillProfile profile = settings.ToProfile(MultiplayerAiSkill.Normal);

        Assert.Equal(7, profile.ThinkIntervalTicks);
        Assert.Equal(3, profile.CommandBudgetPerThink);
        Assert.Equal(72, settings.CostPercent);
        Assert.Equal(43, settings.TimePercent);
    }

    /// <summary>Rejects incomplete, misspelled, null and invalid level definitions.</summary>
    [Theory]
    [InlineData("missing-level")]
    [InlineData("unknown-level")]
    [InlineData("null-level")]
    [InlineData("missing-field")]
    [InlineData("unknown-field")]
    [InlineData("zero-commands")]
    [InlineData("negative-cost")]
    [InlineData("zero-time")]
    [InlineData("fractional-tick")]
    public void InvalidSettingsAreRejected(string error)
    {
        JsonObject json = ValidSettings();
        switch (error)
        {
            case "missing-level": json.Remove("low"); break;
            case "unknown-level": json["extra"] = json["low"]!.DeepClone(); break;
            case "null-level": json["low"] = null; break;
            case "missing-field": json["low"]!.AsObject().Remove("commands"); break;
            case "unknown-field": json["low"]!["command"] = 3; break;
            case "zero-commands": json["low"]!["commands"] = 0; break;
            case "negative-cost": json["low"]!["costPercent"] = -1; break;
            case "zero-time": json["low"]!["timePercent"] = 0; break;
            case "fractional-tick": json["low"]!["thinkMs"] = 251; break;
        }

        InvalidDataException exception = Assert.Throws<InvalidDataException>(() => Load(json.ToJsonString()));
        Assert.Contains("Cannot load AI skill settings", exception.Message);
    }

    /// <summary>Rejects malformed JSON and duplicate levels instead of choosing an arbitrary value.</summary>
    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{\"minimal\":{\"thinkMs\":1000,\"commands\":8,\"costPercent\":100,\"timePercent\":100},\"minimal\":{\"thinkMs\":1000,\"commands\":8,\"costPercent\":100,\"timePercent\":100}}")]
    public void MalformedFilesAreRejected(string json) =>
        Assert.Throws<InvalidDataException>(() => Load(json));

    /// <summary>Names a missing file in the failure so deployment mistakes can be corrected.</summary>
    [Fact]
    public void MissingFileIsReported()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        InvalidDataException exception = Assert.Throws<InvalidDataException>(() => AiSkillSettingsFile.Load<AiSkillSettings>(path));
        Assert.Contains(path, exception.Message);
    }

    /// <summary>Builds a complete file whose individual values can be changed by each test.</summary>
    private static JsonObject ValidSettings()
    {
        var json = new JsonObject();
        foreach (MultiplayerAiSkill skill in Enum.GetValues<MultiplayerAiSkill>())
        {
            json[skill.ToString().ToLowerInvariant()] = new JsonObject
            {
                ["thinkMs"] = 1000, ["commands"] = 8, ["costPercent"] = 100, ["timePercent"] = 100,
            };
        }

        return json;
    }

    /// <summary>Exercises the file loader without changing any deployed bot configuration.</summary>
    private static IReadOnlyDictionary<MultiplayerAiSkill, AiSkillSettings> Load(string json)
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            File.WriteAllText(path, json);
            return AiSkillSettingsFile.Load<AiSkillSettings>(path);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
