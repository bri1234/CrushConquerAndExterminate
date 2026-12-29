using System.Text.Json;
using GameAi.EconomyModel;
using Xunit;
using static GameAi.EconomyModel.EconomyMeasure;

namespace GameAi.EconomyModel.Tests;

/// <summary>Checks measures, timings, requirements, aggregation and validation of optimization objectives.</summary>
public sealed class ObjectiveTests
{
    private const int Headquarters = 1, Research = 2, Unit = 3, Tanker = 4, Plant = 5, End = 100;

    private static readonly EconomyScenario Start = new() { Buildings = [new(Headquarters)], MaximumTicks = End };

    /// <summary>Two units at ticks 20 and 60, a tanker at 30 and a plant at 50 besides the initial headquarters.</summary>
    private static readonly EconomyResult Camp = Result([
        new(20, 1, Unit, null), new(30, 2, Tanker, null), new(50, 3, Plant, 2), new(60, 1, Unit, null),
    ], tanker: 70, passive: 30);

    /// <summary>Counts, costs and caps selected buildings and units at the end of the run.</summary>
    [Fact]
    public void MeasuresAtEnd()
    {
        Assert.Equal(2, Value(new(ProducedUnits, 1, EconomySelections.CombatUnits)));
        Assert.Equal(40, Value(new(ProducedUnits, 1, Value: EconomyValuation.Cost)));
        Assert.Equal(2, Value(new(Buildings, 1)));
        Assert.Equal(1, Value(new(Buildings, 1, "5")));
        Assert.Equal(1, Value(new(ProducedUnits, 1, EconomySelections.CombatUnits, Target: 1)));
        Assert.Equal(100, Value(new(Income, 1)));
        Assert.Equal(-35, Value(new(TankerIncome, -0.5)));
    }

    /// <summary>Weights completions by the time left and measures the tick at which a target is reached.</summary>
    [Fact]
    public void MeasuresOverTime()
    {
        Assert.Equal(100 + 30 * 0.5, Value(new(Buildings, 1, Value: EconomyValuation.Cost, Time: EconomyTiming.Discounted)));
        Assert.Equal(0.8, Value(new(ProducedUnits, 1, EconomySelections.CombatUnits, Time: EconomyTiming.Discounted, Target: 1)), 12);
        Assert.Equal(60, Value(new(ProducedUnits, 1, EconomySelections.CombatUnits, Time: EconomyTiming.TimeReached, Target: 2)));
        Assert.Equal(End, Value(new(ProducedUnits, 1, EconomySelections.CombatUnits, Time: EconomyTiming.TimeReached, Target: 3)));
    }

    /// <summary>Upgrade levels are replayed from the upgrade commands and completions.</summary>
    [Fact]
    public void ReplaysUpgradeLevels()
    {
        var scenario = Start with
        {
            Buildings = [new(Headquarters), new(Research)]
        };
        var result = Result([new(40, 5, Headquarters, null)], [new(10, new(EconomyActionKind.Upgrade, ProducerId: 2, TargetId: 1), 5)]);
        Assert.Equal(1, Value(new(UpgradeLevel, 1, "Headquarters"), scenario, result));
        Assert.Equal(40, Value(new(UpgradeLevel, 1, "Headquarters", Time: EconomyTiming.TimeReached, Target: 1), scenario, result));
        var objective = new EconomyObjective { Requirements = [new(UpgradeLevel, 1, "Headquarters", Deadline: 30)] };
        Assert.Equal(0, objective.Score([(scenario, result)], Definitions()).Fulfillment);
    }

    /// <summary>Requirements are rated by their degree of fulfillment and rank above any objective value.</summary>
    [Fact]
    public void RatesRequirementsBeforeValue()
    {
        var objective = new EconomyObjective
        {
            Terms = [new(Income, 10)],
            Requirements = [new(Buildings, 1, "5", Deadline: 50), new(ProducedUnits, 4, EconomySelections.CombatUnits)],
        };
        var score = objective.Score([(Start, Camp)], Definitions());
        Assert.Equal(new EconomyObjectiveScore(0.75, 1000), score);
        Assert.False(score.RequirementsMet);
        Assert.True(score.CompareTo(new(1, 0)) < 0);
        Assert.Equal(0, (objective with
        {
            Requirements = [new(Buildings, 1, "5", Deadline: 49)]
        }).Score([(Start, Camp)], Definitions()).Fulfillment);
    }

    /// <summary>Scenario scores are combined by mean, minimum or mean minus standard deviation.</summary>
    [Theory]
    [InlineData(EconomyAggregate.Mean, 200)]
    [InlineData(EconomyAggregate.Min, 100)]
    [InlineData(EconomyAggregate.MeanMinusStandardDeviation, 100)]
    public void AggregatesScenarios(EconomyAggregate aggregate, double expected)
    {
        var objective = new EconomyObjective { Aggregate = aggregate };
        Assert.Equal(expected, objective.Score([(Start, Result([], tanker: 100)), (Start, Result([], passive: 300))], Definitions()).Value);
    }

