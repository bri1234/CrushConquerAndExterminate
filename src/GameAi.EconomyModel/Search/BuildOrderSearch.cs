using System.Runtime.ExceptionServices;
using GameAi.BuildOrder;

namespace GameAi.EconomyModel;

/// <summary>
/// Searches a build order for the objective of a search configuration with a (μ+λ) evolution, followed
/// by a local optimization of the best strategy. Parents are chosen by tournament, children arise by
/// crossover and adaptive mutation, and a stagnating population is partly replaced by a soft restart.
/// Candidates are rated in parallel and cached by their normalized form; the random sequence runs only
/// on the calling thread, so one seed always gives the same result.
/// </summary>
public sealed class BuildOrderSearch
{
    /// <summary>Number of consecutive mutations that create one candidate of a soft restart.</summary>
    private const int RestartMutations = 5;

    private readonly EconomySearchConfiguration _configuration;
    private readonly EconomyDefinitions _definitions;
    private readonly BuildOrderCatalog _catalog;
    private readonly CancellationToken _cancellationToken;
    private readonly Dictionary<string, EconomyObjectiveScore> _cache = [];
    private int _evaluations, _cacheHits;

    /// <summary>Creates the rating state of one search.</summary>
    private BuildOrderSearch(EconomySearchConfiguration configuration, EconomyDefinitions definitions, BuildOrderCatalog catalog,
        CancellationToken cancellationToken)
    {
        _configuration = configuration;
        _definitions = definitions;
        _catalog = catalog;
        _cancellationToken = cancellationToken;
    }

    /// <summary>
    /// Runs the search from one or more start strategies, which are read against the catalog of
    /// <see cref="EconomySearchConfiguration.BuildOrderBase"/>. Each generation creates λ children from
    /// tournament-selected parents, a share of them by crossover, and mutates every child; parents and
    /// children are ranked together and the best μ survive, a child ranking before an equally rated parent.
    /// A mutation succeeds when its child is new and survives. Reports every generation and its best
    /// fully rated candidate to the callbacks, including generation zero and the final local improvement.
    /// </summary>
    public static BuildOrderSearchResult Run(EconomySearchConfiguration configuration, EconomyDefinitions definitions,
        IEnumerable<BuildOrderStrategy> starts, Action<BuildOrderSearchProgress>? progress = null, CancellationToken cancellationToken = default,
        Action<BuildOrderSearchCheckpoint>? checkpoint = null)
    {
        configuration.Validate(definitions);
        var settings = configuration.Search ?? throw new ArgumentException("The search configuration has no search settings.");
        var (catalog, initial) = configuration.BuildOrderBase(definitions);
        var search = new BuildOrderSearch(configuration, definitions, catalog, cancellationToken);
        var random = new Random(settings.Seed);
        var mutator = new BuildOrderMutator(settings, catalog, initial, random);
        var population = Select(search.Evaluate(starts.Select(mutator.Normalize).ToArray()), settings.Parents);
        if (population.Count == 0)
        {
            throw new ArgumentException("A search needs at least one start strategy.");
        }

        var history = new List<BuildOrderSearchProgress>();
        int unchanged = 0, sinceRestart = 0, restarts = 0;
        void Report(int generation)
        {
            var entry = Describe(generation, population, restarts, search._evaluations, search._cacheHits);
            history.Add(entry);
            checkpoint?.Invoke(new BuildOrderSearchCheckpoint(population[0].Strategy, population[0].Score,
                search._evaluations, search._cacheHits));
            progress?.Invoke(entry);
        }
        Report(0);
        for (int generation = 1; generation <= settings.Generations && !(unchanged >= settings.Stagnation); generation++)
        {
            var best = population[0].Score;
            var parents = population.Select(c => c.Key).ToHashSet();
            var mutations = new BuildOrderMutation[settings.Children];
            for (int i = 0; i < mutations.Length; i++)
            {
                var parent = Tournament(population, settings.TournamentSize, random).Strategy;
                if (random.NextDouble() < settings.CrossoverRate)
                {
                    parent = mutator.Crossover(parent, Tournament(population, settings.TournamentSize, random).Strategy);
                }

                mutations[i] = mutator.Mutate(parent);
            }
            var children = search.Evaluate(mutations.Select(m => m.Strategy).ToArray());
            population = Select(children.Concat(population), settings.Parents);
            var survivors = population.Select(c => c.Key).ToHashSet();
            for (int i = 0; i < children.Length; i++)
            {
                mutator.Record(mutations[i], !parents.Contains(children[i].Key) && survivors.Contains(children[i].Key));
            }

            bool improved = population[0].Score.CompareTo(best) > 0;
            unchanged = improved ? 0 : unchanged + 1;
            sinceRestart = improved ? 0 : sinceRestart + 1;
            if (sinceRestart >= settings.RestartAfter)
            {
                population = search.Restart(population, mutator, random, settings.Parents);
                sinceRestart = 0;
                restarts++;
            }
            Report(generation);
        }
        var result = search.Polish(population[0], mutator);
        checkpoint?.Invoke(new BuildOrderSearchCheckpoint(result.Strategy, result.Score, search._evaluations, search._cacheHits));
        return new(result.Strategy, result.Score, history, search._evaluations, search._cacheHits);
    }

