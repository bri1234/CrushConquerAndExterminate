using GameAi.BuildOrder;
using System.Text.Json;
using Xunit;
using static GameAi.BuildOrder.Tests.TestCatalog;

namespace GameAi.BuildOrder.Tests;

/// <summary>Checks reading, writing and the repetition shorthand of build-order files.</summary>
public sealed class BuildOrderFormatTests
{
    /// <summary>Readable step objects preserve counts, levels and numbers of upgraded buildings through a round trip.</summary>
    [Fact]
    public void ObjectStepsRoundTrip()
    {
        const string json = """
            { "Schema": "build-order-2", "Steps": [
              { "Build": "PowerStation" },
              { "Build": "PowerStation" },
              { "WaitFor": "PreviousSteps" },
              { "Upgrade": "PowerStation", "ToLevel": 2, "Buildings": 2 },
              { "Produce": "Tanker", "UntilCount": 3 },
              { "Deploy": "OilExtractor" },
              { "SetCredit": -300 }, { "SetOrderLimit": 2 }
            ] }
            """;
        var strategy = BuildOrderFormat.Read(json, Create());
        Assert.Equal(new BuildStep(BuildStepKind.Upgrade, PowerStation, 2, Buildings: 2), strategy.Steps[3]);
        Assert.Equal(new BuildStep(BuildStepKind.Unit, Tanker, 3), strategy.Steps[4]);
        Assert.Equal(strategy.Steps, BuildOrderFormat.Read(BuildOrderFormat.Write(strategy, Create()), Create()).Steps);
        using var written = JsonDocument.Parse(BuildOrderFormat.Write(strategy, Create()));
        Assert.Equal(2, written.RootElement.GetProperty("Steps")[3].GetProperty("Buildings").GetInt32());
        Assert.False(written.RootElement.GetProperty("Steps")[0].TryGetProperty("Buildings", out _));
    }

    /// <summary>Object steps reject unknown fields and incompatible actions.</summary>
    [Theory]
    [InlineData("{ \"Build\": \"PowerStation\", \"Bogus\": 1 }")]
    [InlineData("{ \"Upgrade\": \"Tanker\" }")]
    [InlineData("{ \"WaitFor\": \"SomethingElse\" }")]
    [InlineData("{ \"Produce\": \"Tanker\", \"UntilCount\": 0 }")]
    [InlineData("{ \"Upgrade\": \"PowerStation\", \"Buildings\": 0 }")]
    [InlineData("{ \"Build\": \"PowerStation\", \"Buildings\": 2 }")]
    [InlineData("{ \"Build\": \"PowerStation\", \"As\": \"first\" }")]
    [InlineData("{ \"Upgrade\": \"PowerStation\", \"Instance\": \"first\" }")]
    public void RejectsInvalidObjectSteps(string step) => Assert.Throws<InvalidDataException>(() =>
        BuildOrderFormat.Read($"{{ \"Schema\": \"build-order-2\", \"Steps\": [{step}] }}", Create()));

    /// <summary>Roles, identifiers, parameters and repetitions resolve to the in-memory form.</summary>
    [Fact]
    public void ReadResolvesTokens()
    {
        var strategy = Read(["PowerStation", "30*2", "Wait", "Credit:-50", "Limit:2", "Upgrade:VehicleFactory", "OilExtractor", "40"], ["30"], 100, 3);
        Assert.Equal(
        [
            new BuildStep(BuildStepKind.Building, PowerStation), new(BuildStepKind.Unit, Infantry), new(BuildStepKind.Unit, Infantry),
            new(BuildStepKind.Wait, 0), new(BuildStepKind.Credit, -50), new(BuildStepKind.Limit, 2),
            new(BuildStepKind.Upgrade, VehicleFactory), new(BuildStepKind.Extractor, Extractor), new(BuildStepKind.Building, Tower),
        ], strategy.Steps);
        Assert.Equal([Infantry], strategy.Sustain);
        Assert.Equal(100, strategy.Credit);
        Assert.Equal(3, strategy.MaxOrdersPerProducer);
    }

    /// <summary>Single tokens resolve without the repetition shorthand.</summary>
    [Fact]
    public void ParseTokenResolvesSingleTokens()
    {
        Assert.Equal(new BuildStep(BuildStepKind.Upgrade, VehicleFactory), BuildOrderFormat.ParseToken("Upgrade:VehicleFactory", Create()));
        Assert.Equal(new BuildStep(BuildStepKind.Unit, Infantry), BuildOrderFormat.ParseToken("30", Create()));
        Assert.Throws<InvalidDataException>(() => BuildOrderFormat.ParseToken("Tanker*2", Create()));
    }

    /// <summary>Single tokens are written with role names and read back to the same entry.</summary>
    [Fact]
    public void WriteTokenRoundTrips()
    {
        Assert.Equal("Upgrade:VehicleFactory", BuildOrderFormat.WriteToken(new(BuildStepKind.Upgrade, VehicleFactory), Create()));
        foreach (string token in new[] { "Tanker", "Wait", "Credit:-5", "Limit:2", "40" })
        {
            Assert.Equal(token, BuildOrderFormat.WriteToken(BuildOrderFormat.ParseToken(token, Create()), Create()));
        }
    }

    /// <summary>Writing prefers role names and compresses repeated steps, but never Wait or parameters.</summary>
    [Fact]
    public void WriteUsesRolesAndShorthand()
    {
        string[] tokens = ["Tanker*3", "Wait", "Upgrade:VehicleFactory*2", "Credit:5", "Credit:5", "40"];
        Assert.Equal(tokens, Steps(Read(["Tanker", "20", "Tanker", "Wait", "Upgrade:3", "Upgrade:VehicleFactory", "Credit:5", "Credit:5", "40"])));
        Assert.Equal(tokens, Steps(Read(tokens)));
    }

    /// <summary>Invalid tokens, repetitions, parameters and sustain entries are rejected.</summary>
    [Theory]
    [InlineData("Unknown")]
    [InlineData("999")]
    [InlineData("Wait*2")]
    [InlineData("Credit:1*2")]
    [InlineData("Limit:0")]
    [InlineData("30*0")]
    [InlineData("Upgrade:30")]
    public void RejectsInvalidTokens(string token) => Assert.Throws<InvalidDataException>(() => Read([token]));

    /// <summary>Only units can be sustained, and the schema must match.</summary>
    [Fact]
    public void RejectsBuildingSustainAndWrongSchema()
    {
        Assert.Throws<InvalidDataException>(() => Read(["30"], ["PowerStation"]));
        Assert.Throws<InvalidDataException>(() => BuildOrderFormat.Read("""{ "Schema": "build-order-1", "Steps": [] }""", Create()));
    }
}
