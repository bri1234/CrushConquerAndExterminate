using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Checks real tanker income, game-rule admission and reproducible isolated headless learning.</summary>
[Collection("Headless economy")]
public sealed class HeadlessEconomyTests
{
    private static readonly EconomyHeadlessPlayerAiFactory Factory = RegisterFactory();

    /// <summary>Registers once before any tests create or parallelize matches.</summary>
    private static EconomyHeadlessPlayerAiFactory RegisterFactory()
    {
        var factory = new EconomyHeadlessPlayerAiFactory();
        PlayerAiCatalog.Register(factory);
        return factory;
    }

    /// <summary>Every faction earns authoritative income after actual deployment and tanker movement.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void RealEconomiesEarnIncome(GameSpriteFaction faction)
    {
        var definitions = GameEconomyDefinitions.Capture(faction);
        var episode = new EconomyHeadlessEpisode("real-income", faction, 19, 5000, 30, MaximumTicks: 9000);
        var samples = new List<EconomyImitationSample>();
        var result = new EconomyHeadlessEvaluator(Factory).Evaluate(episode, definitions, demonstrations: samples);
        Assert.Equal(9000, result.Ticks);
        Assert.Equal(0, result.AiFailures);
        Assert.Equal(0, result.Evaluation.Rejections);
        Assert.True(result.Evaluation.Income > 0);
        Assert.True(result.Extractors > 0);
        Assert.True(result.Tankers > 0);
        Assert.True(result.Buildings >= 3);
        Assert.True(result.Evaluation.Fulfillment > 2.0 / 30);
        Assert.NotEmpty(samples);
    }

    /// <summary>Parallel independent matches preserve final state and reference outcomes across repeated runs.</summary>
    [Fact]
    public void ParallelMatchesAreDeterministic()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var episode = new EconomyHeadlessEpisode("parallel", GameSpriteFaction.Remnants, 21, 5000, 30,
            MaximumTicks: 1600, Obstacles: true, ReverseStart: true, StartingForce: HeadlessStartingForce.Standard);
        var evaluator = new EconomyHeadlessEvaluator(Factory);
        var first = evaluator.Evaluate(episode, definitions);
        Assert.True(first.Buildings >= 2);
        var parallel = new EconomyHeadlessEvaluation[2];
        Parallel.For(0, 2, index => parallel[index] = evaluator.Evaluate(episode, definitions));
        Assert.All(parallel, result =>
        {
            Assert.Equal(first.StateHash, result.StateHash);
            Assert.Equal(first.LevelHash, result.LevelHash);
            Assert.Equal(first.Evaluation, result.Evaluation);
        });
    }

    /// <summary>A zero-weight neural network waits and therefore cannot secretly obtain the reference's built economy.</summary>
    [Fact]
    public void HeadlessInferenceUsesNetworkWeights()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var episode = new EconomyHeadlessEpisode("zero", GameSpriteFaction.Remnants, 22, 5000, 30, MaximumTicks: 1600);
        var model = new NeuralEconomyModel(294, new double[294 * (EconomyFeatureEncoder.Count + 2)], 1);
        var result = new EconomyHeadlessEvaluator(Factory).Evaluate(episode, definitions, model);
        Assert.Equal(0, result.Evaluation.Actions);
        Assert.Equal(0, result.Evaluation.Income);
        Assert.Equal(0, result.Extractors);
        Assert.Equal(0, result.Evaluation.Rejections);
        Assert.Equal(1, result.Buildings);
    }

    /// <summary>Demonstration learning and game-based mutation retain deterministic selection across worker counts.</summary>
    [Fact]
    public void HeadlessTrainingIsDeterministicAcrossWorkers()
    {
        var definitions = new Dictionary<GameSpriteFaction, EconomyDefinitions> { [GameSpriteFaction.Remnants] = GameEconomyDefinitions.Capture() };
        var episodes = new[] { new EconomyHeadlessEpisode("fit", GameSpriteFaction.Remnants, 23, 5000, 30, MaximumTicks: 800) };
        var trainer = new EconomyHeadlessTrainer(new(Factory));
        var settings = new EconomyNetworkTrainingSettings { HiddenUnits = 4, Epochs = 2, Generations = 1, Population = 2, Workers = 1 };
        var first = trainer.Train(episodes, definitions, settings);
        var second = trainer.Train(episodes, definitions, settings with { Workers = 2 });
        Assert.True(first.Samples > 0);
        Assert.True(first.FinalLoss < first.InitialLoss);
        Assert.Equal(first.Model.CopyWeights(), second.Model.CopyWeights());
        Assert.Equal(first.TrainingFitness, second.TrainingFitness);
        var fitness = first.Progress.Where(update => update.Phase == "episode-fitness").Select(update => update.Value).ToArray();
        Assert.True(fitness[1] >= fitness[0]);
    }
}
