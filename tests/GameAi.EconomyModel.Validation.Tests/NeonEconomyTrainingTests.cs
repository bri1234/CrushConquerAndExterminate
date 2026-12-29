using GameAi.AiBotNeon;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.TrainingApp;
using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Exercises actual Neon manager integration, live income after losses and checkpoint validation.</summary>
[Collection("Headless economy")]
public sealed class NeonEconomyTrainingTests
{
    private static readonly EconomyHeadlessPlayerAiFactory Factory = RegisterFactory();

    /// <summary>A fresh final seed stream leaves all development cases unchanged and disjoint.</summary>
    [Fact]
    public void ReplacingFinalSeedsPreservesDevelopmentPartitions()
    {
        var configuration = new HeadlessTrainingConfiguration { UseRecoveryCurriculum = true };
        var previous = configuration.Episodes();
        var fresh = (configuration with { FinalScenarioSeed = 20271031 }).Episodes();
        Assert.Equal(previous.Training.Select(episode => System.Text.Json.JsonSerializer.Serialize(episode)),
            fresh.Training.Select(episode => System.Text.Json.JsonSerializer.Serialize(episode)));
        Assert.Equal(previous.Validation.Select(episode => System.Text.Json.JsonSerializer.Serialize(episode)),
            fresh.Validation.Select(episode => System.Text.Json.JsonSerializer.Serialize(episode)));
        Assert.Empty(previous.Evaluation.Select(episode => episode.Seed).Intersect(fresh.Evaluation.Select(episode => episode.Seed)));
        Assert.Empty(fresh.Training.Concat(fresh.Validation).Select(episode => episode.Seed)
            .Intersect(fresh.Evaluation.Select(episode => episode.Seed)));
    }

    /// <summary>Registers a distinct training host so existing adapter tests retain their original isolated factory.</summary>
    private static EconomyHeadlessPlayerAiFactory RegisterFactory()
    {
        var factory = new EconomyHeadlessPlayerAiFactory(setup => new NeonEconomyTrainingController(setup.RandomSeed),
            "neon-economic-curriculum-tests");
        PlayerAiCatalog.Register(factory);
        return factory;
    }

    /// <summary>Neon's placement and gathering support real recovery rather than a training-only income shortcut.</summary>
    [Fact]
    public void NeonTrainingRecoversIncomeAfterScheduledStationLoss()
    {
        var episode = new EconomyHeadlessEpisode("neon-recovery", GameSpriteFaction.Remnants, 91, 12000, 16,
            MaximumTicks: 18000, StartingForce: HeadlessStartingForce.DeployedBase)
        {
            DemandPhases = [new(0, [new("InfantryType1", 8)], new(1, 2, 1, 1, 10)),
                new(8000, [new("InfantryType1", 16)], new(1, 2, 1, 1, 10))],
            Disruptions = [new(9000, "PowerStation")],
        };
        var report = new EconomyHeadlessEvaluator(Factory).Evaluate(episode, GameEconomyDefinitions.Capture(), captureTimeline: true);
        Assert.Equal(0, report.AiFailures);
        Assert.Equal(0, report.Evaluation.Rejections);
        Assert.Equal(1, report.LossesApplied);
        Assert.NotNull(report.FirstIncomeTick);
        Assert.True(report.Tankers >= 2);
        Assert.True(report.Evaluation.Fulfillment > 0.5);
        long incomeAtLoss = report.Timeline.Last(sample => sample.Tick < 9000).EarnedResources;
        Assert.True(report.Evaluation.Income > incomeAtLoss);
        Assert.Contains(report.Timeline, sample => sample.PhaseTick == 8000);
    }

    /// <summary>An early loss no longer leaves the learner permanently gated behind an impossible opening.</summary>
    [Fact]
    public void NeonTrainingReplacesTheLostStartingExtractor()
    {
        var episode = new EconomyHeadlessEpisode("opening-recovery", GameSpriteFaction.Remnants, 95, 12000, 8,
            MaximumTicks: 18000, StartingForce: HeadlessStartingForce.Standard)
        {
            DemandPhases = [new(0, [new("InfantryType1", 8)], new(1, 2, 1, 1, 10))],
            Disruptions = [new(1, "ExtractorVehicle")],
        };
        var report = new EconomyHeadlessEvaluator(Factory).Evaluate(episode, GameEconomyDefinitions.Capture());
        Assert.Equal(1, report.LossesApplied);
        Assert.Equal(0, report.AiFailures);
        Assert.Equal(0, report.Evaluation.Rejections);
        Assert.True(report.Extractors > 0);
        Assert.True(report.Evaluation.Income > 0);
    }

