using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel;
using GameAi.EconomyModel.TrainingApp.FullGame;
using GameAi.EconomyModel.TrainingApp.Exploration;
using GameCoreLib.SpriteFiles;
using Xunit;
using Xunit.Abstractions;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Verifies ordinary autonomous players issue meaningful neural actions during actual ground raids.</summary>
public sealed class FullGameScenarioTests(ITestOutputHelper output)
{
    /// <summary>Fresh intent identities cannot change decision-content hashes or real simulation replay.</summary>
    [Fact]
    [Trait("Category", "LongRunning")]
    public void RepeatedFullGamesHaveIdenticalDecisions()
    {
        var config = new FullGameConfiguration { MaximumTicks = 10000, ContestTicks = 10000 };
        var episode = config.Episodes("training")[0];
        var bundle = NeonModelBundle.Load(Path.Combine(AppContext.BaseDirectory, "NN4", "bundle-nn6.json"));
        var scenario = new FullGameScenario();
        var first = scenario.Run(episode, config, bundle, CancellationToken.None);
        var second = scenario.Run(episode, config, bundle, CancellationToken.None);
        Assert.True(first.Functional);
        Assert.True(second.Functional);
        Assert.Equal(first.Match.StateHash, second.Match.StateHash);
        Assert.Equal(first.Decisions, second.Decisions);
    }

    /// <summary>Combat-time economic failures retain actionable reasons during a losing contest.</summary>
    [Fact]
    [Trait("Category", "LongRunning")]
    public void ArgonCombatRetainsEconomicFailureEvidence()
    {
        var config = new FullGameConfiguration();
        var episode = config.Episodes("training").Single(episode => episode.Opponent == "argon" && episode.Faction == GameSpriteFaction.Remnants);
        var bundle = NeonModelBundle.Load(Path.Combine(AppContext.BaseDirectory, "NN4", "bundle-nn6.json"));
        var result = new FullGameScenario().Run(episode, config, bundle, CancellationToken.None);
        output.WriteLine(System.Text.Json.JsonSerializer.Serialize(result.EconomicFailures));
        Assert.Empty(result.Match.AiFailures);
        Assert.True(result.ProducedCombatUnits > 0);
        Assert.Equal(result.Rejections, result.EconomicFailures.Count);
        Assert.All(result.EconomicFailures, failure => Assert.False(string.IsNullOrWhiteSpace(failure.Reason)));
        Assert.True(result.Progress[^1].Losses > result.Progress[^2].Losses);
    }

    /// <summary>An always-waiting economy cannot pass by retaining its resources or surviving against a passive opponent.</summary>
    /// <remarks>
    /// The wait comes from an explicit teacher. A model of zero weights no longer waits forever, because the economy
    /// manager overrides a funded wait of a minute with its most productive action, and it then wins this episode.
    /// </remarks>
    [Fact]
    [Trait("Category", "LongRunning")]
    public void RequestingNothingFailsTheFunctionalGate()
    {
        var config = new FullGameConfiguration { MaximumTicks = 10000, ContestTicks = 10000 };
        var bundle = NeonModelBundle.Load(Path.Combine(AppContext.BaseDirectory, "NN4", "bundle-nn6.json"));
        var result = new FullGameScenario().Run(config.Episodes("training")[0], config, bundle, CancellationToken.None,
            economyTeacher: new AlwaysWaitingEconomy());
        Assert.False(result.Functional);
        Assert.Equal(0, result.EconomicActions);
        Assert.Equal(0, result.ProducedCombatUnits);
        Assert.Empty(result.Match.AiFailures);
    }

    /// <summary>Answers every economic decision with a wait.</summary>
    private sealed class AlwaysWaitingEconomy : IEconomyDecisionPolicy
    {
        /// <inheritdoc/>
        public EconomyDecision Decide(EconomyDecisionContext context) => EconomyDecision.Wait;
    }

    /// <summary>A cancelled scout move must not renew its deadline forever and leave a reachable corner building undiscovered.</summary>
    [Fact]
    [Trait("Category", "LongRunning")]
    public void CancelledScoutMovementDoesNotStallTheEndgame()
    {
        var config = new FullGameConfiguration();
        var episode = config.Episodes("validation").Single(episode => episode.Opponent == "recovery" && episode.Faction == GameSpriteFaction.Mechanoids);
        var bundle = NeonModelBundle.Load(Path.Combine(AppContext.BaseDirectory, "NN4", "bundle-nn6.json"));
        var result = new ExplorationScenario().Run(new("depletion", episode.Faction, episode.Seed, episode.MapFamily),
            new ExplorationConfiguration(), bundle, false, null, CancellationToken.None);
        Assert.True(result.Passed, result.Diagnostic);
        Assert.True(result.Eliminated);
    }

    /// <summary>The external recovery objective uses a genuinely observed source and requires actual post-depletion delivery.</summary>
    [Theory]
    [Trait("Category", "LongRunning")]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void RecoveryDeliversFromAnObservedDistantSource(GameSpriteFaction faction)
    {
        var config = new FullGameConfiguration { FinalSeed = 20720101, FinalMapFamily = 2 };
        var episode = config.Episodes("final-test").Single(episode => episode.Opponent == "recovery" && episode.Faction == faction);
        var bundle = NeonModelBundle.Load(Path.Combine(AppContext.BaseDirectory, "NN4", "bundle-nn6.json"));
        var result = new FullGameScenario().Run(episode, config, bundle, CancellationToken.None);
        Assert.True(result.Functional, result.Diagnostic);
        Assert.NotNull(result.RestoredIncomeTick);
        Assert.True(result.DeliveredRecoveryOil > 0);
        Assert.Equal(FullGameOutcome.Victory, result.Outcome);
    }

    /// <summary>The registered attack must actually happen and provoke neural military responses in each faction.</summary>
    [Theory]
    [Trait("Category", "LongRunning")]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void GroundRaidProvokesMeaningfulActions(GameSpriteFaction faction)
    {
        var config = new FullGameConfiguration();
        var episode = config.Episodes("validation").Single(episode => episode.Opponent == "raid" && episode.Faction == faction);
        var bundle = NeonModelBundle.Load(Path.Combine(AppContext.BaseDirectory, "NN4", "bundle-nn6.json"));
        var result = new FullGameScenario().Run(episode, config, bundle, CancellationToken.None);
        Assert.True(result.Functional, result.Diagnostic);
        Assert.Equal(6, result.RaidUnits);
        Assert.True(result.ResponsesUnderAttack > 0);
        Assert.True(result.ProducedCombatUnits > 0);
        Assert.False(result.OwnershipConflict);
        Assert.Empty(result.Match.AiFailures);
    }
}
