using GameAi.EconomyModel;
using Xunit;
using static GameAi.EconomyModel.Tests.SearchFixture;

namespace GameAi.EconomyModel.Tests;

/// <summary>Checks actual learning, reusable inference, admission, persistence and deterministic CPU training.</summary>
public sealed class NeuralEconomyTests
{
    /// <summary>Waiting can distinguish funded transport from another equally priced queued vehicle.</summary>
    [Fact]
    public void SchedulingFeaturesDistinguishQueuedEconomicCoverage()
    {
        var episode = Episode();
        var environment = new EconomyTrainingEnvironment(episode.Definitions);
        environment.Reset(episode.Scenario, new(episode.Demand.Goals, new(1, 2)), episode.Constraints);
        var context = environment.Current;
        var transport = new EconomyDecisionContext(context.Observation with
        {
            Orders = [new(1, 2, Tanker, 1, 20, 0, null, false)],
        }, context.Definitions, context.Rules, context.Demand, context.Constraints);
        var vehicle = new EconomyDecisionContext(context.Observation with
        {
            Orders = [new(1, 2, ExtractorVehicle, 1, 20, 0, null, false)],
        }, context.Definitions, context.Rules, context.Demand, context.Constraints);
        var wait = new EconomyActionCandidate(null);
        Assert.Equal(EconomyFeatureEncoder.Encode(transport, wait, EconomyFeatureEncoder.PreviousCount),
            EconomyFeatureEncoder.Encode(vehicle, wait, EconomyFeatureEncoder.PreviousCount));
        Assert.NotEqual(EconomyFeatureEncoder.Encode(transport, wait), EconomyFeatureEncoder.Encode(vehicle, wait));
    }

    /// <summary>All actions, including waiting and investment, observe current deadlines without future demand phases.</summary>
    [Fact]
    public void WaitingObservesCurrentDeadlinesAndInfrastructurePrices()
    {
        var episode = Episode();
        var environment = new EconomyTrainingEnvironment(episode.Definitions);
        environment.Reset(episode.Scenario, episode.Demand, episode.Constraints);
        var context = environment.Current;
        var goal = (EconomyUnitGoal)context.Demand.Goals.Single();
        var later = new EconomyDecisionContext(context.Observation, context.Definitions, context.Rules,
            new([goal with { DeadlineTick = 200 }]), context.Constraints);
        var wait = new EconomyActionCandidate(null);
        Assert.Equal(EconomyFeatureEncoder.Encode(context, wait, EconomyFeatureEncoder.PreviousCount),
            EconomyFeatureEncoder.Encode(later, wait, EconomyFeatureEncoder.PreviousCount));
        Assert.NotEqual(EconomyFeatureEncoder.Encode(context, wait), EconomyFeatureEncoder.Encode(later, wait));

        var expensive = new EconomyDefinitions(context.Definitions.Products.Values.Select(product =>
            product.Id == Tanker ? product with { Cost = 1000 } : product), context.Definitions.Upgrades,
            context.Definitions.TicksPerSecond, context.Definitions.StepsPerSecond, context.Definitions.ResourceScale,
            context.Definitions.TankCapacity, context.Definitions.MaximumQueueCount, context.Definitions.Identity,
            context.Definitions.Rules, context.Definitions.Roles);
        var changed = new EconomyDecisionContext(context.Observation, expensive, context.Rules, context.Demand, context.Constraints);
        Assert.Equal(EconomyFeatureEncoder.Encode(context, wait, EconomyFeatureEncoder.PreviousCount),
            EconomyFeatureEncoder.Encode(changed, wait, EconomyFeatureEncoder.PreviousCount));
        Assert.NotEqual(EconomyFeatureEncoder.Encode(context, wait), EconomyFeatureEncoder.Encode(changed, wait));
    }

