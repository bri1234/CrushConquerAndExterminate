using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Learning;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Verifies observable-only updates and the independent match schedules.</summary>
public sealed class NeonOutcomeTests
{
    /// <summary>A zero update must reproduce every embedded score even after widening.</summary>
    [Fact]
    public void EmptyAdjustmentPreservesScoring()
    {
        var original = NeonModelBundle.LoadEmbedded().CombatModel!;
        var before = original.CopyWeights();
        var model = OutcomeStudy.Adapt(original, new(0, 0, 0, 0, 0));
        Assert.Equal(96, model.HiddenUnits);
        var random = new Random(42);
        for (int i = 0; i < 50; i++)
        {
            var x = Enumerable.Range(0, original.InputCount).Select(_ => random.NextDouble()).ToArray();
            Assert.Equal(original.Score(x), model.Score(x));
        }
        Assert.Equal(before, original.CopyWeights());
    }

    /// <summary>Every faction meets each opponent on both sides of full maps outside the release pools.</summary>
    [Fact]
    public void RoundsAreBalancedAndDisjoint()
    {
        var field = FieldStudy.Schedule();
        Assert.Equal(9, field.DistinctBy(c => (c.Own, c.Enemy)).Count());
        Assert.Equal(9, field.DistinctBy(c => (c.Own, c.Opponent)).Count());
        Assert.All(field, c => Assert.False(c.Micro));
        var all = field.Concat(OutcomeStudy.Round(0)).Concat(OutcomeStudy.Round(1)).ToArray();
        Assert.Equal(63, all.DistinctBy(c => c.Seed).Count());
        Assert.All(all.Where(c => c.Micro).GroupBy(c => c.Opponent), group =>
            Assert.Equal(9, group.DistinctBy(c => (c.Own, c.Enemy)).Count()));
        foreach (string mode in new[] { "fixed", "final", "screen" })
            Assert.Empty(all.Select(c => c.Seed).Intersect(NeonLeague.Schedule(mode).Select(c => c.Seed)));
    }
}
