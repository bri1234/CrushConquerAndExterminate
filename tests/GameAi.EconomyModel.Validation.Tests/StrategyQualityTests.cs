using GameAi.AiBotNeon.Strategy;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.TrainingApp.Strategy;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Checks economic screening against hidden regressions, unobserved lessons and missing recovery.</summary>
public sealed class StrategyQualityTests
{
    /// <summary>Fully observed synthetic evidence can pass the fixed economic checks without promoting a model.</summary>
    [Fact]
    public void CompleteEconomicEvidencePassesScreening()
    {
        var result = StrategyAcceptance.Evaluate(CompleteEvidence(), new());
        Assert.True(result.ReadyForExtendedValidation);
        Assert.Empty(result.Issues);
        Assert.Equal(24, result.Groups.Count);
    }

    /// <summary>A good overall mean cannot conceal a serious loss in one faction/category.</summary>
    [Fact]
    public void AggregateImprovementDoesNotHideRegressions()
    {
        var evidence = CompleteEvidence();
        evidence[0] = evidence[0] with { Neural = evidence[0].Neural with
        {
            Evaluation = evidence[0].Neural.Evaluation with { Fitness = 0.3 },
        } };
        var result = StrategyAcceptance.Evaluate(evidence, new());
        Assert.True(result.FinalTestDifference > 0);
        Assert.False(result.CaseRegressionsPassed);
        Assert.False(result.GroupRegressionsPassed);
        Assert.False(result.ReadyForExtendedValidation);
    }

    /// <summary>Scenario labels alone and absent income cannot establish actual strategy coverage.</summary>
    [Fact]
    public void MissingBehaviorAndUnrealizedExercisesBlockScreening()
    {
        var evidence = CompleteEvidence();
        evidence[0] = evidence[0] with { Reference = evidence[0].Reference with { FirstIncomeTick = null } };
        for (int i = 0; i < evidence.Count; i++)
        {
            evidence[i] = evidence[i] with { NeuralDecisions = [evidence[i].NeuralDecisions[0]] };
        }
        var loss = evidence.FindIndex(row => row.Episode.Category == "replacement");
        evidence[loss] = evidence[loss] with { Neural = evidence[loss].Neural with { LossesApplied = 0 } };
        var result = StrategyAcceptance.Evaluate(evidence, new());
        Assert.True(result.ScenarioCoveragePassed);
        Assert.False(result.StrategyCoveragePassed);
        Assert.False(result.ExercisesRealized);
        Assert.Contains(result.Issues, issue => issue.Reason == "loss-exercise-not-applied");
        Assert.False(result.ReadyForExtendedValidation);
    }

    /// <summary>Aggregate fitness cannot excuse late income, skipped technology or missing station recovery.</summary>
    [Fact]
    public void IncomeTechnologyAndRecoveryHaveSeparateChecks()
    {
        var evidence = CompleteEvidence();
        evidence[0] = evidence[0] with { Neural = evidence[0].Neural with { FirstIncomeTick = 9000 } };
        int technology = evidence.FindIndex(row => row.Episode.Category == "technology");
        evidence[technology] = evidence[technology] with { Neural = evidence[technology].Neural with
        {
            FinalGoalProgress = new Dictionary<string, double> { ["Upgrade:InfantryFactory"] = 0 },
        } };
        int recovery = evidence.FindIndex(row => row.Episode.Category == "recovery");
        evidence[recovery] = evidence[recovery] with { Neural = evidence[recovery].Neural with
        {
            Evaluation = evidence[recovery].Neural.Evaluation with { Income = 500 },
        } };
        var result = StrategyAcceptance.Evaluate(evidence, new());
        Assert.False(result.IncomePassed);
        Assert.False(result.CaseRegressionsPassed);
        Assert.False(result.RecoveryPassed);
        Assert.False(result.ReadyForExtendedValidation);
    }

    /// <summary>Deliveries before a completed replacement cannot count as resumed station income.</summary>
    [Fact]
    public void RecoveryRequiresIncomeAfterTheReplacementIsOperational()
    {
        var evidence = CompleteEvidence();
        int recovery = evidence.FindIndex(row => row.Episode.Category == "recovery");
        var row = evidence[recovery];
        evidence[recovery] = row with { Neural = row.Neural with
        {
            Timeline = [new(row.Episode.MaximumTicks, 1, 100, 1000, 1, 2, 8, 0, 0)
            {
                GoalProgress = new Dictionary<string, double> { ["Buildings:PowerStation"] = 1 },
            }],
        } };
        Assert.False(StrategyAcceptance.Evaluate(evidence, new()).RecoveryPassed);
    }

    /// <summary>A controller request does not demonstrate parallel production or composition if execution never delivers it.</summary>
    [Fact]
    public void RequestedCapacityAndCompositionMustActuallyBeDemonstrated()
    {
        var evidence = CompleteEvidence();
        int production = evidence.FindIndex(row => row.Episode.Category == "production");
        evidence[production] = evidence[production] with { Reference = evidence[production].Reference with
        {
            FinalGoalProgress = new Dictionary<string, double> { ["Buildings:InfantryFactory"] = 0.5 },
        } };
        int mixed = evidence.FindIndex(row => row.Episode.Category == "mixed-army");
        evidence[mixed] = evidence[mixed] with { Reference = evidence[mixed].Reference with
        {
            FinalGoalProgress = new Dictionary<string, double> { ["Units:InfantryType2"] = 1, ["Units:VehicleType1"] = 0 },
        } };
        var result = StrategyAcceptance.Evaluate(evidence, new());
        Assert.False(result.ExercisesRealized);
        Assert.Contains(result.Issues, issue => issue.Reason == "reference-capacity-unfulfilled");
        Assert.Contains(result.Issues, issue => issue.Reason == "reference-composition-unfulfilled");
        Assert.False(result.ReadyForExtendedValidation);
    }

