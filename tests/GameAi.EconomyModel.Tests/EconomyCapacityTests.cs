using GameAi.EconomyModel;
using Xunit;
using static GameAi.EconomyModel.Tests.SearchFixture;

namespace GameAi.EconomyModel.Tests;

/// <summary>Checks persistent investment coverage, budget limits, parallel producers and new observation semantics.</summary>
public sealed class EconomyCapacityTests
{
    /// <summary>Temporary unit completion does not remove economic alternatives explicitly retained by strategy.</summary>
    [Fact]
    public void CompletedDemandRetainsRequestedInvestmentAlternatives()
    {
        var goal = new EconomyUnitGoal(Guid.NewGuid(), Unit, 10);
        var state = new EconomyObservation(100, 1000, [new(1, Headquarters, 0), new(2, Factory, 0)],
            new Dictionary<int, EconomyUnitCount> { [Unit] = new(10) }, [], [new(1, 10000, 30, 0, false, 0)]);
        var context = new EconomyDecisionContext(state, Definitions(), new(2, 10, 1),
            new([goal], new(1, 2, 1, 2, 10)), new(0, [1]));
        Assert.True(context.GetProgress(goal.Id).IsComplete);
        Assert.Contains(EconomyActionCandidates.Create(context), candidate => candidate.Action?.ProductId == Station);
        Assert.Contains(EconomyActionCandidates.Create(context), candidate => candidate.Action?.ProductId == Factory);
        Assert.Single(EconomyActionCandidates.Create(context, legacy: true));
        Assert.NotEmpty(new ReferenceEconomyPolicy().Decide(context).Actions);

        var withdrawn = new EconomyDecisionContext(state, context.Definitions, context.Rules, EconomyDemand.Empty, context.Constraints);
        Assert.Single(EconomyActionCandidates.Create(withdrawn));
    }

    /// <summary>Capacity requests can expose an additional factory without bypassing the caller's reserve.</summary>
    [Fact]
    public void ProducerAlternativesRespectCapacityAndReserve()
    {
        var state = new EconomyObservation(0, 1000, [new(1, Headquarters, 0), new(2, Factory, 0)],
            new Dictionary<int, EconomyUnitCount>(), [], []);
        var demand = new EconomyDemand([new EconomyUnitGoal(Guid.NewGuid(), Unit, 20)], new(MaximumProducersPerType: 2));
        var context = new EconomyDecisionContext(state, Definitions(), new(2, 10, 1), demand, new(0, []));
        Assert.Contains(EconomyActionCandidates.Create(context), candidate => candidate.Action?.ProductId == Factory);
        var protectedContext = new EconomyDecisionContext(state, context.Definitions, context.Rules, demand, new(1000, []));
        Assert.Single(EconomyActionCandidates.Create(protectedContext));
    }

    /// <summary>The shortlist preserves distinct permitted source choices and excludes forbidden sources.</summary>
    [Fact]
    public void ExtractorDeploymentOffersAlternativeSources()
    {
        var state = new EconomyObservation(0, 1000, [new(1, Headquarters, 0), new(2, Station, 0)],
            new Dictionary<int, EconomyUnitCount> { [ExtractorVehicle] = new(1) }, [],
            [new(1, 10000, 30, 0, false, 0), new(2, 10000, 90, 0, false, 0), new(3, 10000, 10, 0, false, 0)]);
        var context = new EconomyDecisionContext(state, Definitions(), new(2, 10, 1), new([], new(2, 2)), new(0, [1, 2]));
        var sources = EconomyActionCandidates.Create(context).Where(candidate => candidate.Action?.Kind == EconomyActionKind.Deploy)
            .Select(candidate => candidate.Action!.SourceId).ToArray();
        Assert.Equal([1, 2], sources);
    }

    /// <summary>Equal demand fractions still reveal different absolute production workloads to the new network.</summary>
    [Fact]
    public void FeaturesDistinguishAbsoluteDemandAndMeasuredIncome()
    {
        var definitions = Definitions();
        var state = new EconomyObservation(0, 1000, [new(1, Headquarters, 0), new(2, Factory, 0)],
            new Dictionary<int, EconomyUnitCount>(), [], []);
        var small = new EconomyDecisionContext(state, definitions, new(2, 10, 1),
            new([new EconomyUnitGoal(Guid.NewGuid(), Unit, 10)]), new(0, []));
        var large = new EconomyDecisionContext(state with { Metrics = new(IncomePerSecond: 20) }, definitions, small.Rules,
            new([new EconomyUnitGoal(Guid.NewGuid(), Unit, 100)]), small.Constraints);
        var first = EconomyFeatureEncoder.Encode(small, new(null));
        var second = EconomyFeatureEncoder.Encode(large, new(null));
        Assert.Equal(first[5], second[5]);
        Assert.True(second[38] > first[38]);
        Assert.True(second[32] > first[32]);
        Assert.Equal(EconomyFeatureEncoder.Count, first.Length);
    }

    /// <summary>Archived weights retain their exact width and schema while new models cannot silently mix inputs.</summary>
    [Fact]
    public void LegacyModelsRoundTripWithoutUsingNewFeatures()
    {
        var model = new NeuralEconomyModel(1, new double[34], 1,
            EconomyFeatureEncoder.LegacyCount);
        string path = Path.GetTempFileName();
        try
        {
            model.Save(path);
            var loaded = NeuralEconomyModel.Load(path);
            Assert.True(loaded.IsLegacy);
            Assert.Equal(0, loaded.Score(new double[32]));
            Assert.Throws<ArgumentException>(() => loaded.Score(new double[56]));
            File.WriteAllText(path, File.ReadAllText(path).Replace("economy-candidates-1", EconomyActionCandidates.Schema));
            Assert.Throws<InvalidDataException>(() => NeuralEconomyModel.Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Malformed strategic capacity is rejected before expensive rollouts execute.</summary>
    [Fact]
    public void InvalidCapacityFailsExplicitly()
    {
        Assert.Throws<ArgumentException>(() => new EconomyDemand([], new(DesiredIncomePerSecond: double.NaN)));
        Assert.Throws<ArgumentException>(() => new EconomyDemand([], new(MaximumActiveSources: 100)));
    }

    /// <summary>An explicit defensive pause can forbid automatic investment while still serving army demand.</summary>
    [Fact]
    public void ExplicitZeroCapacityDisablesAutomaticOilInvestment()
    {
        var definitions = Definitions();
        var state = new EconomyObservation(0, 1000, [new(1, Headquarters, 0), new(2, Factory, 0)],
            new Dictionary<int, EconomyUnitCount>(), [], [new(1, 10000, 30, 0, false, 0)]);
        var demand = new EconomyDemand([new EconomyUnitGoal(Guid.NewGuid(), Unit, 10)], new());
        var context = new EconomyDecisionContext(state, definitions, new(2, 10, 1), demand, new(0, [1]));
        Assert.DoesNotContain(EconomyActionCandidates.Create(context), candidate => candidate.Action?.ProductId == Station);
        Assert.Equal(Unit, Assert.Single(new ReferenceEconomyPolicy().Decide(context).Actions).Action.ProductId);
    }
}
