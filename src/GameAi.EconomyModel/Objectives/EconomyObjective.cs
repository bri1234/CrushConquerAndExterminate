using System.Text.Json.Serialization;

namespace GameAi.EconomyModel;

/// <summary>Quantity of a run that an objective measures.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<EconomyMeasure>))]
public enum EconomyMeasure
{
    /// <summary>All resources credited by tanker deliveries and passive payments.</summary>
    Income,

    /// <summary>Resources credited by tanker deliveries.</summary>
    TankerIncome,

    /// <summary>Resources credited by passive building payments.</summary>
    PassiveIncome,

    /// <summary>Resources available at the end of the run.</summary>
    Resources,

    /// <summary>Operational buildings, including initial buildings and deployed extractors.</summary>
    Buildings,

    /// <summary>Highest level among the selected buildings.</summary>
    UpgradeLevel,

    /// <summary>Completed units, excluding initial and granted units.</summary>
    ProducedUnits,

    /// <summary>Units available at the end of the run.</summary>
    AvailableUnits,

    /// <summary>Order ticks spent waiting for resources.</summary>
    StalledTicks,
}

/// <summary>How buildings and units are counted.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<EconomyValuation>))]
public enum EconomyValuation
{
    /// <summary>Each copy counts one.</summary>
    Count,

    /// <summary>Each copy counts its cost, so that all measures share the unit of resources.</summary>
    Cost,
}

/// <summary>Point in time or course over time that a term rates.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<EconomyTiming>))]
public enum EconomyTiming
{
    /// <summary>The value at the end of the run.</summary>
    AtEnd,

    /// <summary>Each completion counts with the factor (end − tick) / end, where end is the scenario's time limit, so that early completions count more.</summary>
    Discounted,

    /// <summary>The tick at which the value reaches the target, or the end of the run when it is never reached.</summary>
    TimeReached,
}

/// <summary>Combination of the scores of several scenarios.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<EconomyAggregate>))]
public enum EconomyAggregate
{
    /// <summary>The mean over all scenarios.</summary>
    Mean,

    /// <summary>The worst scenario.</summary>
    Min,

    /// <summary>The mean minus the population standard deviation, which penalizes uneven results.</summary>
    MeanMinusStandardDeviation,
}

/// <summary>Selection names for groups of definitions; roles and definition identifiers select single definitions.</summary>
public static class EconomySelections
{
    /// <summary>Every building.</summary>
    public const string AllBuildings = nameof(AllBuildings);

    /// <summary>Every unit.</summary>
    public const string AllUnits = nameof(AllUnits);

    /// <summary>Units that are neither tankers nor deploy into a building.</summary>
    public const string CombatUnits = nameof(CombatUnits);
}

/// <summary>
/// A condition that a strategy must meet: the measure reaches <see cref="Count"/> by the deadline, or
/// by the end of the run when no deadline is given. Only buildings, produced units and upgrade levels have a
/// course over time and accept a deadline.
/// </summary>
public sealed record EconomyRequirement(EconomyMeasure Measure, int Count, string? Select = null,
    EconomyValuation Value = EconomyValuation.Count, int? Deadline = null);

/// <summary>
/// One weighted term of the objective value. <see cref="Target"/> caps the counted value; for
/// <see cref="EconomyTiming.TimeReached"/> it is the value whose reach time is measured, and a negative
/// weight then prefers early strategies.
/// </summary>
public sealed record EconomyObjectiveTerm(EconomyMeasure Measure, double Weight, string? Select = null,
    EconomyValuation Value = EconomyValuation.Count, EconomyTiming Time = EconomyTiming.AtEnd, double? Target = null);

/// <summary>
/// Optimization objective of a build-strategy search. A strategy is rated first by how far it meets
/// the requirements and then by the weighted sum of the terms. Every run lasts until its scenario's
/// <see cref="EconomyScenario.MaximumTicks"/>, where the objective is measured.
/// </summary>
public sealed record EconomyObjective
{
    /// <summary>Conditions that a strategy must meet.</summary>
    public EconomyRequirement[] Requirements { get; init; } = [];

    /// <summary>Weighted terms whose sum is maximized.</summary>
    public EconomyObjectiveTerm[] Terms { get; init; } = [new(EconomyMeasure.Income, 1)];

    /// <summary>Combination of the scores of several scenarios.</summary>
    public EconomyAggregate Aggregate
    {
        get; init;
    }

