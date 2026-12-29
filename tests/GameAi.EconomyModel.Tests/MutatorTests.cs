using GameAi.BuildOrder;
using GameAi.EconomyModel;
using Xunit;
using static GameAi.EconomyModel.Tests.SearchFixture;

namespace GameAi.EconomyModel.Tests;

/// <summary>Checks the search settings, the common build-order base of a search and the mutation of build orders.</summary>
public sealed class MutatorTests
{
    /// <summary>Tokens resolve to steps; invalid settings, tokens that can never be built and diverging bases are rejected.</summary>
    [Fact]
    public void ResolvesAndRejectsSettings()
    {
        Configuration.Validate(Definitions());
        var (catalog, initial) = Configuration.BuildOrderBase(Definitions());
        Assert.Equal([new(BuildStepKind.Building, Station), new(BuildStepKind.Building, Factory), new(BuildStepKind.Unit, Tanker),
            new(BuildStepKind.Extractor, Extractor), new(BuildStepKind.Upgrade, Factory), new(BuildStepKind.Unit, Unit)],
            Configuration.Search!.Resolve(catalog, initial));
        BuildOrderSearchSettings[] invalid =
        [
            new() { Tokens = [] }, new() { Tokens = ["Wait"] }, new() { Tokens = ["Unknown"] }, new() { Tokens = ["13"] },
            new() { Tokens = ["12"], Parents = 0 }, new() { Tokens = ["12"], Stagnation = 0 }, new() { Tokens = ["12"], CreditStep = -1 },
            new() { Tokens = ["12"], TournamentSize = 0 }, new() { Tokens = ["12"], CrossoverRate = -0.1 }, new() { Tokens = ["12"], CrossoverRate = 1.5 },
            new() { Tokens = ["12"], CrossoverRate = double.NaN }, new() { Tokens = ["12"], RestartAfter = 0 },
        ];
        foreach (var settings in invalid)
        {
            Assert.Throws<ArgumentException>(() => (Configuration with { Search = settings }).Validate(Definitions()));
        }

        var diverging = Configuration with
        {
            Scenarios = [Configuration.Scenarios[0] with { Buildings = [new(Headquarters)] }, Configuration.Scenarios[0] with { Buildings = [new(Headquarters), new(Factory)] }],
        };
        Assert.Throws<ArgumentException>(() => diverging.Validate(Definitions()));
        (diverging with
        {
            Search = null
        }).Validate(Definitions());
    }

    /// <summary>Every mutation gives a normalized build order within the step limit, and the mutations explore many variants.</summary>
    [Fact]
    public void MutationsStayNormalized()
    {
        var (catalog, initial) = Configuration.BuildOrderBase(Definitions());
        var mutator = new BuildOrderMutator(Configuration.Search!, catalog, initial, new Random(7));
        var start = mutator.Normalize(Strategy(["VehicleFactory", "Tanker", "Wait", "12"], ["12"]));
        var seen = new HashSet<string>();
        var strategy = start;
        for (int i = 0; i < 2000; i++)
        {
            strategy = i % 50 == 0 ? start : mutator.Mutate(strategy).Strategy;
            Assert.Empty(BuildOrderValidator.Validate(strategy, catalog, initial).Diagnostics);
            Assert.InRange(strategy.Steps.Count(e => e.IsStep), 0, Configuration.Search!.MaximumSteps);
            seen.Add(BuildOrderFormat.Write(strategy, catalog));
        }
        Assert.True(seen.Count > 500, $"Only {seen.Count} variants.");
        foreach (var kind in new[] { BuildStepKind.Wait, BuildStepKind.Credit, BuildStepKind.Limit, BuildStepKind.Upgrade, BuildStepKind.Extractor })
        {
            Assert.Contains(seen, text => BuildOrderFormat.Read(text, catalog).Steps.Any(e => e.Kind == kind));
        }
    }

    /// <summary>
    /// Upgrades leave mutations and neighbours with explicit levels, and changes reach higher levels and
    /// further buildings; an upgrade of two factories inserts both factories before it.
    /// </summary>
    [Fact]
    public void UpgradesChangeLevelAndBuildings()
    {
        var configuration = Configuration with
        {
            Scenarios = [Configuration.Scenarios[0] with { MaximumTechnologyLevel = 2 }]
        };
        var (catalog, initial) = configuration.BuildOrderBase(Definitions());
        var mutator = new BuildOrderMutator(configuration.Search!, catalog, initial, new Random(9));
        var start = mutator.Normalize(Strategy(["Upgrade:VehicleFactory", "Tanker"]));
        var children = Enumerable.Range(0, 1000).Select(_ => mutator.Mutate(start).Strategy).Concat(mutator.Neighbours(start)).ToArray();
        Assert.All(children, child => Assert.Empty(BuildOrderValidator.Validate(child, catalog, initial).Diagnostics));
        var upgrades = children.SelectMany(c => c.Steps).Where(e => e.Kind == BuildStepKind.Upgrade).ToArray();
        Assert.All(upgrades, e => Assert.True(e.TargetCount > 0));
        Assert.Contains(upgrades, e => e is { Value: Factory, TargetCount: 1, Buildings: 2 });
        Assert.Contains(upgrades, e => e is { Value: Factory, TargetCount: 2, Buildings: 1 });
        var twoFactories = mutator.Normalize(new([new(BuildStepKind.Upgrade, Factory, 1, Buildings: 2)], [], 0, 1));
        Assert.Equal([new(BuildStepKind.Building, Factory, 2), new(BuildStepKind.Building, Research), new(BuildStepKind.Upgrade, Factory, 1, Buildings: 2)],
            twoFactories.Steps);
    }

