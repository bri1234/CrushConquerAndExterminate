using GameAi.AiBotNeon.Models;
using GameAi.AiBotNeon.Strategy;
using GameAi.EconomyModel.TrainingApp;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Checks the opt-in larger checkpoints against the unchanged deployed bundle.</summary>
public sealed class NeonWideModelsTests
{
    private static readonly string DirectoryPath = Path.Combine(AppContext.BaseDirectory, "NeonWide");

    /// <summary>All six policies must preserve the baseline scores before the first training update.</summary>
    [Fact]
    public void ExpandedPoliciesKeepTheirInitialScores()
    {
        var source = NeonModelBundle.LoadEmbedded();
        var wide = NeonModelBundle.Load(Path.Combine(DirectoryPath, "bundle.json"));
        wide.ValidateComplete();
        Assert.NotEqual(source.Id, wide.Id);
        Assert.Equal(128, wide.EconomyModel.HiddenUnits);
        Assert.Equal(128, wide.StrategyModel.HiddenUnits);
        Assert.Equal(96, wide.CombatModel!.HiddenUnits);
        Assert.Equal(128, wide.CompositionModel!.HiddenUnits);
        Assert.Equal(64, wide.ExplorationModel!.HiddenUnits);
        Assert.Equal(64, wide.PlacementModel!.HiddenUnits);

        var random = new Random(738);
        for (int sample = 0; sample < 100; sample++)
        {
            double[] vector = Enumerable.Range(0, 74).Select(_ => random.NextDouble() * 2 - 1).ToArray();
            Assert.Equal(source.EconomyModel.Score(vector[..69]), wide.EconomyModel.Score(vector[..69]));
            Assert.Equal(source.StrategyModel.Score(vector[..72]), wide.StrategyModel.Score(vector[..72]));
            Assert.Equal(source.CombatModel!.Score(vector[..38]), wide.CombatModel.Score(vector[..38]));
            Assert.Equal(source.CompositionModel!.Score(vector), wide.CompositionModel.Score(vector));
            Assert.Equal(source.ExplorationModel!.Score(vector[..20]), wide.ExplorationModel.Score(vector[..20]));
            Assert.Equal(source.PlacementModel!.Score(vector[..16]), wide.PlacementModel.Score(vector[..16]));
        }
    }

    /// <summary>The generator reproduces the pinned files and refuses to replace an experiment.</summary>
    [Fact]
    public void RegenerationIsDeterministicAndProtectsExistingExperiments()
    {
        var folder = Directory.CreateTempSubdirectory("neon-wide-");
        try
        {
            NeonWideModels.Create(folder.FullName);
            Assert.Throws<IOException>(() => NeonWideModels.Create(folder.FullName));
            var files = folder.GetFiles("*.json");
            Assert.Equal(8, files.Length);
            foreach (var file in files)
            {
                var reference = File.ReadAllBytes(Path.Combine(DirectoryPath, file.Name));
                Assert.Equal(NeonModelBundle.ComputeHash(reference), NeonModelBundle.ComputeHash(File.ReadAllBytes(file.FullName)));
            }
        }
        finally { folder.Delete(recursive: true); }
    }

    /// <summary>Illustrative opposing labels exercise gradient updates, checkpoint persistence and isolation.</summary>
    [Fact]
    public void ValueModelStartsNeutralAndLearnsSeparateObservations()
    {
        var network = NeonValueNetwork.Load(Path.Combine(DirectoryPath, "value-initial.json"));
        var first = new float[StrategyFeatureEncoder.Count];
        var second = new float[StrategyFeatureEncoder.Count];
        first[0] = 1;
        second[1] = 1;
        Assert.Equal(0.5, network.Predict(first));
        Assert.Equal(0.5, network.Predict(second));
        for (int i = 0; i < 30; i++)
        {
            network.Train(first, 1, 0.05);
            network.Train(second, 0, 0.05);
        }
        Assert.True(network.Predict(first) > 0.8);
        Assert.True(network.Predict(second) < 0.2);
        Assert.Throws<ArgumentException>(() => network.Predict(new float[1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => network.Train(first, double.NaN, 0.1));

        string file = Path.GetTempFileName();
        try
        {
            network.Save(file);
            var restored = NeonValueNetwork.Load(file);
            Assert.Equal(network.Predict(first), restored.Predict(first));
            restored.Train(first, 0, 0.05);
            Assert.True(restored.Predict(first) < network.Predict(first));
        }
        finally { File.Delete(file); }
    }
}