    /// <summary>A destroyed research building is rebuilt and technology demand continues on all factions.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void ResearchInfrastructureIsReplaced(GameSpriteFaction faction)
    {
        var episode = new HeadlessTrainingConfiguration
        {
            ScenarioSeed = 20261011, TrainingPerFaction = 12, ValidationPerFaction = 12, EvaluationPerFaction = 12,
            UseRecoveryCurriculum = true, MaximumTicks = 30000,
        }.Episodes().Training.Single(episode => episode.Faction == faction && episode.Category == "research-recovery");
        var definitions = GameEconomyDefinitions.Capture(faction);
        EconomyHeadlessPlayerAi? bot = null;
        var report = new EconomyHeadlessEvaluator(Factory).Evaluate(episode, definitions, captureTimeline: true,
            playerFactory: setup => bot = new(setup, definitions, episode, controller: new NeonEconomyTrainingController(setup.RandomSeed)));
        string detail = System.Text.Json.JsonSerializer.Serialize(new { report = report with { Timeline = [] }, Observation = bot!.LastContext!.Observation,
            Decision = new ReferenceEconomyPolicy().Decide(bot.LastContext), Products = definitions.Products.Values.Where(product =>
                product.Id == definitions.Roles["ResearchBuilding"] || product.Id == definitions.Roles["Headquarters"]) });
        Assert.True(report.LossResults.Single().ReplacementTick is not null, detail);
        Assert.All(report.FinalGoalProgress.Values, progress => Assert.Equal(1, progress));
    }

    /// <summary>Exhaustion must be observed and fresh oil from another source must reach a real station.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void ExhaustedSourceIsReplacedWithNewDeliveries(GameSpriteFaction faction)
    {
        var episode = EconomyHeadlessRecoveryCurriculum.Configure(new("depletion-regression", faction, 20261031,
            22000, 40, MaximumTicks: 30000, StartingForce: HeadlessStartingForce.DeployedBase), 10);
        var definitions = GameEconomyDefinitions.Capture(faction);
        EconomyHeadlessPlayerAi? bot = null;
        var report = new EconomyHeadlessEvaluator(Factory).Evaluate(episode, definitions,
            playerFactory: setup => bot = new(setup, definitions, episode, controller: new NeonEconomyTrainingController(setup.RandomSeed)));
        Assert.NotNull(report.Depletion.DepletionTick);
        Assert.NotNull(report.Depletion.RestorationTick);
        Assert.True(report.Depletion.RestorationTick > report.Depletion.DepletionTick);
        Assert.True(report.Depletion.FreshOilLoaded > 0);
        Assert.True(report.Depletion.FreshOilDelivered > 0);
        Assert.True(report.Depletion.IncomeAfterRestoration > 0);
        Assert.Contains(bot!.LastContext!.Observation.Sources, source => source.ExtractorId != 0 && source.Oil == 0);
        Assert.Contains(bot.LastContext.Observation.Sources, source => source.ExtractorId != 0 && source.Oil > 0);
        Assert.Equal(0, report.Evaluation.Rejections);
    }

