using GameAi.BuildOrder;
using GameAi.EconomyModel;
using Xunit;
using static GameAi.EconomyModel.Tests.SearchFixture;

namespace GameAi.EconomyModel.Tests;

/// <summary>Checks the evolutionary build-order search and its final local optimization.</summary>
public sealed class SearchTests
{
    /// <summary>
    /// Requires a second power station and maximizes the resources left at the time limit; without oil the
    /// best strategy builds exactly one power station and nothing else. Steps count the start base, so
    /// the list names the power station twice.
    /// </summary>
    private static readonly EconomySearchConfiguration Thrifty = Configuration with
    {
        Scenarios = [Configuration.Scenarios[0] with { Sources = [new(0, 100)], MaximumTicks = 500 }],
        Objective = new()
        {
            Requirements = [new(EconomyMeasure.Buildings, 2, "PowerStation")],
            Terms = [new(EconomyMeasure.Resources, 1)],
        },
        Search = new()
        {
            Generations = 100,
            Parents = 4,
            Children = 8,
            Tokens = ["PowerStation", "VehicleFactory", "Tanker"]
        },
    };

    /// <summary>The evolution meets the requirement from a start that misses it, and the result keeps only the required step.</summary>
    [Fact]
    public void FindsKnownOptimum()
    {
        var result = BuildOrderSearch.Run(Thrifty, Definitions(), [Strategy(["VehicleFactory", "Tanker"])]);
        Assert.Equal(0.5, result.History[0].Best.Fulfillment);
        Assert.Equal([new(BuildStepKind.Building, Station), new(BuildStepKind.Building, Station)], result.Strategy.Steps);
        Assert.Empty(result.Strategy.Sustain);
        Assert.Equal(new EconomyObjectiveScore(1, 6000 - 30), result.Score);
        Assert.Equal(Thrifty.Search!.Generations + 1, result.History.Count);
        Assert.True(result.CacheHits > 0);
    }

    /// <summary>Without generations, the local optimization alone removes every entry that costs resources without need.</summary>
    [Fact]
    public void PolishRemovesSuperfluousEntries()
    {
        var search = Thrifty with
        {
            Search = Thrifty.Search! with
            {
                Generations = 0
            }
        };
        var result = BuildOrderSearch.Run(search, Definitions(), [Strategy(["PowerStation", "VehicleFactory", "PowerStation", "Tanker", "Wait", "12"], ["12"])]);
        Assert.Equal([new(BuildStepKind.Building, Station), new(BuildStepKind.Building, Station)], result.Strategy.Steps);
        Assert.Empty(result.Strategy.Sustain);
        Assert.Single(result.History);
    }

    /// <summary>Equal seeds give equal results despite parallel rating; a stagnating search stops early.</summary>
    [Fact]
    public void IsDeterministicAndStopsOnStagnation()
    {
        var search = Thrifty with
        {
            Search = Thrifty.Search! with
            {
                Generations = 1000,
                Stagnation = 5,
                Seed = 42
            }
        };
        BuildOrderSearchResult Run() => BuildOrderSearch.Run(search, Definitions(), [Strategy(["VehicleFactory", "Tanker"]), Strategy(["Tanker", "12"])]);
        var (first, second) = (Run(), Run());
        var catalog = search.BuildOrderBase(Definitions()).Catalog;
        Assert.Equal(BuildOrderFormat.Write(first.Strategy, catalog), BuildOrderFormat.Write(second.Strategy, catalog));
        Assert.Equal(first.History, second.History);
        Assert.Equal((first.Score, first.Evaluations, first.CacheHits), (second.Score, second.Evaluations, second.CacheHits));
        Assert.InRange(first.History.Count, 6, 1000);
        Assert.All(first.History.TakeLast(6), entry => Assert.Equal(first.History[^1].Best, entry.Best));
    }

    /// <summary>
    /// The progress describes the population consistently, the best score never drops, and a stagnating
    /// population is restarted without losing its best candidate.
    /// </summary>
    [Fact]
    public void ReportsPopulationAndRestarts()
    {
        var search = Thrifty with
        {
            Search = Thrifty.Search! with
            {
                Generations = 40,
                RestartAfter = 3,
                Seed = 9
            }
        };
        var result = BuildOrderSearch.Run(search, Definitions(), [Strategy(["VehicleFactory", "Tanker"])]);
        Assert.Equal(0, result.History[0].Restarts);
        Assert.True(result.History[^1].Restarts > 0);
        Assert.Contains(result.History, entry => entry.Diversity > 0);
        foreach (var (previous, entry) in result.History.Zip(result.History.Skip(1)))
        {
            Assert.True(entry.Best.CompareTo(previous.Best) >= 0);
            Assert.InRange(entry.Restarts, previous.Restarts, previous.Restarts + 1);
        }
        Assert.All(result.History, entry =>
        {
            Assert.True(entry.Worst.CompareTo(entry.Best) <= 0);
            Assert.InRange(entry.Mean.Fulfillment, entry.Worst.Fulfillment, entry.Best.Fulfillment);
            Assert.True(entry.Diversity >= 0);
        });
    }

    /// <summary>A configuration without search settings or a search without start strategies is rejected.</summary>
    [Fact]
    public void RejectsMissingSettingsAndStarts()
    {
        Assert.Throws<ArgumentException>(() => BuildOrderSearch.Run(Thrifty with { Search = null }, Definitions(), [Strategy(["Tanker"])]));
        Assert.Throws<ArgumentException>(() => BuildOrderSearch.Run(Thrifty, Definitions(), []));
    }

    /// <summary>Cancellation after a completed generation leaves a rated, serializable best candidate.</summary>
    [Fact]
    public void ReportsBestCandidateBeforeCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        BuildOrderSearchCheckpoint? latest = null;
        BuildOrderSearchProgress? progress = null;
        Assert.Throws<OperationCanceledException>(() => BuildOrderSearch.Run(Thrifty, Definitions(),
            [Strategy(["VehicleFactory", "Tanker"])],
            entry =>
            {
                progress = entry;
                cancellation.Cancel();
            }, cancellation.Token, checkpoint => latest = checkpoint));

        Assert.NotNull(latest);
        Assert.Equal(0, progress!.Generation);
        Assert.Equal(progress.Best, latest.Score);
        Assert.Equal(progress.Evaluations, latest.Evaluations);
        var catalog = Thrifty.BuildOrderBase(Definitions()).Catalog;
        Assert.Contains("build-order-2", BuildOrderFormat.Write(latest.Strategy, catalog));
    }
}
