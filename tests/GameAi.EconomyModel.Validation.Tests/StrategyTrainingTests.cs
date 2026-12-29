using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Managers.Demand;
using GameAi.AiBotNeon.Strategy;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.TrainingApp.Strategy;
using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Exercises live strategy learning, fixed external assessment and independent checkpoint selection.</summary>
[Collection("Headless economy")]
public sealed class StrategyTrainingTests
{
    private static readonly EconomyHeadlessPlayerAiFactory Factory = RegisterFactory();

    /// <summary>Registers an isolated strategy host before concurrent training evaluations.</summary>
    private static EconomyHeadlessPlayerAiFactory RegisterFactory()
    {
        var factory = new EconomyHeadlessPlayerAiFactory(id: "neon-strategy-tests");
        PlayerAiCatalog.Register(factory);
        return factory;
    }

    /// <summary>Changing assessment goals cannot change the bot's decisions or teach it future scripted demand.</summary>
    [Fact]
    public void ExternalObjectivesAreNotPublishedToStrategy()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var economy = FrozenEconomy();
        var episode = Episode("external", 151);
        StrategyHeadlessPlayerAi? captured = null;
        var first = new EconomyHeadlessEvaluator(Factory).Evaluate(episode, definitions, playerFactory: setup =>
            captured = new(setup, definitions, episode.DecisionIntervalTicks, economy, null, null));
        var demand = captured!.Commander.Managers.OfType<DemandManager>().Single();
        Assert.False(demand.HasExternalDemand);
        Assert.DoesNotContain(demand.Demand.Goals.OfType<EconomyUnitGoal>(), goal => goal.Count == 99);
        var evaluator = new StrategyHeadlessEvaluator(Factory, economy);
        var second = evaluator.Evaluate(episode with { DemandPhases = [new(0, [new("InfantryType1", 99)], new(2, 3, 1, 2, 40))] }, definitions);
        Assert.Equal(first.StateHash, second.StateHash);
        Assert.Equal(first.Evaluation.Actions, second.Evaluation.Actions);
        Assert.NotEqual(first.Evaluation.Fitness, second.Evaluation.Fitness);
        Assert.Equal(0, first.AiFailures);
    }

    /// <summary>Mutation and held-out selection retain exact weights across worker counts and model reloads.</summary>
    [Fact]
    public void StrategyTrainingAndReloadAreDeterministic()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var catalogs = new Dictionary<GameSpriteFaction, EconomyDefinitions> { [GameSpriteFaction.Remnants] = definitions };
        var training = new[] { Episode("fit", 152) };
        var validation = new[] { Episode("validation", 153) with { MapFamily = 1 } };
        var evaluator = new StrategyHeadlessEvaluator(Factory, FrozenEconomy());
        var settings = new EconomyNetworkTrainingSettings { HiddenUnits = 4, Epochs = 4, Generations = 1, Population = 2, Workers = 1 };
        var first = StrategyHeadlessTrainer.Train(evaluator, catalogs, training, validation, settings);
        var second = StrategyHeadlessTrainer.Train(evaluator, catalogs, training, validation, settings with { Workers = 2 });
        Assert.NotEmpty(first.Demonstrations);
        Assert.True(first.FinalLoss < first.InitialLoss);
        Assert.Equal(first.Model.CopyWeights(), second.Model.CopyWeights());
        Assert.Equal(first.TrainingFitness, second.TrainingFitness);
        Assert.Equal(first.ValidationFitness, second.ValidationFitness);
        Assert.Equal(2, first.ValidationMatches);
        Assert.True(first.TrainingMatches >= 4);
        Assert.Throws<ArgumentException>(() => StrategyHeadlessTrainer.Train(evaluator, catalogs, training, training, settings));
        string path = Path.GetTempFileName();
        try
        {
            first.Model.Save(path);
            var test = Episode("final", 154) with { MapFamily = 2 };
            var original = evaluator.Evaluate(test, definitions, first.Model);
            var reloaded = evaluator.Evaluate(test, definitions, NeuralStrategyModel.Load(path));
            Assert.Equal(original.StateHash, reloaded.StateHash);
            Assert.Equal(original.Evaluation, reloaded.Evaluation);
            Assert.Throws<ArgumentException>(() => evaluator.Evaluate(test, definitions, first.Model, []));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Partitions cover every faction and economic strategy category without leaking seeds or maps.</summary>
    [Fact]
    public void ConfigurationRequiresIndependentNonemptyTasks()
    {
        var configuration = new StrategyTrainingConfiguration();
        var partitions = configuration.Episodes();
        Assert.Equal(24, partitions.Training.Length);
        Assert.Equal(72, partitions.Training.Concat(partitions.Validation).Concat(partitions.Test).Select(episode => episode.Seed).Distinct().Count());
        Assert.All(partitions.Training, episode => Assert.Equal(0, episode.MapFamily));
        Assert.All(partitions.Validation, episode => Assert.Equal(1, episode.MapFamily));
        Assert.All(partitions.Test, episode => Assert.Equal(2, episode.MapFamily));
        Assert.Equal(8, partitions.Test.Select(episode => episode.Category).Distinct().Count());
        Assert.Throws<ArgumentException>(() => (configuration with { TrainingEpisodes = partitions.Training }).Episodes());
        Assert.Throws<ArgumentException>(() => (configuration with
        {
            TrainingEpisodes = partitions.Training, ValidationEpisodes = partitions.Training, TestEpisodes = partitions.Test,
        }).Episodes());
        Assert.Throws<ArgumentException>(() => (configuration with
        {
            TrainingEpisodes = partitions.Training, ValidationEpisodes = partitions.Validation.Select(episode => episode with { MapFamily = 0 }).ToArray(),
            TestEpisodes = partitions.Test,
        }).Episodes());
        Assert.Throws<ArgumentException>(() => (configuration with
        {
            TrainingEpisodes = [Episode("empty", 155) with { DemandPhases = [new(0, [])] }],
            ValidationEpisodes = [Episode("validation", 156)], TestEpisodes = [Episode("test", 157)],
        }).Episodes());
    }

    /// <summary>Decision traces record the actual player without receiving the assessment schedule.</summary>
    [Fact]
    public void HeadlessTraceRecordsRealChoicesAndExternalGoalProgress()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var decisions = new List<StrategyDecisionSample>();
        var episode = Episode("trace", 158);
        var result = new StrategyHeadlessEvaluator(Factory, FrozenEconomy()).Evaluate(episode, definitions,
            captureTimeline: true, decisions: decisions);
        Assert.NotEmpty(decisions);
        Assert.Equal(0, decisions[0].Tick);
        Assert.All(decisions, decision => Assert.Equal(StrategyKind.Bootstrap, decision.Kind));
        Assert.True(result.FinalGoalProgress.ContainsKey("Units:InfantryType1"));
        Assert.Equal(result.Evaluation.Fulfillment, result.FinalGoalProgress["Units:InfantryType1"]);
    }

    /// <summary>Teacher corrections observe neural trajectories without changing their commands or state.</summary>
    [Fact]
    public void CorrectionLabelsDoNotOverrideTheNeuralActor()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var economy = FrozenEconomy();
        var weights = new double[74];
        weights[49] = 5;
        weights[73] = 1;
        var model = new NeuralStrategyModel(1, weights, 1729);
        var episode = Episode("correction-observer", 171);
        var samples = new List<RankingImitationSample>();
        var observed = new EconomyHeadlessEvaluator(Factory).Evaluate(episode, definitions,
            playerFactory: setup => new StrategyHeadlessPlayerAi(setup, definitions, episode.DecisionIntervalTicks,
                economy, model, null) { Corrections = samples });
        var plain = new StrategyHeadlessEvaluator(Factory, economy).Evaluate(episode, definitions, model);
        Assert.Equal(plain.StateHash, observed.StateHash);
        Assert.Equal(plain.Evaluation, observed.Evaluation);
        Assert.NotEmpty(samples);
        Assert.Equal(StrategyKind.Bootstrap, StrategyDemonstrations.Kind(samples[0]));
    }

    /// <summary>Loads the exact deployed economic weights, independent of strategy selection.</summary>
    private static NeuralEconomyModel FrozenEconomy()
    {
        using Stream stream = typeof(NeonPlayerAi).Assembly.GetManifestResourceStream("Neon.EconomyModel")!;
        return NeuralEconomyModel.Load(stream);
    }

    /// <summary>Creates a short exercise with an explicit nonempty outer objective.</summary>
    private static EconomyHeadlessEpisode Episode(string name, int seed) =>
        new(name, GameSpriteFaction.Remnants, seed, 8000, 16, MaximumTicks: 1200,
            StartingForce: HeadlessStartingForce.DeployedBase)
        {
            DemandPhases = [new(0, [new("InfantryType1", 16)], new(1, 2, 1, 1, 8))],
        };
}