    /// <summary>Teacher corrections label actor-visited states without replacing a single neural command.</summary>
    [Fact]
    public void CorrectionsDoNotControlTheNeuralActor()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var model = new NeuralEconomyModel(1, new double[EconomyFeatureEncoder.Count + 2], 1729);
        var episode = new EconomyHeadlessEpisode("corrections", GameSpriteFaction.Remnants, 20261030, 10000, 8, MaximumTicks: 1000);
        var corrections = new List<EconomyImitationSample>();
        var evaluator = new EconomyHeadlessEvaluator(Factory);
        var labelled = evaluator.Evaluate(episode, definitions, model, corrections: corrections);
        var plain = evaluator.Evaluate(episode, definitions, model);
        Assert.Equal(0, labelled.Evaluation.Actions);
        Assert.Equal(plain.StateHash, labelled.StateHash);
        Assert.Equal(plain.Evaluation, labelled.Evaluation);
        Assert.NotEmpty(corrections);
        Assert.Contains(corrections, sample => sample.Target != 0);
        Assert.All(corrections, sample => Assert.Equal(sample.Target != 0, sample.IsDisagreement));
        Assert.Throws<ArgumentException>(() => evaluator.Evaluate(episode, definitions, corrections: corrections));
    }

    /// <summary>Inspecting candidate scores and commitments leaves authoritative commands and states unchanged.</summary>
    [Fact]
    public void DecisionDiagnosticsDoNotControlTheNeuralActor()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var weights = new double[EconomyFeatureEncoder.Count + 2];
        weights[19] = weights[^1] = 1;
        var model = new NeuralEconomyModel(1, weights, 1729);
        var episode = new EconomyHeadlessEpisode("diagnostics", GameSpriteFaction.Remnants, 20261030, 10000, 8,
            MaximumTicks: 3000);
        var evaluator = new EconomyHeadlessEvaluator(Factory);
        int observations = 0;
        var observed = evaluator.Evaluate(episode, definitions, model, playerFactory: setup =>
            new EconomyHeadlessPlayerAi(setup, definitions, episode, model,
                controller: new NeonEconomyTrainingController(setup.RandomSeed), decisionObserver: (context, candidates, decision) =>
                {
                    observations++;
                    Assert.NotEmpty(candidates);
                    Assert.Contains(candidates, candidate => candidate.Action == decision.Actions.FirstOrDefault()?.Action);
                    Assert.All(candidates, candidate => Assert.True(double.IsFinite(model.Score(EconomyFeatureEncoder.Encode(context, candidate)))));
                }));
        var plain = evaluator.Evaluate(episode, definitions, model);
        Assert.True(observations > 0);
        Assert.True(observed.Evaluation.Actions > 0);
        Assert.Equal(plain.StateHash, observed.StateHash);
        Assert.Equal(plain.Evaluation, observed.Evaluation);
    }

    /// <summary>A diagnostic no-op preserves play; an out-of-range intervention fails before submitting a command.</summary>
    [Fact]
    public void DiagnosticInterventionsRequireOfferedCandidates()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var model = new NeuralEconomyModel(1, new double[EconomyFeatureEncoder.Count + 2], 1729);
        var episode = new EconomyHeadlessEpisode("intervention", GameSpriteFaction.Remnants, 92, 5000, 8, MaximumTicks: 800);
        var evaluator = new EconomyHeadlessEvaluator(Factory);
        var plain = evaluator.Evaluate(episode, definitions, model);
        var identity = evaluator.Evaluate(episode, definitions, model, playerFactory: setup =>
            new EconomyHeadlessPlayerAi(setup, definitions, episode, model,
                controller: new NeonEconomyTrainingController(setup.RandomSeed), intervention: (context, candidates, decision) => null));
        Assert.Equal(plain.StateHash, identity.StateHash);
        Assert.Equal(plain.Evaluation, identity.Evaluation);
        var invalid = Assert.Throws<InvalidOperationException>(() => evaluator.Evaluate(episode, definitions, model, playerFactory: setup =>
            new EconomyHeadlessPlayerAi(setup, definitions, episode, model,
                controller: new NeonEconomyTrainingController(setup.RandomSeed), intervention: (context, candidates, decision) => candidates.Count)));
        Assert.Contains("An intervention must select an offered candidate", invalid.Message);
    }

    /// <summary>Validation participates in checkpoint selection and reproducibility independently of worker scheduling.</summary>
    [Fact]
    public void ValidationSelectionIsDeterministicAcrossWorkers()
    {
        var definitions = new Dictionary<GameSpriteFaction, EconomyDefinitions>
        {
            [GameSpriteFaction.Remnants] = GameEconomyDefinitions.Capture(),
        };
        var training = new[] { new EconomyHeadlessEpisode("training", GameSpriteFaction.Remnants, 92, 5000, 30, MaximumTicks: 800) };
        var validation = new[] { training[0] with { Name = "validation", Seed = 93, MapFamily = 1 } };
        var trainer = new EconomyHeadlessTrainer(new(Factory));
        var settings = new EconomyNetworkTrainingSettings { HiddenUnits = 4, Epochs = 2, Generations = 1, Population = 2, Workers = 1 };
        var first = trainer.Train(training, definitions, settings, validation: validation);
        var second = trainer.Train(training, definitions, settings with { Workers = 2 }, validation: validation);
        Assert.Equal(first.Model.CopyWeights(), second.Model.CopyWeights());
        Assert.Equal(2, first.ValidationMatches);
        Assert.Equal(2, first.Progress.Count(update => update.Phase == "validation-fitness"));
        Assert.True(first.TrainingMatches >= 4);
        Assert.Throws<ArgumentException>(() => trainer.Train(training, definitions, settings, validation: training));
    }

    /// <summary>An ineligible later checkpoint cannot replace an eligible one, even with equal fitness.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ValidationEligibilityIsPreserved(bool firstEligible)
    {
        var definitions = new Dictionary<GameSpriteFaction, EconomyDefinitions>
        {
            [GameSpriteFaction.Remnants] = GameEconomyDefinitions.Capture(),
        };
        var training = new[] { new EconomyHeadlessEpisode("training", GameSpriteFaction.Remnants, 92, 5000, 30, MaximumTicks: 800) };
        var validation = new[] { training[0] with { Name = "validation", Seed = 93, MapFamily = 1 } };
        var settings = new EconomyNetworkTrainingSettings
        {
            HiddenUnits = 4, Epochs = 2, Generations = 0, Population = 2, Workers = 1, CorrectionPasses = 1,
        };
        int screens = 0;
        var saved = new List<NeuralEconomyModel>();
        var result = new EconomyHeadlessTrainer(new(Factory)).Train(training, definitions, settings,
            checkpoint: saved.Add, validation: validation, validationAcceptance: outcomes =>
            {
                Assert.Single(outcomes);
                return screens++ == 0 && firstEligible;
            });
        Assert.Equal(2, screens);
        Assert.Equal(firstEligible, result.ValidationAccepted);
        if (firstEligible)
        {
            Assert.Single(saved);
            Assert.Equal(saved[0].CopyWeights(), result.Model.CopyWeights());
        }
    }

    /// <summary>A second tanker must pay back under sustained demand and cannot earn raw-income credit in a saturated exercise.</summary>
    [Fact]
    public void TankerCalibrationDistinguishesSustainedAndSaturatedDemand()
    {
        var evaluator = new EconomyHeadlessEvaluator(Factory);
        var definitions = GameEconomyDefinitions.Capture();
        var sustained = new EconomyHeadlessEpisode("sustained-tanker", GameSpriteFaction.Remnants, 94, 8000, 300,
            MaximumTicks: 30000, SourceDistance: 12)
        {
            DemandPhases = [new(0, [new("InfantryType1", 300)], new(1, 1, 0, 2, 30))],
        };
        var one = evaluator.Evaluate(sustained, definitions);
        var two = evaluator.Evaluate(sustained with
        {
            DemandPhases = [sustained.DemandPhases[0] with { Capacity = new(1, 2, 0, 2, 30) }],
        }, definitions);
        Assert.True(two.Evaluation.Income > one.Evaluation.Income);
        Assert.True(two.Evaluation.Fitness > one.Evaluation.Fitness,
            $"One: {one.Evaluation}; two: {two.Evaluation}");

        var saturated = sustained with
        {
            Name = "saturated-tanker", MaximumTicks = 9000, UnitTarget = 4, SourceDistance = 6,
            DemandPhases = [new(0, [new("InfantryType1", 4)], new(1, 1, 0, 1, 0))],
        };
        var saturatedOne = evaluator.Evaluate(saturated, definitions);
        var saturatedTwo = evaluator.Evaluate(saturated with
        {
            DemandPhases = [saturated.DemandPhases[0] with { Capacity = new(1, 2, 0, 1, 0) }],
        }, definitions);
        Assert.Equal(0, saturatedOne.IncomeUtility);
        Assert.Equal(0, saturatedTwo.IncomeUtility);
        Assert.True(saturatedOne.Evaluation.Fitness >= saturatedTwo.Evaluation.Fitness);
    }
}
