using GameAi.AiBotNeon.Placement;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Verifies online preferences, bounded exploration, context separation and deterministic persistence.</summary>
public sealed class RallyLearningTests
{
    /// <summary>Repeated bad outcomes change a close neural ranking while a disabled player retains the baseline.</summary>
    [Fact]
    public void ExperienceChangesSelectionWithoutChangingTheBaseline()
    {
        var learning = new RallyLearning();
        PlacementChoice[] choices = [Site(0), Site(1)];
        double[] baseline = [0.1, 0];
        Assert.Equal(0, learning.Select(choices, baseline, 0));
        for (int attempt = 0; attempt < 8; attempt++) learning.RecordOutcome(choices[0], 42, 0, -1);
        var scores = choices.Select((choice, index) => baseline[index] + learning.Correction(choice, 42, 0)).ToArray();
        Assert.Equal(1, learning.Select(choices, scores, 0));
        Assert.InRange(learning.Correction(choices[0], 42, 0), -RallyLearning.MaximumCorrection, 0);

        learning.Enabled = false;
        Assert.Equal(0, learning.Correction(choices[0], 42, 0));
        Assert.Equal(0, learning.Select(choices, baseline, 600));
        Assert.Equal(0, new RallyLearning().Correction(choices[0], 42, 0));
        Assert.Equal(new double[] { 0.1, 0 }, baseline);
    }

    /// <summary>Threatened and congested experiences cannot contaminate a quiet site or another unit type.</summary>
    [Fact]
    public void ContextAndAgeLimitOldExperience()
    {
        var learning = new RallyLearning();
        var quiet = Site(0);
        var threatened = Site(0, exposure: 0.2);
        var congested = Site(0, congestion: 0.5);
        learning.RecordOutcome(threatened, 42, 0, -1);
        Assert.Equal(0, learning.Correction(quiet, 42, 0));
        Assert.Equal(0, learning.Correction(congested, 42, 0));
        Assert.Equal(0, learning.Correction(threatened, 43, 0));
        Assert.Equal(learning.Correction(threatened, 42, 0) / 2,
            learning.Correction(threatened, 42, RallyLearning.DecayTicks), 12);
        Assert.Throws<ArgumentOutOfRangeException>(() => learning.RecordOutcome(quiet, 42, 0, double.NaN));
    }

    /// <summary>Exploration remains periodic, close to the winning score and reproducible after save/load.</summary>
    [Fact]
    public void ExplorationIsBoundedAndSurvivesSave()
    {
        PlacementChoice[] choices = [Site(0), Site(1), Site(2, exposure: 0.5), Site(3)];
        double[] scores = [1, 0.95, 0.99, -1];
        var learning = new RallyLearning();
        Assert.Equal(0, learning.Select(choices, scores, 599));
        Assert.Equal(1, learning.Select(choices, scores, 600));
        Assert.Equal(0, learning.Select(choices, scores, 601));
        learning.RecordOutcome(choices[0], 42, 601, 1);
        var restored = new RallyLearning();
        restored.RestoreState(learning.SaveState());
        Assert.Equal(learning.SaveState().GetRawText(), restored.SaveState().GetRawText());
        Assert.Equal(learning.Select(choices, scores, 1200), restored.Select(choices, scores, 1200));
        Assert.Equal(learning.Correction(choices[0], 42, 1200), restored.Correction(choices[0], 42, 1200));

        choices[0] = choices[0] with { Anchor = null };
        Assert.Equal(0, learning.Select(choices, scores, 1800));
    }

    /// <summary>A bounded memory evicts old contexts and remains bounded after long matches.</summary>
    [Fact]
    public void MemoryIsBounded()
    {
        var learning = new RallyLearning();
        for (int index = 0; index < 200; index++) learning.RecordOutcome(Site(index), 42, index, 1);
        Assert.Equal(128, learning.SaveState().GetProperty("Experience").GetArrayLength());
        Assert.Equal(0, learning.Correction(Site(0), 42, 200));
        Assert.True(learning.Correction(Site(199), 42, 200) > 0);

        var restored = new RallyLearning();
        restored.RestoreState(learning.SaveState());
        for (int index = 200; index < 220; index++)
        {
            learning.RecordOutcome(Site(index), 42, 200, -1);
            restored.RecordOutcome(Site(index), 42, 200, -1);
        }
        Assert.Equal(learning.SaveState().GetRawText(), restored.SaveState().GetRawText());
    }

    /// <summary>Creates a detached candidate with controlled observable conditions.</summary>
    private static PlacementChoice Site(int x, double exposure = 0, double congestion = 0)
    {
        var features = new double[NeuralPlacementModel.FeatureCount];
        features[(int)PlacementKind.Rally] = 1;
        features[PlacementFeatures.Exposure] = exposure;
        features[PlacementFeatures.Congestion] = congestion;
        return new(PlacementKind.Rally, new Point(x, 20), features);
    }
}