    /// <summary>Balancing limits long emergencies while retaining minority labels and explicit absent classes.</summary>
    [Fact]
    public void ImitationBalancingIsBoundedAndDeterministic()
    {
        var samples = Enumerable.Range(0, 20).Select(index => Sample(StrategyKind.Recovery, index / 20.0)).ToList();
        samples.Add(Sample(StrategyKind.Technology, 0.5));
        samples.Add(Sample(StrategyKind.Growth, 0.2));
        var first = StrategyDemonstrations.Balance(samples, 5, 1);
        var second = StrategyDemonstrations.Balance(samples, 5, 1);
        Assert.Equal(15, first.Count);
        Assert.All(first.GroupBy(StrategyDemonstrations.Kind), group => Assert.Equal(5, group.Count()));
        Assert.Equal(first.Select(sample => sample.CopyFeatures()[0][0]), second.Select(sample => sample.CopyFeatures()[0][0]));
        Assert.Equal(3, first.Select(StrategyDemonstrations.Kind).Distinct().Count());
        Assert.Throws<ArgumentException>(() => StrategyDemonstrations.Balance([], 5, 1));
        var invalid = new double[72];
        invalid[48] = 1;
        invalid[49] = 1;
        invalid[50] = -1;
        Assert.Throws<ArgumentException>(() => StrategyDemonstrations.Kind(new([invalid, new double[72]], 0)));
    }

    /// <summary>Independent external phases include explicit deadlines, factory capacity and upgrade/recovery targets.</summary>
    [Fact]
    public void CurriculumCoversEconomicResponsibilities()
    {
        var episodes = new StrategyTrainingConfiguration().Episodes().Test;
        Assert.All(episodes.Where(episode => episode.Category != "opening"), episode => Assert.Equal(24000, episode.MaximumTicks));
        Assert.All(episodes.Where(episode => episode.Category == "technology"), episode => Assert.Contains(
            episode.DemandPhases.SelectMany(phase => phase.Goals), goal => goal.Kind == EconomyHeadlessGoalKind.Upgrade));
        Assert.All(episodes.Where(episode => episode.Category == "recovery"), episode => Assert.Single(episode.Disruptions));
        Assert.All(episodes.Where(episode => episode.Category == "production"), episode => Assert.Contains(
            episode.DemandPhases.SelectMany(phase => phase.Goals), goal => goal.Role == "InfantryFactory" && goal.Target == 2));
        Assert.Throws<ArgumentException>(() => new StrategyAcceptanceSettings { MaximumCaseRegression = double.NaN }.Validate());
        Assert.Throws<ArgumentException>(() => StrategyAcceptance.Evaluate([], new()));
    }

    /// <summary>Constructs one isolated example with a valid strategy indicator and a competing alternative.</summary>
    private static RankingImitationSample Sample(StrategyKind kind, double value)
    {
        var chosen = new double[72];
        chosen[0] = value;
        chosen[48 + (int)kind] = 1;
        var other = new double[72];
        other[48] = 1;
        return new([chosen, other], 0);
    }

    /// <summary>Builds complete paired evidence for testing the screening logic without unnecessary game rollouts.</summary>
    private static List<StrategyComparison> CompleteEvidence()
    {
        var result = new List<StrategyComparison>();
        var traces = Enum.GetValues<StrategyKind>().Select((kind, index) => new StrategyDecisionSample(
            index * 200, kind, kind is StrategyKind.Replacement or StrategyKind.Recovery, index, 32, true, 0, 0, 5, 1)).ToArray();
        foreach (var episode in new StrategyTrainingConfiguration().Episodes().Test)
        {
            var goals = episode.PhaseAt(episode.MaximumTicks).Goals.ToDictionary(goal => $"{goal.Kind}:{goal.Role}", _ => 1.0);
            int losses = episode.Disruptions.Sum(loss => loss.Count);
            var reference = new EconomyHeadlessEvaluation(new(episode.Name, 0.5, 1, 0.5, 1000, 100, 10, 0),
                episode.MaximumTicks, 0, 1, 1, 0, 1, 2, 8, 1)
            {
                FirstIncomeTick = 3000, FinalGoalProgress = goals, LossesApplied = losses,
                Timeline = [new(episode.MaximumTicks / 2, 0.5, 100, 500, 1, 2, 8, 0, 0)
                {
                    GoalProgress = new Dictionary<string, double> { ["Buildings:PowerStation"] = 1 },
                }],
            };
            var neural = reference with { Evaluation = reference.Evaluation with { Fitness = 0.52 } };
            result.Add(new("final-test", episode, reference, neural, traces, traces));
        }
        return result;
    }
}
