using GameAi.AiBotNeon.Combat;
using GameAi.EconomyModel.TrainingApp.Learning;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Protects the separation of conditional choices and the training split.</summary>
public sealed class NeonSequenceTests
{
    /// <summary>The best continuation can reverse a preference derived from a single action.</summary>
    [Fact]
    public void OpeningUsesBestMeasuredContinuationOnEachSide()
    {
        var setup = SequenceLab.Schedule(0);
        var a = new Option(CombatAction.Move, null, 0, 0, new double[38]);
        var b = new Option(CombatAction.Retreat, null, 0, 0, new double[38]);
        b.Features[1] = 1;
        var root = new SequenceChoice(0, "root", a, b);
        var left = new Continuations(root with { Tick = 40 }, Positions(700), Positions(500));
        var right = new Continuations(root with { Tick = 80 }, Positions(500), Positions(950));
        var tree = new SequenceTree(setup, root, left, right);
        var rows = SequenceLab.Pairs(tree).ToArray();
        Assert.Equal(3, rows.Length);
        Assert.True(rows[0].Return > 0);
        Assert.True(rows[1].Return < 0);
        Assert.True(Assert.Single(rows, r => r.Opening).Return < 0);
        Assert.All(rows, row => Assert.Equal(setup, row.Setup));
        Assert.Empty(SequenceLab.Pairs(new(setup, null, null, null)));
        Assert.Throws<InvalidDataException>(() => SequenceLab.Pairs(tree with { Right = null }).ToArray());
        var early = right with { Choice = root };
        Assert.Throws<InvalidDataException>(() => SequenceLab.Pairs(tree with { Right = early }).ToArray());

        /// <summary>Two observations with a persistent material difference.</summary>
        static Position[] Positions(int own)
        {
            var p = new Position(200, [], 0, 0, 0, 0, 0, own, 500, null, 0);
            return [p, p with { Tick = 400 }];
        }
    }

    /// <summary>Every matchup has held-out distances and seeds disjoint from the earlier collections.</summary>
    [Fact]
    public void ParentsHaveSeparateSeedsAndPartitions()
    {
        var cases = Enumerable.Range(0, 180).Select(SequenceLab.Schedule).ToArray();
        Assert.Equal(180, cases.DistinctBy(c => c.Match.Seed).Count());
        Assert.All(cases, e => Assert.InRange(e.Match.Seed, 7200000, 7299999));
        Assert.All(cases.GroupBy(c => c.Distance), g => Assert.Single(g.Select(c => c.Match.Family).Distinct()));
        Assert.All(cases.GroupBy(c => c.Match.Family), g =>
            Assert.Equal(27, g.DistinctBy(c => (c.Match.Own, c.Match.Enemy, c.Match.Opponent)).Count()));
    }

    /// <summary>Restores competing margins without erasing unrelated learning or modifying either input.</summary>
    [Fact]
    public void RehearsalProjectsOnlyTheOutputLayer()
    {
        double[] start = [9, 8, 2, 1, 0];
        double[] learned = [9, 8, -3, 5, 6];
        RankingFloor[] floors = [new([1, 0, 0], .5), new([1, -1, 0], .25)];
        var result = TacticalRetention.Protect(learned, start, floors, CancellationToken.None);
        Assert.All(floors, f => Assert.True(TacticalRetention.Margin(result, f) >= f.Minimum - 1e-8));
        Assert.Equal(learned[..2], result[..2]);
        Assert.Equal(6, result[^1], 6);
        Assert.Equal(-3, learned[2]);
        Assert.Equal(2, start[2]);
        Assert.Equal(start, TacticalRetention.Protect(start, start, floors, CancellationToken.None));
        Assert.Throws<InvalidDataException>(() => TacticalRetention.Protect(learned, start, [], CancellationToken.None));
        Assert.Throws<OperationCanceledException>(() => TacticalRetention.Protect(learned, start, floors, new CancellationToken(true)));
    }

    /// <summary>The independent round covers every faction matchup against each real opponent.</summary>
    [Fact]
    public void SequenceScreenIsDisjointAndBalanced()
    {
        var cases = SequenceStudy.NewCases();
        Assert.Equal(27, cases.DistinctBy(c => c.Seed).Count());
        Assert.Empty(cases.Select(c => c.Seed).Intersect(EncounterStudy.Fresh().Select(c => c.Seed)));
        Assert.All(cases.GroupBy(c => c.Opponent), group =>
            Assert.Equal(9, group.DistinctBy(c => (c.Own, c.Enemy)).Count()));
        Assert.All(cases.GroupBy(c => c.Enemy), group =>
            Assert.All(group.GroupBy(c => c.Tech), tech => Assert.Equal(3, tech.Count())));
    }

    /// <summary>Only positive demonstrated margins create constraints and rehearsal keeps the encoder fixed.</summary>
    [Fact]
    public void RehearsalUsesObservedPositiveMarginsAndIsDeterministic()
    {
        double[] start = [1, 0, 2];
        var good = new Preference([1], [-1], 1);
        var opposite = new Preference([-1], [1], 1);
        var floors = TacticalRetention.Floors(start, 1, [good, opposite, new([0], [0], 1)]);
        var floor = Assert.Single(floors);
        Assert.Equal(.05 * 4 * Math.Tanh(1), floor.Minimum, 10);
        var control = PreferenceFit.Train(start, 1, [opposite], 7, CancellationToken.None);
        Assert.True(TacticalRetention.Margin(control, floor) < 0);
        var protectedModel = Fit();
        Assert.Equal(protectedModel, Fit());
        Assert.Equal(start[..2], protectedModel[..2]);
        Assert.True(TacticalRetention.Margin(protectedModel, floor) >= floor.Minimum - 1e-8);

        /// <summary>Uses the same update hook as the sequence training command.</summary>
        double[] Fit() => PreferenceFit.Train(start, 1, [opposite], 7, CancellationToken.None,
            weights => TacticalRetention.Rehearse(weights, floors));
    }
}
