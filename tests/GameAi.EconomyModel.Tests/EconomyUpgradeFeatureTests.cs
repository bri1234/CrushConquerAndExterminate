using Xunit;
using static GameAi.EconomyModel.Tests.SearchFixture;

namespace GameAi.EconomyModel.Tests;

/// <summary>Exposes aliased upgrade roles and missing transport prerequisites in the frozen encoder.</summary>
public sealed class EconomyUpgradeFeatureTests
{
    /// <summary>Two offered upgrades with different economic effects have identical frozen inputs but distinct current observations.</summary>
    [Fact]
    public void UpgradeRolesAreIndistinguishableInFrozenEncoder()
    {
        var context = Context(0);
        var candidates = EconomyActionCandidates.Create(context);
        var factory = Assert.Single(candidates, candidate => candidate.Action is { Kind: EconomyActionKind.Upgrade, TargetId: 2 });
        var station = Assert.Single(candidates, candidate => candidate.Action is { Kind: EconomyActionKind.Upgrade, TargetId: 3 });
        Assert.Equal(factory.Action, Assert.Single(new ReferenceEconomyPolicy().Decide(context).Actions).Action);
        Assert.Equal(EconomyFeatureEncoder.Encode(context, factory, EconomyFeatureEncoder.SchedulingCount),
            EconomyFeatureEncoder.Encode(context, station, EconomyFeatureEncoder.SchedulingCount));
        Assert.NotEqual(EconomyFeatureEncoder.Encode(context, factory), EconomyFeatureEncoder.Encode(context, station));
    }

    /// <summary>Frozen waiting vectors cannot distinguish a present factory that can build tankers from one that cannot.</summary>
    [Fact]
    public void WaitingOmitsTransportTechnology()
    {
        Assert.Equal(EconomyFeatureEncoder.Encode(Context(0), new(null), EconomyFeatureEncoder.SchedulingCount),
            EconomyFeatureEncoder.Encode(Context(2), new(null), EconomyFeatureEncoder.SchedulingCount));
        Assert.NotEqual(EconomyFeatureEncoder.Encode(Context(0), new(null)), EconomyFeatureEncoder.Encode(Context(2), new(null)));
    }

    /// <summary>Ablation masks the same information during learning, inference and model reload.</summary>
    [Fact]
    public void AblationPreservesMaskAcrossTrainingAndReload()
    {
        var a = new double[EconomyFeatureEncoder.Count];
        var b = new double[EconomyFeatureEncoder.Count];
        b[EconomyFeatureEncoder.SchedulingCount] = 1;
        var samples = new[] { new EconomyImitationSample([a, b], 1) };
        var settings = new EconomyNetworkTrainingSettings { HiddenUnits = 4, Epochs = 60, MaskUpgradeContext = true };
        var masked = EconomyImitationTrainer.Train(samples, settings).Model;
        var active = EconomyImitationTrainer.Train(samples, settings with { MaskUpgradeContext = false }).Model;
        Assert.True(masked.MaskUpgradeContext);
        var context = Context(0);
        var diagnostic = EconomyFeatureEncoder.Encode(context, new(null), masked.FeatureCount, masked.MaskUpgradeContext);
        Assert.All(diagnostic.Skip(EconomyFeatureEncoder.SchedulingCount), value => Assert.Equal(0, value));
        Assert.Equal(masked.Score(a), masked.Score(b));
        Assert.True(active.Score(b) > active.Score(a));
        int evaluations = 0;
        EconomyNetworkOptimizer.Optimize(masked, settings with { Generations = 1, Population = 2, Workers = 1 },
            (model, token) =>
            {
                Assert.True(model.MaskUpgradeContext);
                Assert.Equal(model.Score(a), model.Score(b));
                evaluations++;
                return 1;
            });
        Assert.Equal(3, evaluations);
        string path = Path.GetTempFileName();
        try
        {
            masked.Save(path);
            var restored = NeuralEconomyModel.Load(path);
            Assert.True(restored.MaskUpgradeContext);
            Assert.Equal(masked.EncoderSchema, restored.EncoderSchema);
            Assert.Equal(masked.CopyWeights(), restored.CopyWeights());
            Assert.Equal(restored.Score(a), restored.Score(b));
            var historical = new NeuralEconomyModel(1, new double[EconomyFeatureEncoder.SchedulingCount + 2], 1729,
                EconomyFeatureEncoder.SchedulingCount);
            historical.Save(path);
            var loaded = NeuralEconomyModel.Load(path);
            Assert.Equal("economy-features-3", loaded.EncoderSchema);
            Assert.Equal(EconomyFeatureEncoder.SchedulingCount, loaded.FeatureCount);
            Assert.Equal(historical.CopyWeights(), loaded.CopyWeights());
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Creates legal choices between transport prerequisites and optional conversion upgrades.</summary>
    private static EconomyDecisionContext Context(int factoryLevel)
    {
        var original = Definitions();
        var definitions = new EconomyDefinitions(original.Products.Values.Select(product => product.Id switch
        {
            Tanker => product with { RequiredLevel = 2 },
            Station => product with { Upgradeable = true },
            _ => product,
        }), [new(40, 10, 65536), new(40, 10, 131072), new(40, 10, 196608)],
            original.TicksPerSecond, original.StepsPerSecond, original.ResourceScale, original.TankCapacity,
            original.MaximumQueueCount, original.Identity, original.Rules, original.Roles);
        var state = new EconomyObservation(100, 1000,
            [new(1, Headquarters, 0), new(2, Factory, factoryLevel), new(3, Station, 0), new(4, Research, 0), new(5, Extractor, 0)],
            new Dictionary<int, EconomyUnitCount> { [Tanker] = new(1) }, [], [new(1, 10000, 30, 5, false, 1)]);
        return new(state, definitions, new(2, 10, 1), new([], new(1, 2, 1)), new(0, [1]));
    }
}
