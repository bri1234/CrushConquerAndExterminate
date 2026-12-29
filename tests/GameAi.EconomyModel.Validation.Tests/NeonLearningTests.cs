using GameAi.EconomyModel.TrainingApp.Learning;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Guards the offline boundary, paired statistics and fast continuation workflow.</summary>
public sealed class NeonLearningTests
{
    /// <summary>Each group covers all factions and the fresh schedule shares no family or seed with development.</summary>
    [Fact]
    public void LeagueFreezesSeparateFamiliesAndMix()
    {
        var training = NeonLeague.Schedule("train");
        var screen = NeonLeague.Schedule("screen");
        var fixedPool = NeonLeague.Schedule("fixed");
        var final = NeonLeague.Schedule("final");
        Assert.Equal(9, screen.Select(c => (c.Own, c.Enemy)).Distinct().Count());
        Assert.Equal(new[] { 6, 5, 4, 3, 2 }, new[] { "previous", "current", "argon", "helium", "raid" }
            .Select(name => screen.Count(c => c.Opponent == name)).ToArray());
        Assert.All(training.GroupBy(c => c.Opponent), group =>
            Assert.Equal(9, group.Select(c => (c.Own, c.Enemy)).Distinct().Count()));
        var repeat = NeonLeague.Schedule("extension");
        Assert.Equal(fixedPool.Select(c => (c.Own, c.Enemy, c.Opponent, c.Ticks)),
            repeat.Select(c => (c.Own, c.Enemy, c.Opponent, c.Ticks)));
        Assert.All(repeat, c => Assert.False(c.Barrier || c.Micro || c.Family == fixedPool[0].Family));
        var development = training.Concat(screen).Concat(fixedPool);
        Assert.Empty(repeat.Select(c => c.Seed).Intersect(development.Select(c => c.Seed)));
        var barriers = NeonLeague.Schedule("barrier");
        Assert.Equal(6, barriers.Length);
        Assert.All(barriers, c => Assert.True(c.Barrier && c.Fog && !c.Micro && c.Ticks == 36000));
        Assert.All(barriers.GroupBy(c => c.Family), group => Assert.Equal(3, group.DistinctBy(c => c.Own).Count()));
        Assert.Empty(barriers.Select(c => c.Seed).Intersect(development.Concat(repeat).Select(c => c.Seed)));
        development = development.Concat(repeat).Concat(barriers);
        Assert.Empty(final.Select(c => c.Seed).Intersect(development.Select(c => c.Seed)));
        Assert.Empty(final.Select(c => c.Family).Intersect(development.Select(c => c.Family)));
        Assert.Equal(2, final.Where(c => c.Barrier).Select(c => c.Family).Distinct().Count());
    }

    /// <summary>Both exact Helium starts require late activity without turning the original timeout into a loss.</summary>
    [Fact]
    public void StallRegressionsRequireSafePressureAndNoDefeat()
    {
        var cases = StallReview.Schedule();
        Assert.Equal(new LeagueCase(43012, GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn,
            "helium", 3, false, true, 3, 22000, 96000, false), cases[0]);
        Assert.Equal(new LeagueCase(45011, GameSpriteFaction.Mechanoids, GameSpriteFaction.Remnants,
            "helium", 2, false, true, 3, 22000, 96000, false), cases[1]);
        var game = new LeagueGame(true, false, null, 96000, 0, 40602, 17881, 0, 0, false, [], []);
        Assert.False(StallReview.Passed(game, 17881, cases[0].Ticks));
        Assert.False(StallReview.Passed(game with { Damage = 0, LastDamage = 0 }, 0, cases[1].Ticks));
        var active = game with { LastDamage = 24001 };
        Assert.True(StallReview.Passed(active, 24001, cases[0].Ticks));
        Assert.True(StallReview.Passed(active with { Ticks = 36000 }, 24001, cases[0].Ticks));
        Assert.False(StallReview.Passed(active with { Ticks = 36000 }, 24000, cases[0].Ticks));
        Assert.False(StallReview.Passed(active with { Result = 0 }, 24001, cases[0].Ticks));
        Assert.False(StallReview.Passed(active with { Damage = 0 }, 0, cases[0].Ticks));
        Assert.False(StallReview.Passed(active with { Illegal = 1 }, 24001, cases[0].Ticks));
        Assert.False(StallReview.Passed(active with { Failures = 1 }, 24001, cases[0].Ticks));
        Assert.False(StallReview.Passed(active with { Conflict = true }, 24001, cases[0].Ticks));
        Assert.True(StallReview.Passed(game with { Result = 1, Ticks = 18000 }, 17881, cases[0].Ticks));
    }

