using GameAi.EconomyModel.TrainingApp.Learning;
using GameAi.AiBotNeon.Combat;
using Xunit;
using GameCoreLib.Numerics;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Checks invariants of the bounded offline learning cycle.</summary>
public sealed class NeonCycleTests
{
    /// <summary>Keeps variants together and forbids accidental release cases.</summary>
    [Fact]
    public void ExperienceHasIndependentFamiliesAndUniqueSeeds()
    {
        var cases = ExperienceStore.Schedule(0).Concat(ExperienceStore.Schedule(1)).ToArray();
        Assert.Equal(108, cases.DistinctBy(e => e.Seed).Count());
        Assert.All(cases.GroupBy(e => (e.Kind, e.Faction)), group =>
            Assert.Equal(new[] { 0, 1, 0, 1 }, group.Select(e => e.MapFamily).ToArray()));
        Assert.Throws<ArgumentOutOfRangeException>(() => ExperienceStore.Schedule(-1));
    }

    /// <summary>Hidden outcomes and arbitrary entity identifiers cannot distinguish observations.</summary>
    [Fact]
    public void DeduplicationUsesOnlyObservableInputs()
    {
        var option = new Option(CombatAction.AttackUnit, Guid.NewGuid(), 5, 6, [1]);
        var trial = new Trial(ExperienceStore.Schedule(0)[0], 10, [option], 0, null, [], [], 0);
        var duplicate = trial with { Choices = [option with { Target = Guid.NewGuid() }], Preference = 1 };
        Assert.Equal(ExperienceStore.Key(trial), ExperienceStore.Key(duplicate));
    }

    /// <summary>Missing contact under fog is not confirmed absence. History is local to one match.</summary>
    [Fact]
    public void TrendsAreVisibleAndResetBetweenGames()
    {
        var x = new float[48];
        var first = new Position(0, x, 0, 0, 0, 0, 0, 0, 0, null, 0);
        var history = new VisibleTrends(true);
        var unknown = history.Encode(first);
        Assert.Equal(1, unknown[^2]);
        Assert.Equal(0, unknown[^1]);
        Assert.Equal(1, new VisibleTrends(false).Encode(first)[^1]);
        var next = x.ToArray();
        next[6] = .2f;
        var seen = history.Encode(first with { State = next });
        Assert.Equal(.2f, seen[48]);
        Assert.Equal(0, VisibleTrends.Select(seen, "pressure")[48]);
        Assert.Equal(48, VisibleTrends.Select(seen, "base").Length);
        Assert.True(TrendStudy.Wilson(4, 5)[0] < .5);
    }

    /// <summary>Full fitting changes hidden parameters reproducibly and lowers loss.</summary>
    [Fact]
    public void FullCombatFitUsesBothLayers()
    {
        double[] weights = [.1, 0, .1];
        Preference[] data = [new([1], [-1], 1), new([-1], [1], -1)];
        var a = CombatAdam.Fit(weights, 1, data, data, 51, default);
        var b = CombatAdam.Fit(weights, 1, data, data, 51, default);
        Assert.True(a.Loss < CombatAdam.Loss(weights, 1, data));
        Assert.NotEqual(weights[0], a.Weights[0]);
        Assert.NotEqual(weights[2], a.Weights[2]);
        Assert.Equal(a.Weights, b.Weights);
        Assert.Equal(.125, ExplorationAudit.Probability(25, 20));
        Assert.Equal(0, ExplorationAudit.Probability(0, 0));
    }

    /// <summary>Every training cycle includes the declared opponent mix and all nine matchups.</summary>
    [Fact]
    public void GenerationSeparatesSamplesFromDecisions()
    {
        var cases = LeagueExperience.Schedule(1);
        Assert.Equal(9, cases.Select(c => (c.Own, c.Enemy)).Distinct().Count());
        Assert.Empty(cases.Select(c => c.Seed).Intersect(NeonLeague.Schedule("screen").Select(c => c.Seed)));
        Assert.Equal(4, cases.Count(c => c.Opponent == "argon"));
        Assert.Equal(3, cases.Count(c => c.Opponent == "helium"));
        Assert.NotEmpty(Generation.Reasons(new Selection("fit", 0, 1, 1, 0, 1, 1, "id"), []));
    }