    /// <summary>Checks measures, selections, valuations, timings, targets and deadlines independently of a scenario.</summary>
    public void Validate(EconomyDefinitions definitions)
    {
        if (!Enum.IsDefined(Aggregate) || Requirements.Length + Terms.Length == 0)
        {
            throw new ArgumentException("An objective needs a known aggregate and a requirement or term.");
        }

        foreach (var requirement in Requirements)
        {
            Check(requirement.Measure, requirement.Select, requirement.Value, definitions);
            if (requirement.Count < 0 || requirement.Deadline is int deadline &&
                (deadline < 0 || !EconomyMeasurement.IsTimed(requirement.Measure)))
            {
                throw new ArgumentException($"Invalid count or deadline of the requirement on {requirement.Measure}.");
            }
        }
        foreach (var term in Terms)
        {
            Check(term.Measure, term.Select, term.Value, definitions);
            if (!double.IsFinite(term.Weight) || !Enum.IsDefined(term.Time) || term.Target is double target && !(target > 0 && double.IsFinite(target)) ||
                term.Time != EconomyTiming.AtEnd && !EconomyMeasurement.IsTimed(term.Measure) ||
                term.Time == EconomyTiming.TimeReached && term.Target is null)
            {
                throw new ArgumentException($"Invalid weight, timing or target of the term on {term.Measure}.");
            }
        }
    }

    /// <summary>Checks that every deadline lies within the time limit of a scenario that the objective rates.</summary>
    public void ValidateDeadlines(EconomyScenario scenario)
    {
        if (Requirements.Any(r => r.Deadline > scenario.MaximumTicks))
        {
            throw new ArgumentException($"A requirement deadline exceeds the time limit {scenario.MaximumTicks} of the scenario {scenario.Name}.");
        }
    }

    /// <summary>Rates the runs of one strategy; every run must last until its scenario's time limit.</summary>
    public EconomyObjectiveScore Score(IEnumerable<(EconomyScenario Scenario, EconomyResult Result)> runs, EconomyDefinitions definitions)
    {
        Validate(definitions);
        var scores = runs.Select(run =>
        {
            ValidateDeadlines(run.Scenario);
            return Score(new EconomyMeasurement(run.Scenario, run.Result, definitions));
        }).ToArray();
        if (scores.Length == 0)
        {
            throw new ArgumentException("At least one run is required.");
        }

        return new(Combine(scores.Select(s => s.Fulfillment)), Combine(scores.Select(s => s.Value)));
    }

    /// <summary>Rates one run: the mean degree to which each requirement is met, and the weighted sum of the terms.</summary>
    private EconomyObjectiveScore Score(EconomyMeasurement measurement)
    {
        double fulfillment = Requirements.Length == 0 ? 1 : Requirements.Average(r => r.Count == 0 ? 1
            : Math.Min(1, measurement.ValueAt(r.Measure, r.Select, r.Value, r.Deadline ?? measurement.End) / r.Count));
        double value = Terms.Sum(t => t.Weight * t.Time switch
        {
            EconomyTiming.Discounted => measurement.Discounted(t.Measure, t.Select, t.Value, t.Target),
            EconomyTiming.TimeReached => measurement.TimeReached(t.Measure, t.Select, t.Value, t.Target!.Value),
            _ => Math.Min(measurement.ValueAt(t.Measure, t.Select, t.Value, measurement.End), t.Target ?? double.PositiveInfinity),
        });
        return new(fulfillment, value);
    }

    /// <summary>Combines the values of all scenarios according to <see cref="Aggregate"/>.</summary>
    private double Combine(IEnumerable<double> values)
    {
        var all = values.ToArray();
        double mean = all.Average();
        return Aggregate switch
        {
            EconomyAggregate.Min => all.Min(),
            EconomyAggregate.MeanMinusStandardDeviation => mean - Math.Sqrt(all.Average(v => (v - mean) * (v - mean))),
            _ => mean,
        };
    }

    /// <summary>Checks that a measure, its selection and its valuation fit together.</summary>
    private static void Check(EconomyMeasure measure, string? select, EconomyValuation value, EconomyDefinitions definitions)
    {
        if (!Enum.IsDefined(measure) || !Enum.IsDefined(value) ||
            value == EconomyValuation.Cost && measure is not (EconomyMeasure.Buildings or EconomyMeasure.ProducedUnits or EconomyMeasure.AvailableUnits))
        {
            throw new ArgumentException($"Invalid valuation {value} of {measure}.");
        }

        EconomyMeasurement.Resolve(measure, select, definitions);
    }
}

/// <summary>
/// Rating of a strategy: first the degree to which the requirements are met (1 when all are met in
/// every scenario), then the objective value. Greater is better.
/// </summary>
public readonly record struct EconomyObjectiveScore(double Fulfillment, double Value) : IComparable<EconomyObjectiveScore>
{
    /// <summary>Whether every requirement is met in every scenario.</summary>
    public bool RequirementsMet => Fulfillment >= 1;

    /// <summary>Compares the fulfillment first and the value only between equally fulfilled scores.</summary>
    public int CompareTo(EconomyObjectiveScore other)
    {
        int fulfillment = Fulfillment.CompareTo(other.Fulfillment);
        return fulfillment != 0 ? fulfillment : Value.CompareTo(other.Value);
    }
}