    /// <summary>Frozen first-iteration checkpoints retain their original dimensions, metadata and ranking after reload.</summary>
    [Fact]
    public void PreviousCheckpointKeepsItsOriginalEncoder()
    {
        var episode = Episode();
        var environment = new EconomyTrainingEnvironment(episode.Definitions);
        environment.Reset(episode.Scenario, episode.Demand, episode.Constraints);
        var model = new NeuralEconomyModel(2, Enumerable.Repeat(0.1, 2 * (EconomyFeatureEncoder.PreviousCount + 2)), 1729, EconomyFeatureEncoder.PreviousCount);
        string path = Path.GetTempFileName();
        try
        {
            model.Save(path);
            var loaded = NeuralEconomyModel.Load(path);
            Assert.Contains("economy-features-2", File.ReadAllText(path));
            Assert.Equal(EconomyFeatureEncoder.PreviousCount, loaded.FeatureCount);
            Assert.Equal(model.CopyWeights(), loaded.CopyWeights());
            Assert.Equal(new NeuralEconomyPolicy(model).Decide(environment.Current).Actions.Select(intent => intent.Action),
                new NeuralEconomyPolicy(loaded).Decide(environment.Current).Actions.Select(intent => intent.Action));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>A live host can remove a blocked action before inference without invoking the reference policy.</summary>
    [Fact]
    public void LiveHostCanRestrictTheShortlist()
    {
        var episode = Episode();
        var environment = new EconomyTrainingEnvironment(episode.Definitions);
        environment.Reset(episode.Scenario, episode.Demand, episode.Constraints);
        var weights = new double[EconomyFeatureEncoder.Count + 2];
        weights[15] = 2;
        weights[^1] = 1;
        var policy = new NeuralEconomyPolicy(new(1, weights, 1));
        Assert.NotEmpty(policy.Decide(environment.Current).Actions);
        Assert.Empty(policy.Decide(environment.Current, [new(null)]).Actions);
        Assert.Throws<ArgumentException>(() => policy.Decide(environment.Current, []));
        Assert.Throws<ArgumentException>(() => policy.Decide(environment.Current,
            [new(new(EconomyActionKind.Produce, ProductId: 1, ProducerId: 1))]));
    }

    /// <summary>Larger widths retain scoring and serialization semantics across the full comparison range.</summary>
    [Theory]
    [InlineData(16)]
    [InlineData(64)]
    [InlineData(256)]
    [InlineData(1024)]
    public void LargerNetworksPreserveScoresWhenSaved(int hidden)
    {
        new EconomyNetworkTrainingSettings { HiddenUnits = hidden }.Validate();
        var weights = Enumerable.Range(0, hidden * (EconomyFeatureEncoder.Count + 2))
            .Select(index => Math.Sin(index) * 0.1).ToArray();
        var model = new NeuralEconomyModel(hidden, weights, 7);
        var features = Enumerable.Range(0, EconomyFeatureEncoder.Count).Select(index => (double)index / EconomyFeatureEncoder.Count).ToArray();
        double score = model.Score(features);
        Assert.True(double.IsFinite(score));
        Assert.Equal(hidden * (EconomyFeatureEncoder.Count + 2), model.ParameterCount);
        string path = Path.GetTempFileName();
        try
        {
            model.Save(path);
            Assert.Equal(score, NeuralEconomyModel.Load(path).Score(features));
        }
        finally
        {
            File.Delete(path);
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => new NeuralEconomyModel(
            NeuralEconomyModel.MaximumHiddenUnits + 1, weights, 7));
    }

    /// <summary>Backpropagation learns a ranking that generalizes to unseen feature magnitudes.</summary>
    [Fact]
    public void ImitationLearnsCandidateRanking()
    {
        var samples = new List<EconomyImitationSample>();
        for (int i = 0; i < 20; i++)
        {
            double[] low = new double[EconomyFeatureEncoder.Count], high = new double[EconomyFeatureEncoder.Count];
            low[0] = 0.1;
            high[0] = 0.6 + i * 0.01;
            samples.Add(i % 2 == 0 ? new([low, high], 1) : new([high, low], 0));
        }
        var trained = EconomyImitationTrainer.Train(samples,
            new() { Epochs = 60, LearningRate = 0.05, HiddenUnits = 4 });
        Assert.True(trained.FinalLoss < trained.InitialLoss * 0.1);
        double[] a = new double[EconomyFeatureEncoder.Count], b = new double[EconomyFeatureEncoder.Count];
        a[0] = 0.2;
        b[0] = 0.9;
        Assert.True(trained.Model.Score(b) > trained.Model.Score(a));
    }

    /// <summary>Evolution keeps its best training fitness and worker count cannot affect seeded selection.</summary>
    [Fact]
    public void TrainingIsDeterministicAcrossWorkerCounts()
    {
        var episodes = new[] { Episode() };
        var settings = new EconomyNetworkTrainingSettings { HiddenUnits = 4, Epochs = 4, Generations = 2, Population = 3, Workers = 1 };
        var first = EconomyNetworkTrainer.Train(episodes, settings);
        var second = EconomyNetworkTrainer.Train(episodes, settings with { Workers = 2 });
        Assert.True(first.Samples > 0);
        Assert.True(first.FinalLoss < first.InitialLoss);
        Assert.Equal(first.Model.CopyWeights(), second.Model.CopyWeights());
        Assert.Equal(first.TrainingFitness, second.TrainingFitness);
        double previous = double.NegativeInfinity;
        foreach (var update in first.Progress.Where(update => update.Phase == "episode-fitness"))
        {
            Assert.True(update.Value >= previous);
            previous = update.Value;
        }
        var result = EconomyPolicyEvaluator.Evaluate(episodes[0], new NeuralEconomyPolicy(first.Model));
        Assert.Equal(0, result.Rejections);
    }

    /// <summary>The network really chooses actions; a zero network waits instead of silently calling the reference policy.</summary>
    [Fact]
    public void InferenceUsesWeightsAndHonorsActionLimit()
    {
        var episode = Episode();
        var environment = new EconomyTrainingEnvironment(episode.Definitions);
        environment.Reset(episode.Scenario, episode.Demand, episode.Constraints);
        var weights = new double[EconomyFeatureEncoder.Count + 2];
        var zero = new NeuralEconomyModel(1, weights, 1);
        Assert.NotEmpty(new ReferenceEconomyPolicy().Decide(environment.Current).Actions);
        Assert.Empty(new NeuralEconomyPolicy(zero).Decide(environment.Current).Actions);

        weights[19] = 1; // Goal-backed candidate feature.
        weights[^1] = 1;
        var policy = new NeuralEconomyPolicy(new(1, weights, 1));
        var decision = policy.Decide(environment.Current);
        Assert.Equal(Unit, Assert.Single(decision.Actions).Action.ProductId);
        Assert.Equal(EconomyActionStatus.Accepted, Assert.Single(environment.Step(decision).Context.Feedback).Status);
        var disabled = new EconomyDecisionContext(environment.Current.Observation, episode.Definitions,
            environment.Current.Rules with { MaximumActions = 0 }, episode.Demand, episode.Constraints);
        Assert.Empty(policy.Decide(disabled).Actions);
    }

    /// <summary>Delayed work covers demand and reserves sources in the exact same shortlist used for training.</summary>
    [Fact]
    public void CandidatesRespectPendingWorkAndExpansionPermissions()
    {
        var episode = Episode();
        var environment = new EconomyTrainingEnvironment(episode.Definitions);
        var demand = new EconomyDemand([new EconomyBuildingGoal(Guid.NewGuid(), Extractor, 1)]);
        environment.Reset(episode.Scenario with { Units = new() { [ExtractorVehicle] = 1 } }, demand, new(1000, [1]));
        var candidates = EconomyActionCandidates.Create(environment.Current);
        Assert.Null(candidates[0].Action);
        var deploy = Assert.Single(candidates, candidate => candidate.Action?.Kind == EconomyActionKind.Deploy);
        var intent = Assert.Single(deploy.Decide().Actions);
        var pending = new EconomyDecisionContext(environment.Current.Observation, episode.Definitions, environment.Current.Rules,
            demand, new(1000, [1]), [new(intent, 0)]);
        Assert.Single(EconomyActionCandidates.Create(pending));
        environment.SetDemand(demand, new(1000, []));
        Assert.Single(EconomyActionCandidates.Create(environment.Current));
    }

    /// <summary>All feature values stay finite and bounded even at large monetary values and expired deadlines.</summary>
    [Fact]
    public void EncoderIsBoundedAndDoesNotUseGoalIdentities()
    {
        var episode = Episode();
        var environment = new EconomyTrainingEnvironment(episode.Definitions);
        environment.Reset(episode.Scenario, episode.Demand, episode.Constraints);
        var context = new EconomyDecisionContext(environment.Current.Observation with { Resources = long.MaxValue, Tick = int.MaxValue },
            episode.Definitions, environment.Current.Rules, episode.Demand, new(0, [1]));
        foreach (var candidate in EconomyActionCandidates.Create(context))
        {
            var encoded = EconomyFeatureEncoder.Encode(context, candidate);
            Assert.Equal(EconomyFeatureEncoder.Count, encoded.Length);
            Assert.All(encoded, value => Assert.InRange(value, -1, 1));
        }
        var goal = (EconomyUnitGoal)episode.Demand.Goals[0];
        var action = new EconomyAction(EconomyActionKind.Produce, Unit, 2);
        var first = EconomyFeatureEncoder.Encode(context, new(action, goal.Id));
        var replacement = goal with { Id = Guid.NewGuid() };
        var next = new EconomyDecisionContext(context.Observation, context.Definitions, context.Rules, new([replacement]), context.Constraints);
        Assert.Equal(first, EconomyFeatureEncoder.Encode(next, new(action, replacement.Id)));
    }

    /// <summary>Round trips preserve scores and actions; caller mutation cannot alter a shared model.</summary>
    [Fact]
    public void ModelRoundTripPreservesScoresAndValidatesParameters()
    {
        double[] weights = Enumerable.Repeat(0.1, 2 * (EconomyFeatureEncoder.Count + 2)).ToArray();
        var model = new NeuralEconomyModel(2, weights, 123);
        var original = model.CopyWeights();
        weights[0] = 50;
        model.CopyWeights()[0] = 90;
        Assert.Equal(original, model.CopyWeights());
        string path = Path.GetTempFileName();
        try
        {
            model.Save(path);
            var loaded = NeuralEconomyModel.Load(path);
            Assert.Equal(model.CopyWeights(), loaded.CopyWeights());
            Assert.Equal(123, loaded.Seed);
            Assert.Equal(model.Score(new double[EconomyFeatureEncoder.Count]), loaded.Score(new double[EconomyFeatureEncoder.Count]));
            File.WriteAllText(path, File.ReadAllText(path).Replace(EconomyFeatureEncoder.Schema, "unknown-encoder"));
            Assert.Throws<InvalidDataException>(() => NeuralEconomyModel.Load(path));
        }
        finally
        {
            File.Delete(path);
        }
        Assert.Throws<ArgumentException>(() => model.Score([double.NaN]));
        Assert.Throws<ArgumentException>(() => new NeuralEconomyModel(2, weights.Skip(1), 0));
        weights[0] = double.NaN;
        Assert.Throws<ArgumentException>(() => new NeuralEconomyModel(2, weights, 0));
    }

    /// <summary>One immutable model supports concurrent independent inference and deterministic complete episodes.</summary>
    [Fact]
    public async Task ParallelInferenceDoesNotShareEpisodeState()
    {
        var episode = Episode();
        var weights = new double[EconomyFeatureEncoder.Count + 2];
        weights[19] = weights[^1] = 1;
        var model = new NeuralEconomyModel(1, weights, 0);
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
            EconomyPolicyEvaluator.Evaluate(episode, new NeuralEconomyPolicy(model)))));
        Assert.All(results, result => Assert.Equal(results[0], result));
        Assert.Equal(1, results[0].Fulfillment);
    }

    /// <summary>Invalid settings and cancellation stop training explicitly before publishing a model.</summary>
    [Fact]
    public void TrainingValidationAndCancellationAreExplicit()
    {
        Assert.Throws<ArgumentException>(() => new EconomyNetworkTrainingSettings { LearningRate = double.NaN }.Validate());
        Assert.Throws<ArgumentException>(() => EconomyNetworkTrainer.Train([], new()));
        Assert.Throws<OperationCanceledException>(() => EconomyNetworkTrainer.Train([Episode()], new(), cancellationToken: new(true)));
        Assert.Throws<ArgumentException>(() => new EconomyImitationSample([new double[32], new double[32]], 2));
    }

    /// <summary>Creates a small episode with real choices and enough resources for exact desired-total production.</summary>
    private static EconomyLearningEpisode Episode() => new("training-small", Definitions(), new()
    {
        MaximumTicks = 250, DecisionIntervalTicks = 5, MaximumTechnologyLevel = 2, InitialResources = 250,
        Buildings = [new(Headquarters), new(Factory)], Sources = [new(1000, 1)],
    }, new([new EconomyUnitGoal(new Guid("00000001-0000-0000-0000-000000000000"), Unit, 10, DeadlineTick: 100)]), new(10, [1]));
}