    /// <summary>Paired histories can reverse a route choice but cannot override urgent retreat or persist forever.</summary>
    [Fact]
    public void RepeatedFailuresAndReopeningAffectOnlyCurrentMatch()
    {
        var route = FixedVector2.FromPixels(320, 320);
        var other = FixedVector2.FromPixels(960, 320);
        CombatChoice[] choices = [new(CombatAction.AttackStructure, null, route, new double[38]),
            new(CombatAction.AttackStructure, null, other, new double[38]),
            new(CombatAction.Retreat, null, other, new double[38])];
        double[] scores = [2, 1, 0];
        var memory = new StrategicMemory { Enabled = true };
        memory.Observe(0, 3, 0, 1);
        memory.Observe(100, 6, 3, 1);
        Assert.True(memory.Trend(100) > 0);
        Assert.Equal(.5, memory.Composition(100).Vehicles);
        memory.Record(route, 100, -1, "attack");
        memory.Record(route, 200, -1, "scout");
        var restored = new StrategicMemory();
        restored.RestoreState(memory.SaveState());
        Assert.Equal(1, restored.Reconsider(choices, scores, 0, 210));
        Assert.Equal(2, restored.Reconsider(choices, scores, 2, 210));
        Assert.Equal(0, restored.Reconsider(choices, scores, 0, 3900));
        Assert.Equal(0, new StrategicMemory { Enabled = true }.Route(route, 210));
        restored.Record(route, 220, 1, "raid");
        Assert.Equal(0, restored.Reconsider(choices, scores, 0, 221));
        restored.Observe(300, 2, 0, 0);
        Assert.True(restored.Trend(300) < 0);
    }

    /// <summary>Boarding, a completed raid or unused production alone cannot justify a positive return.</summary>
    [Fact]
    public void MissionCreditRequiresDeliveredEffects()
    {
        var baseline = new MissionResult(500, 100, 0, 1000, 1, 0, 0, 0, 0, null, 2);
        var board = baseline with { Delivered = 6, Raids = 1 };
        Assert.Equal(0, SpecialistStudy.Credit("exploration", board, baseline));
        var unrelated = board with { Damage = 400 };
        Assert.Equal(0, SpecialistStudy.Credit("composition", unrelated, baseline));
        Assert.Equal(0, SpecialistStudy.Credit("economy", unrelated, baseline));
        Assert.True(SpecialistStudy.Credit("composition", unrelated with { DeployedDamage = 200 }, baseline) > 0);
        Assert.True(SpecialistStudy.Credit("economy", board with { Income = 400 }, baseline) > 0);
        Assert.True(SpecialistStudy.Credit("economy", board with { Losses = 3 }, baseline) < 0);
    }

    /// <summary>Missing tactical evidence or losing a previously successful exercise blocks advancement.</summary>
    [Fact]
    public void TacticalGatePreservesReferenceSuccesses()
    {
        string path = Directory.CreateTempSubdirectory("neon-gate-").FullName;
        try
        {
            Assert.True(Generation.CriticalRegression(path));
            for (int i = 0; i < 16; i++)
            {
                var result = new { Passed = i != 0, AiFailures = Array.Empty<string>(), RejectedCommands = 0 };
                ExperienceStore.Save(Path.Combine(path, $"reference-{i}.json"), result);
                ExperienceStore.Save(Path.Combine(path, $"candidate-{i}.json"), result);
            }
            Assert.False(Generation.CriticalRegression(path));
            ExperienceStore.Save(Path.Combine(path, "candidate-5.json"),
                new { Passed = false, AiFailures = Array.Empty<string>(), RejectedCommands = 0 });
            Assert.True(Generation.CriticalRegression(path));
        }
        finally
        {
            Directory.Delete(path, true);
        }
    }
}
