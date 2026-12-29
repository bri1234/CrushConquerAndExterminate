using GameAi.AiBotNeon.Combat;
using GameAi.EconomyModel.TrainingApp.Learning;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Protects the separation between training, validation and known failure cases.</summary>
public sealed class NeonEncounterTests
{
    /// <summary>A complete round includes independent distances and every faction matchup against every opponent.</summary>
    [Fact]
    public void SchedulePreservesCoverageAndPartitions()
    {
        var cases = Enumerable.Range(0, 180).Select(EncounterLab.Schedule).ToArray();
        Assert.Equal(90, cases.Count(e => e.Match.Own == GameSpriteFaction.Remnants));
        Assert.Equal(180, cases.DistinctBy(e => e.Match.Seed).Count());
        Assert.All(cases.GroupBy(e => e.Distance), group => Assert.Single(group.Select(e => e.Match.Family).Distinct()));
        Assert.All(cases.GroupBy(e => e.Match.Family), group =>
            Assert.Equal(27, group.DistinctBy(e => (e.Match.Own, e.Match.Enemy, e.Match.Opponent)).Count()));
        Assert.Empty(cases.Select(e => e.Match.Seed).Intersect(NeonLeague.Schedule("screen").Select(c => c.Seed)));
        Assert.Equal(cases[97], EncounterLab.Schedule(97));
    }

    /// <summary>Ignores reversals, small effects and timeouts with equal material. Completed outcomes have priority.</summary>
    [Fact]
    public void ReturnNeedsConsistentEvidence()
    {
        var p = new Position(80, [], 0, 0, 0, 0, 0, 500, 500, null, 0);
        var up = p with { OwnHealth = 660 };
        Assert.Equal(0, EncounterLab.Return([p, up], [up, p]));
        Assert.Equal(0, EncounterLab.Return([p], [p with { Outcome = 0 }]));
        Assert.Equal(0, EncounterLab.Return([p], [p with { OwnHealth = 499 }]));
        Assert.True(EncounterLab.Return([up, up], [p, p]) > 0);
        Assert.Equal(-1, EncounterLab.Return([up with { Outcome = 0 }], [p with { Outcome = 1 }]));
    }

    /// <summary>Emergency defense is excluded and counterpart order cannot create another training example.</summary>
    [Fact]
    public void SamplingRespectsUrgencyAndDeduplicatesReversedPairs()
    {
        var first = new Option(CombatAction.AttackUnit, Guid.NewGuid(), 0, 0, new double[38]);
        var second = new Option(CombatAction.Move, null, 1, 1, new double[38]);
        second.Features[0] = 1;
        var t = new Trial(ExperienceStore.Schedule(0)[0], 0, [first, second], 0, 1, [], [], 0);
        Assert.Equal(EncounterStore.Key(t), EncounterStore.Key(t with { Selected = 1, Alternative = 0 }));
        Assert.Equal(new[] { 1 }, EncounterLab.Alternatives(t.Choices, 0, [2, 1], 42));
        first.Features[CombatFeatures.ThreatensHome] = 1;
        Assert.Empty(EncounterLab.Alternatives(t.Choices, 0, [2, 1], 42));
        Assert.Empty(EncounterLab.Alternatives([second with { Action = CombatAction.Defend }, first], 0, [2, 1], 42));
    }

    /// <summary>The post-selection comparison has separate seeds, covering every real matchup exactly once.</summary>
    [Fact]
    public void FreshRoundIsBalancedAndSeparate()
    {
        var cases = EncounterStudy.Fresh();
        Assert.Equal(27, cases.Length);
        Assert.Equal(27, cases.DistinctBy(c => c.Seed).Count());
        Assert.Empty(cases.Select(c => c.Seed).Intersect(NeonLeague.Schedule("screen").Select(c => c.Seed)));
        Assert.All(cases, c => Assert.InRange(c.Seed, 7100000, 7100026));
        Assert.Equal(new[] { "argon", "helium", "previous" }, cases.Select(c => c.Opponent).Distinct().Order());
        Assert.All(cases.GroupBy(c => c.Opponent), group =>
            Assert.Equal(9, group.DistinctBy(c => (c.Own, c.Enemy)).Count()));
    }

    /// <summary>Changes to the teacher or a simulation dependency invalidate a cached corpus before fitting.</summary>
    [Fact]
    public void ImportRequiresMatchingActorAndSimulation()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var builds = new Dictionary<string, string> { ["HeadlessMatch"] = "engine" };
            ExperienceStore.Save(Path.Combine(dir.FullName, "encounters.json"), new EncounterStore.Identity("actor", builds));
            Assert.Throws<InvalidDataException>(() => EncounterStudy.Import(dir.FullName, "other", builds));
            var changed = new Dictionary<string, string> { ["HeadlessMatch"] = "new" };
            var error = Assert.Throws<InvalidDataException>(() => EncounterStudy.Import(dir.FullName, "actor", changed));
            Assert.Contains("changed", error.Message);
            var empty = Assert.Throws<InvalidDataException>(() => EncounterStudy.Import(dir.FullName, "actor", builds));
            Assert.Contains("No measured comparisons", empty.Message);
        }
        finally
        {
            dir.Delete(true);
        }
    }
}