    /// <summary>Invalid combinations of measure, selection, valuation, timing, target and deadline are rejected.</summary>
    [Fact]
    public void RejectsInvalidObjectives()
    {
        EconomyObjectiveTerm[] terms =
        [
            new(Income, 1, Value: EconomyValuation.Cost), new(Income, 1, Time: EconomyTiming.Discounted), new(Income, 1, "Headquarters"),
            new(ProducedUnits, 1, Time: EconomyTiming.TimeReached), new(UpgradeLevel, 1), new(UpgradeLevel, 1, "5"),
            new(Buildings, 1, "3"), new(Buildings, 1, "Unknown"), new(Buildings, 1, Target: 0), new(Buildings, double.NaN),
        ];
        foreach (var term in terms)
        {
            Assert.Throws<ArgumentException>(() => new EconomyObjective { Terms = [term] }.Validate(Definitions()));
        }

        Assert.Throws<ArgumentException>(() => new EconomyObjective { Requirements = [new(Income, 10, Deadline: 5)] }.Validate(Definitions()));
        Assert.Throws<ArgumentException>(() => new EconomyObjective { Terms = [] }.Validate(Definitions()));
        Assert.Throws<ArgumentException>(() => new EconomyObjective().Score([(Start with { MaximumTicks = End + 1 }, Camp)], Definitions()));
        Assert.Throws<ArgumentException>(() => new EconomyObjective { Requirements = [new(Buildings, 1, Deadline: End + 1)] }
            .Score([(Start, Camp)], Definitions()));
    }

    /// <summary>A search configuration read from JSON runs every scenario until its time limit.</summary>
    [Fact]
    public void EvaluatesConfigurationFromJson()
    {
        const string json = """
            {
              "Scenarios": [ { "Buildings": [ { "DefinitionId": 1 }, { "DefinitionId": 5 } ], "InitialResources": 100,
                "MaximumTechnologyLevel": 0, "MaximumTicks": 50 } ],
              "Objective": {
                "Requirements": [ { "Measure": "ProducedUnits", "Select": "CombatUnits", "Count": 2 } ],
                "Terms": [ { "Measure": "ProducedUnits", "Weight": 1 }, { "Measure": "PassiveIncome", "Weight": 1 } ],
                "Aggregate": "Min"
              }
            }
            """;
        var configuration = JsonSerializer.Deserialize<EconomySearchConfiguration>(json,
            new JsonSerializerOptions { UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow })!;
        configuration.Validate(Definitions());
        var score = configuration.Evaluate(Definitions(), () => new ScriptedEconomyPolicy([new(0, new(EconomyActionKind.Produce, Unit, 1, 2))]));
        Assert.True(score.RequirementsMet);
        // Two units plus five payments of the plant at ticks 1, 11, 21, 31 and 41.
        Assert.Equal(2 + 5 * 5, score.Value);
    }

    /// <summary>Replayed building counts and upgrade levels agree with the final state of a real simulation run.</summary>
    [Fact]
    public void ReplayMatchesSimulation()
    {
        var scenario = new EconomyScenario
        {
            Buildings = [new(Headquarters), new(Research)],
            InitialResources = 1000,
            MaximumTechnologyLevel = 1,
            MaximumTicks = 200
        };
        var result = new EconomySimulation(Definitions(), scenario, new ScriptedEconomyPolicy([
            new(0, new(EconomyActionKind.Upgrade, ProducerId: 2, TargetId: 1)),
            new(0, new(EconomyActionKind.Produce, Plant, 1)),
        ])).Run();
        Assert.Equal(1, result.Buildings.Single(b => b.Id == 1).Level);
        Assert.Equal(1, Value(new(UpgradeLevel, 1, "Headquarters"), scenario, result));
        Assert.Equal(result.Buildings.Count, Value(new(Buildings, 1), scenario, result));
    }

    /// <summary>Rates one run with a single term of weight one or the given weight.</summary>
    private static double Value(EconomyObjectiveTerm term, EconomyScenario? scenario = null, EconomyResult? result = null) =>
        new EconomyObjective { Terms = [term] }.Score([(scenario ?? Start, result ?? Camp)], Definitions()).Value;

    /// <summary>Creates a finished run at the end with the given completions, commands and income.</summary>
    private static EconomyResult Result(EconomyCompletion[] completions, EconomyCommand[]? commands = null, long tanker = 0, long passive = 0) =>
        new(End, 0, tanker, passive, [], new Dictionary<int, EconomyUnitCount>(), [],
            commands ?? [], 0, 0, 0, completions, [], []);

    /// <summary>Creates a catalog with an upgradeable headquarters, research, a combat unit, a tanker and a paying plant.</summary>
    private static EconomyDefinitions Definitions() => new([
        new(Headquarters, "Headquarters", 100, 10, Headquarters, 0, true, Upgradeable: true),
        new(Research, "Research", 50, 10, Headquarters, 0, true, IsResearch: true),
        new(Unit, "Unit", 10, 10, Headquarters, 0, false), new(Tanker, "Tanker", 20, 10, Headquarters, 0, false, IsTanker: true),
        new(Plant, "Plant", 30, 10, Headquarters, 0, true, PassiveIncome: new(5, 10)),
    ], [new(40, 10, 65536), new(40, 10, 65536)], 1, 1, 10, 10, 99, "objective", new TestRules(),
        new Dictionary<string, int> { ["Headquarters"] = Headquarters, ["ResearchBuilding"] = Research });
}