    /// <summary>
    /// Improves a candidate by single changes until none helps: takes the best neighbour when it rates
    /// better, or rates equally and has fewer entries. Every accepted change raises the score or shortens
    /// the strategy, so the loop ends.
    /// </summary>
    private Candidate Polish(Candidate current, BuildOrderMutator mutator)
    {
        while (true)
        {
            var best = Evaluate(mutator.Neighbours(current.Strategy)).Where(c => c.Key != current.Key)
                .OrderByDescending(c => c.Score).ThenBy(c => Size(c.Strategy)).FirstOrDefault();
            if (best is null)
            {
                return current;
            }

            int comparison = best.Score.CompareTo(current.Score);
            if (comparison < 0 || comparison == 0 && Size(best.Strategy) >= Size(current.Strategy))
            {
                return current;
            }

            current = best;
        }
    }

    /// <summary>
    /// Keeps the better half of a population and replaces the rest by candidates that arise from randomly
    /// chosen kept ones by <see cref="RestartMutations"/> consecutive mutations, which are not recorded.
    /// </summary>
    private List<Candidate> Restart(List<Candidate> population, BuildOrderMutator mutator, Random random, int count)
    {
        int keep = population.Count - population.Count / 2;
        var fresh = new BuildOrderStrategy[population.Count - keep];
        for (int i = 0; i < fresh.Length; i++)
        {
            var strategy = population[random.Next(keep)].Strategy;
            for (int j = 0; j < RestartMutations; j++)
            {
                strategy = mutator.Mutate(strategy).Strategy;
            }

            fresh[i] = strategy;
        }
        return Select(population.Take(keep).Concat(Evaluate(fresh)), count);
    }

    /// <summary>Draws candidates of the best-first population uniformly with replacement and returns the best of them.</summary>
    private static Candidate Tournament(List<Candidate> population, int size, Random random)
    {
        int index = random.Next(population.Count);
        for (int i = 1; i < size; i++)
        {
            index = Math.Min(index, random.Next(population.Count));
        }

        return population[index];
    }

    /// <summary>Summarizes the best-first population after a generation.</summary>
    private static BuildOrderSearchProgress Describe(int generation, List<Candidate> population, int restarts, int evaluations, int cacheHits)
    {
        var mean = new EconomyObjectiveScore(population.Average(c => c.Score.Fulfillment), population.Average(c => c.Score.Value));
        var best = population[0].Strategy.Steps;
        double diversity = population.Count < 2 ? 0 : population.Skip(1).Average(c => EditDistance(best, c.Strategy.Steps));
        return new(generation, population[0].Score, mean, population[^1].Score, diversity, restarts, evaluations, cacheHits);
    }

    /// <summary>Counts the insertions, deletions and replacements that turn one entry list into the other (Levenshtein distance).</summary>
    private static int EditDistance(IReadOnlyList<BuildStep> first, IReadOnlyList<BuildStep> second)
    {
        var previous = Enumerable.Range(0, second.Count + 1).ToArray();
        var current = new int[second.Count + 1];
        for (int i = 1; i <= first.Count; i++)
        {
            current[0] = i;
            for (int j = 1; j <= second.Count; j++)
            {
                current[j] = Math.Min(Math.Min(previous[j], current[j - 1]) + 1, previous[j - 1] + (first[i - 1] == second[j - 1] ? 0 : 1));
            }

            (previous, current) = (current, previous);
        }
        return previous[second.Count];
    }

    /// <summary>Rates normalized strategies, simulating those not yet cached in parallel.</summary>
    private Candidate[] Evaluate(IReadOnlyList<BuildOrderStrategy> strategies)
    {
        var keyed = strategies.Select(s => (Strategy: s, Key: BuildOrderFormat.Write(s, _catalog))).ToArray();
        var missing = keyed.DistinctBy(k => k.Key).Where(k => !_cache.ContainsKey(k.Key)).ToArray();
        var scores = new EconomyObjectiveScore[missing.Length];
        try
        {
            Parallel.For(0, missing.Length, new ParallelOptions { CancellationToken = _cancellationToken }, i =>
                scores[i] = _configuration.Evaluate(_definitions, () => new BuildOrderEconomyPolicy(missing[i].Strategy), _cancellationToken));
        }
        catch (AggregateException error)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            ExceptionDispatchInfo.Throw(error.InnerExceptions[0]);
        }
        for (int i = 0; i < missing.Length; i++)
        {
            _cache.Add(missing[i].Key, scores[i]);
        }

        _evaluations += missing.Length;
        _cacheHits += keyed.Length - missing.Length;
        return keyed.Select(k => new Candidate(k.Strategy, k.Key, _cache[k.Key])).ToArray();
    }

    /// <summary>Keeps the best distinct candidates; the stable sort keeps earlier candidates first among equal scores.</summary>
    private static List<Candidate> Select(IEnumerable<Candidate> candidates, int count) =>
        candidates.DistinctBy(c => c.Key).OrderByDescending(c => c.Score).Take(count).ToList();

    /// <summary>Counts the entries of the step and sustain lists.</summary>
    private static int Size(BuildOrderStrategy strategy) => strategy.Steps.Count + strategy.Sustain.Count;

    /// <summary>One rated, normalized strategy and its cache key.</summary>
    private sealed record Candidate(BuildOrderStrategy Strategy, string Key, EconomyObjectiveScore Score);
}