    /// <summary>One timeout is half a point for comparison only. Missing sides must never enter a report.</summary>
    [Fact]
    public void PairedReportsRejectDuplicateSidesAndShortTimeouts()
    {
        var item = NeonLeague.Schedule("screen")[0];
        var first = new LeagueGame(false, false, 1, 120, 0, 0, 0, 0, 0, false, [20], []);
        var block = new LeagueBlock(item, [first, first with { Swapped = true, Result = 0 },
            first with { Candidate = true }, first with { Candidate = true, Swapped = true, Ticks = 600, Result = null }]);
        LeagueReport.Validate(item, block);
        Assert.Equal(.25, LeagueReport.Delta(block));
        Assert.False(LeagueReport.Stalled(block.Games[3]));
        Assert.True(LeagueReport.Stalled(block.Games[3] with { Ticks = 72000 }));
        Assert.False(LeagueReport.Stalled(block.Games[3] with { Ticks = 72000, LastDamage = 1 }));
        block.Games[3] = first with { Candidate = true, Swapped = true, Result = null };
        Assert.Throws<InvalidDataException>(() => LeagueReport.Validate(item, block));
        block.Games[3] = first;
        Assert.Throws<InvalidDataException>(() => LeagueReport.Validate(item, block));
        Assert.Equal((0d, 0d), LeagueReport.Interval([0, 0, 0]));
        Assert.Equal((-1d, 1d), LeagueReport.Interval([.25]));
    }

    /// <summary>Initial hidden features stay frozen, replay is deterministic and opposite preferences reverse rankings.</summary>
    [Fact]
    public void PreferenceUpdatesUseCachedHiddenFeaturesAndRespectCancellation()
    {
        double[] weights = [1, 0, 0];
        var pair = new Preference([1], [-1], 1);
        var trained = PreferenceFit.Train(weights, 1, [pair], 1, default);
        Assert.Equal(weights[..2], trained[..2]);
        Assert.Equal(0, weights[2]);
        Assert.True(trained[2] > 0);
        Assert.Equal(trained, PreferenceFit.Train(weights, 1, [pair], 1, default));
        Assert.True(PreferenceFit.Train(weights, 1, [pair with { Return = -1 }], 1, default)[2] < 0);
        Assert.Throws<OperationCanceledException>(() => PreferenceFit.Train(weights, 1, [pair], 1, new(true)));
        Assert.Throws<ArgumentException>(() => NeonExperiment.Seconds(new() { ["--seconds"] = "0" }));
    }

    /// <summary>Timeouts and held-out examples are never gradient targets.</summary>
    [Fact]
    public void ValueFittingRefusesUnresolvedOrHeldOutGames()
    {
        var game = new OutcomeGame(0, 12, GameSpriteFaction.Mechanoids, "test", [new float[48]], null);
        Assert.Throws<ArgumentException>(() => ValueTraining.Fit([game], default));
        Assert.Throws<ArgumentException>(() => ValueTraining.Fit([game with { Family = 1, Result = 1 }], default));
    }

    /// <summary>A reversal or unavailable alternative must not become a training label.</summary>
    [Fact]
    public void AmbiguousReturnsAreDiscarded()
    {
        var p = new Position(100, [], 0, 0, 0, 0, 0, 0, 0, null, 0);
        var better = p with { Kills = 2 };
        Assert.Equal(0, DecisionTrials.Preference([p], []));
        Assert.Equal(0, DecisionTrials.Preference([better, p], [p, better]));
        Assert.True(DecisionTrials.Preference([better], [p]) > 0);
        Assert.True(DecisionTrials.Preference([p with { Outcome = 0 }], [better with { Outcome = 1 }]) < 0);
    }
}
