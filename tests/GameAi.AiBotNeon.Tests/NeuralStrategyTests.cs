using System.Text;
using System.Text.Json;
using GameAi.AiBotNeon.Strategy;
using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameCoreLib.SpriteFiles;
using Xunit;
using static GameAi.AiBotNeon.Tests.StrategyTestState;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Verifies strategy features, strict model storage and learned ranking behind the bounded controller.</summary>
public sealed class NeuralStrategyTests
{
    /// <summary>All faction packages yield finite normalized inputs with distinct package indicators.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void CandidateFeaturesAreBoundedAndDistinct(GameSpriteFaction faction)
    {
        var definitions = GameEconomyDefinitions.Capture(faction);
        var observation = Create(definitions, income: 20, resources: 12000, army: 32) with
        {
            RecentUnitLosses = 3,
            MissingEstablishedBuildings = [definitions.Roles[BuildOrderRoles.PowerStation]],
        };
        var candidates = StrategyCandidates.Create(observation, definitions);
        Assert.Equal(7, candidates.Count);
        foreach (var candidate in candidates)
        {
            double[] features = StrategyCandidateEncoder.Encode(observation, definitions, candidate);
            Assert.Equal(72, features.Length);
            Assert.All(features, value => Assert.True(double.IsFinite(value) && value is >= -1 and <= 1));
            Assert.Equal(1, features[48 + (int)candidate.Kind]);
            Assert.Equal(1, features.Skip(48).Take(7).Sum());
        }
    }

    /// <summary>Loaded weights retain inference, stream ownership and isolation from mutable callers.</summary>
    [Fact]
    public void ModelRoundTripIsStrictAndImmutable()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var weights = PreferredWeights(StrategyKind.Growth);
        var model = new NeuralStrategyModel(1, weights, 7);
        double[] features = StrategyCandidateEncoder.Encode(Create(definitions), definitions,
            StrategyCandidates.Create(Create(definitions), definitions).Single(plan => plan.Kind == StrategyKind.Growth));
        double expected = model.Score(features);
        Array.Clear(weights);
        Array.Clear(model.CopyWeights());
        Assert.Equal(expected, model.Score(features));
        Assert.Equal(74, model.ParameterCount);
        string path = Path.GetTempFileName();
        try
        {
            model.Save(path);
            using var stream = new MemoryStream(File.ReadAllBytes(path));
            var loaded = NeuralStrategyModel.Load(stream);
            Assert.True(stream.CanRead);
            Assert.Equal(expected, loaded.Score(features));
            Assert.Equal(model.CopyWeights(), loaded.CopyWeights());
            string json = File.ReadAllText(path);
            foreach (string schema in new[] { NeuralStrategyModel.Schema, StrategyFeatureEncoder.Schema, StrategyCandidateEncoder.Schema, StrategyCandidates.Schema })
            {
                using var invalid = new MemoryStream(Encoding.UTF8.GetBytes(json.Replace(schema, "incompatible")));
                Assert.Throws<InvalidDataException>(() => NeuralStrategyModel.Load(invalid));
            }
            using var unknown = new MemoryStream(Encoding.UTF8.GetBytes(json.Insert(1, "\"Unknown\":0,")));
            Assert.Throws<JsonException>(() => NeuralStrategyModel.Load(unknown));
        }
        finally
        {
            File.Delete(path);
        }
        Assert.Throws<ArgumentException>(() => model.Score(new double[71]));
        features[0] = double.NaN;
        Assert.Throws<ArgumentException>(() => model.Score(features));
    }

    /// <summary>Neural preference affects feasible selection while unavailable technology remains excluded.</summary>
    [Fact]
    public void NeuralRankingSelectsOnlyValidPackages()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var observation = Create(definitions, income: 20, resources: 12000, army: 32);
        var policy = new NeuralStrategyPolicy(new(1, PreferredWeights(StrategyKind.Technology), 1));
        Assert.Equal(StrategyKind.Technology, new StrategyController(policy).Decide(observation, definitions).Kind);
        Assert.NotEqual(StrategyKind.Technology, new StrategyController(policy).Decide(observation with { MaximumTechnologyLevel = 0 }, definitions).Kind);
        var growthPolicy = new NeuralStrategyPolicy(new(1, PreferredWeights(StrategyKind.Growth), 1));
        var plan = new StrategyController(growthPolicy).Decide(observation, definitions);
        Assert.Equal(StrategyKind.Growth, plan.Kind);
        double score = growthPolicy.Score(observation, definitions, plan);
        Parallel.For(0, 100, _ => Assert.Equal(score, growthPolicy.Score(observation, definitions, plan)));
    }

    /// <summary>Invalid parameter dimensions and nonfinite or excessive values never reach inference.</summary>
    [Fact]
    public void InvalidModelParametersAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new NeuralStrategyModel(0, [], 1));
        Assert.Throws<ArgumentException>(() => new NeuralStrategyModel(1, new double[73], 1));
        foreach (double invalid in new[] { double.NaN, double.PositiveInfinity, 101.0 })
        {
            var weights = new double[74];
            weights[0] = invalid;
            Assert.Throws<ArgumentException>(() => new NeuralStrategyModel(1, weights, 1));
        }
    }

    /// <summary>Actual reference selections across different economic states can be learned reproducibly.</summary>
    [Fact]
    public void ImitationLearnsTeacherRankingsReproducibly()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var teacher = new ReferenceStrategyPolicy();
        var samples = new List<RankingImitationSample>();
        foreach (int army in new[] { 2, 12, 32 })
        {
            foreach (double income in new[] { 3.0, 20.0 })
            {
                var observation = Create(definitions, income, army: army);
                var candidates = StrategyCandidates.Create(observation, definitions);
                int target = Enumerable.Range(0, candidates.Count).MaxBy(index => teacher.Score(observation, definitions, candidates[index]));
                samples.Add(new(candidates.Select(plan => StrategyCandidateEncoder.Encode(observation, definitions, plan)), target));
            }
        }
        var settings = new EconomyNetworkTrainingSettings { HiddenUnits = 16, Epochs = 200, LearningRate = 0.1, Generations = 0 };
        var first = RankingImitationTrainer.Train(samples, 72, settings);
        var second = RankingImitationTrainer.Train(samples, 72, settings);
        Assert.Equal(first.Weights, second.Weights);
        Assert.True(first.FinalLoss < first.InitialLoss * 0.5, $"Loss changed from {first.InitialLoss} to {first.FinalLoss}.");
        var model = new NeuralStrategyModel(settings.HiddenUnits, first.Weights, settings.Seed);
        int correct = samples.Count(sample => Enumerable.Range(0, sample.CandidateCount).MaxBy(index => model.Score(sample.CopyFeatures()[index])) == sample.Target);
        Assert.True(correct >= samples.Count - 1, $"Only {correct} teacher choices were learned.");
    }

    /// <summary>Builds one hidden unit responding only to a proposed package kind.</summary>
    private static double[] PreferredWeights(StrategyKind kind)
    {
        var weights = new double[74];
        weights[48 + (int)kind] = 2;
        weights[73] = 2;
        return weights;
    }
}