    /// <summary>Equal seeds give equal sequences of mutations, recorded successes and crossovers.</summary>
    [Fact]
    public void EqualSeedsMutateEqually()
    {
        var (catalog, initial) = Configuration.BuildOrderBase(Definitions());
        var partner = Strategy(["PowerStation", "Wait", "VehicleFactory"], ["12"]);
        string[] Walk()
        {
            var mutator = new BuildOrderMutator(Configuration.Search!, catalog, initial, new Random(3));
            var strategy = Strategy(["Tanker"], []);
            return Enumerable.Range(0, 200).Select(i =>
            {
                var mutation = mutator.Mutate(i % 3 == 0 ? mutator.Crossover(strategy, partner) : strategy);
                mutator.Record(mutation, i % 2 == 0);
                return BuildOrderFormat.Write(strategy = mutation.Strategy, catalog);
            }).ToArray();
        }
        Assert.Equal(Walk(), Walk());
    }

    /// <summary>Crossovers are normalized, join the head of one parent with the tail of the other and inherit the sustain list of either.</summary>
    [Fact]
    public void CrossoverCombinesParents()
    {
        var (catalog, initial) = Configuration.BuildOrderBase(Definitions());
        var mutator = new BuildOrderMutator(Configuration.Search!, catalog, initial, new Random(5));
        var first = mutator.Normalize(Strategy(["VehicleFactory", "Tanker", "Tanker"], ["12"]));
        var second = mutator.Normalize(Strategy(["PowerStation", "Wait", "PowerStation"]));
        var children = Enumerable.Range(0, 500).Select(_ => mutator.Crossover(first, second)).ToArray();
        Assert.All(children, child => Assert.Empty(BuildOrderValidator.Validate(child, catalog, initial).Diagnostics));
        Assert.Contains(children, c => c.Steps.Any(e => e.Kind == BuildStepKind.Unit) && c.Steps.Any(e => e.Kind == BuildStepKind.Wait));
        Assert.Contains(children, c => c.Steps.Count == 0);
        Assert.Contains(children, c => c.Sustain.SequenceEqual([Unit]));
        Assert.Contains(children, c => c.Sustain.Count == 0);
    }

    /// <summary>An operation whose mutations always succeed is chosen at least three times as often as a uniform choice would.</summary>
    [Fact]
    public void SuccessfulOperationsAreChosenMoreOften()
    {
        var (catalog, initial) = Configuration.BuildOrderBase(Definitions());
        var mutator = new BuildOrderMutator(Configuration.Search!, catalog, initial, new Random(11));
        var start = mutator.Normalize(Strategy(["VehicleFactory", "Tanker", "Wait", "12"], ["12"]));
        int chosen = 0, total = 0;
        for (int i = 0; i < 3000; i++)
        {
            var mutation = mutator.Mutate(start);
            mutator.Record(mutation, mutation.Operations.Contains(BuildOrderMutationOperation.InsertWait));
            if (i < 2000)
            {
                continue;
            }

            chosen += mutation.Operations.Count(o => o == BuildOrderMutationOperation.InsertWait);
            total += mutation.Operations.Count;
        }
        double uniform = 1.0 / Enum.GetValues<BuildOrderMutationOperation>().Length;
        Assert.True(chosen > 3 * uniform * total, $"InsertWait was chosen {chosen} of {total} times.");
    }

    /// <summary>Steps are cut at the end; the producer of a sustained unit is inserted again after the cut.</summary>
    [Fact]
    public void NormalizeCutsAtMaximumSteps()
    {
        var (catalog, initial) = Configuration.BuildOrderBase(Definitions());
        BuildOrderStrategy Cut(int maximum, string[] sustain) =>
            new BuildOrderMutator(Configuration.Search! with
            {
                MaximumSteps = maximum
            }, catalog, initial, new Random(1))
                .Normalize(Strategy(["PowerStation", "VehicleFactory", "Tanker", "Tanker", "Wait", "12"], sustain));
        Assert.Equal([new(BuildStepKind.Building, Station), new(BuildStepKind.Building, Factory), new(BuildStepKind.Unit, Tanker)], Cut(3, []).Steps);
        var sustained = Cut(1, ["12"]);
        Assert.Equal([new(BuildStepKind.Building, Factory)], sustained.Steps);
        Assert.Equal([Unit], sustained.Sustain);
    }
}
