using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.FullGame;
using GameAi.EconomyModel.TrainingApp.Strategy;
using GameCoreLib.Headless;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Guards objective authority, checkpoint isolation and the registered optimization ceiling.</summary>
public sealed class FullGameTrainingTests
{
    /// <summary>No resource farming, rebuilding, empty demand or repeated scout action can improve a score.</summary>
    [Fact]
    public void OnlyCompletedObjectiveEffectsCanEarnReward()
    {
        var idle = Result(FullGameOutcome.Timeout);
        var exploitation = idle with
        {
            Income = long.MaxValue, ProducedCombatUnits = int.MaxValue, EconomicActions = int.MaxValue,
            CombatCommands = int.MaxValue, Actions = new Dictionary<string, int> { ["Scout"] = int.MaxValue, ["Rebuild"] = int.MaxValue },
        };
        Assert.Equal(FullGameResult.Fitness([idle], 40000), FullGameResult.Fitness([exploitation], 40000));
        var victory = idle with { Outcome = FullGameOutcome.Victory, Functional = true };
        Assert.True(FullGameResult.Fitness([victory], 40000) > FullGameResult.Fitness([exploitation], 40000));
        var maximumShaping = exploitation with { EnemyDamage = 1, SurvivingCombatUnits = 100000 };
        Assert.True(FullGameResult.Fitness([victory], 40000) > FullGameResult.Fitness([maximumShaping], 40000));
        Assert.True(FullGameResult.Fitness([victory], 40000) > FullGameResult.Fitness([victory with { Functional = false }], 40000));
        Assert.True((victory with { Match = victory.Match with { CompletedTicks = 10000 } }).Shaping(40000) > victory.Shaping(40000));
        var recovery = victory with { SurvivingCombatUnits = null };
        Assert.Equal(recovery.Shaping(40000), (recovery with
        { Match = recovery.Match with { Players = [recovery.Match.Players[0] with { UnitCount = 10000, Resources = int.MaxValue }] } }).Shaping(40000));
    }

    /// <summary>A time limit is not a draw or survival unless the external objective explicitly requests survival.</summary>
    [Fact]
    public void OutcomesRemainDistinct()
    {
        var match = Result(FullGameOutcome.Timeout).Match;
        Assert.Equal(FullGameOutcome.Timeout, FullGameScenario.Classify(match, false, false));
        Assert.Equal(FullGameOutcome.Survived, FullGameScenario.Classify(match, true, false));
        Assert.Equal(FullGameOutcome.Draw, FullGameScenario.Classify(match with { Outcome = HeadlessMatchOutcome.Decided }, false, false));
        Assert.Equal(FullGameOutcome.Defeat, FullGameScenario.Classify(match with { WinningPlayerIds = [2] }, false, false));
        Assert.Equal(FullGameOutcome.Victory, FullGameScenario.Classify(match with { WinningPlayerIds = [1] }, false, false));
        Assert.Equal(FullGameOutcome.Failure, FullGameScenario.Classify(match with { WinningPlayerIds = [1] }, false, true));
    }

    /// <summary>Each mutation survives reload and leaves every other policy byte-for-byte unchanged.</summary>
    [Fact]
    public void AlternatingMutationFreezesOtherPolicies()
    {
        var source = NeonModelBundle.Load(Path.Combine(AppContext.BaseDirectory, "NN4", "bundle-nn6.json"));
        string directory = Path.Combine(Path.GetTempPath(), "neon-nn7-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (string policy in FullGameBundle.Policies)
            {
                double[] weights = FullGameBundle.Weights(source, policy);
                weights[0] += 0.01;
                var mutated = FullGameBundle.Save(source, Path.Combine(directory, policy), policy, weights);
                foreach (string other in FullGameBundle.Policies)
                    Assert.Equal(other == policy ? weights : FullGameBundle.Weights(source, other), FullGameBundle.Weights(mutated, other));
                Assert.NotEqual(source.Id, mutated.Id);
            }
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    /// <summary>Partition identities remain disjoint and the optimizer cannot admit more than its registered matches.</summary>
    [Fact]
    public void BudgetAndPartitionsAreBounded()
    {
        var config = new FullGameConfiguration();
        config.Validate();
        var cases = new[] { "training", "validation", "final-test" }.SelectMany(config.Episodes).ToArray();
        Assert.Equal(33, cases.Length);
        Assert.Equal(33, cases.Select(episode => episode.Seed).Distinct().Count());
        Assert.All(cases.Where(episode => episode.Opponent == "recovery"), episode => { Assert.False(episode.Swapped); Assert.True(episode.Fog); });
        Assert.Throws<ArgumentException>(() => (config with { MaximumMatches = 257 }).Validate());
        Assert.Throws<ArgumentException>(() => (config with { MaximumSeconds = 7201 }).Validate());
        Assert.Throws<ArgumentException>(() => (config with { ValidationSeed = config.FinalSeed }).Validate());
        using var budget = new StrategyTrainingBudget(1, 10, CancellationToken.None);
        budget.StartMatch();
        Assert.Throws<InvalidOperationException>(budget.StartMatch);
        Assert.Equal(1, budget.Matches);
    }

    /// <summary>Constructs comparable evaluator records without granting actor access to the external objective.</summary>
    private static FullGameResult Result(FullGameOutcome outcome)
    {
        var episode = new FullGameConfiguration().Episodes("training")[0];
        var own = new MatchPlayerStatistics(1, GameSpriteFaction.Remnants, 1, false, 2, 1, 26000, 0, 0, 0, 0);
        var match = new HeadlessMatchResult(HeadlessMatchOutcome.Undecided, 40000, null, [], 0, null!, [own], [], []);
        return new(episode, "test", match, outcome, true, null, null, 0, 0, 0, 0, 0, false, 0, 0, 0, 2,
            new Dictionary<string, int>(), "test", null);
    }
}
