using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Managers.Strategy;
using GameAi.AiBotNeon.Models;
using GameCoreLib.Ai;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Trains on ordinary land games with production, varying sides and three distinct opponents.</summary>
internal static class CampaignStudy
{
    /// <summary>Output gains for additional tanh units. All other learned weights remain fixed.</summary>
    internal sealed record Gains(double Assemble, double Economy, double Vehicles, double Infantry, double Support, double Motorized = 0);

    /// <summary>Evaluator-only totals. Unfinished games have a bounded material tiebreaker for training only.</summary>
    internal sealed record Result(int Seed, bool Swapped, string Actor, double? Outcome, int Ticks,
        int OwnHealth, int EnemyHealth, int OwnBuildings, int EnemyBuildings, int Damage, int Kills, int Losses,
        Dictionary<CompositionAction, int> Plans, ulong Hash)
    {
        public double Fitness => Outcome ?? .5 + .2 * (OwnHealth - EnemyHealth) / (OwnHealth + EnemyHealth + 1.0)
            + .2 * (OwnBuildings - EnemyBuildings) / (OwnBuildings + EnemyBuildings + 1.0);
    }

    /// <summary>Balanced round with a new seed, resources and fog pattern for each matchup.</summary>
    internal static LeagueCase[] Schedule() => FieldStudy.Schedule().Select((c, i) => c with
        { Seed = 8300000 + i, Family = 1, Ticks = 18000, Resources = 14000, Fog = i % 2 == 1 }).ToArray();

    /// <summary>Creates a complete six-policy bundle, retaining the preceding combat checkpoint as the control.</summary>
    internal static NeonModelBundle Build(string directory, NeonModelBundle source, Gains gains)
    {
        Directory.CreateDirectory(directory);
        var combat = source.CombatModel!;
        var composition = source.CompositionModel!;
        if (gains.Assemble != 0 || gains.Economy != 0)
        {
            int width = combat.HiddenUnits + 4;
            var w = NeonWideModels.Widen(combat.CopyWeights(), combat.HiddenUnits, width, 19001);
            int next = combat.HiddenUnits;
            // Learn whether to wait for reinforcements, and how much to value observed production and oil.
            Add(w, width, next++, gains.Assemble, -7, ((int)CombatAction.Gather, 11),
                (CombatFeatures.GroupSize, -16), (CombatFeatures.NearbyEnemyShare, -8));
            Add(w, width, next++, gains.Economy, -17, ((int)CombatAction.AttackStructure, 14),
                (CombatFeatures.EconomicTarget, 5), (CombatFeatures.NearbyEnemyShare, -3));
            Add(w, width, next++, gains.Economy, -17, ((int)CombatAction.AttackUnit, 14),
                (CombatFeatures.EconomicTarget, 5), (CombatFeatures.NearbyEnemyShare, -3));
            Add(w, width, next, gains.Assemble, -16, ((int)CombatAction.Defend, 14),
                (CombatFeatures.ThreatensHome, 5), (CombatFeatures.TravelDistance, -6));
            combat = new(width, w, 19001);
        }
        CombatContinuation.Save(directory, source, combat);
        if (gains.Vehicles != 0 || gains.Infantry != 0 || gains.Support != 0 || gains.Motorized != 0)
        {
            int width = composition.HiddenUnits + (gains.Motorized == 0 ? 3 : 4);
            var w = NeonWideModels.Widen(composition.CopyWeights(), composition.HiddenUnits, width, 19002);
            // NN4 encodes vehicle quantity, secondary infantry and aircraft at 57, 56 and 67.
            Add(w, width, composition.HiddenUnits, gains.Vehicles, -2, (57, 7), (71, 2), (58, -1));
            Add(w, width, composition.HiddenUnits + 1, gains.Infantry, -2, (56, 7), (58, -1));
            Add(w, width, composition.HiddenUnits + 2, gains.Support, -2, (67, 8), (72, -4));
            if (gains.Motorized != 0)
            {
                // Prefer feasible all-vehicle plans, reducing their score as demand exceeds free funds.
                Add(w, width, composition.HiddenUnits + 3, gains.Motorized, -5, (53, 10), (55, -22),
                    (58, -4), (61, 2), (70, -5));
            }
            new NeuralCompositionModel(width, w, 19002, composition.Motorized || gains.Motorized != 0)
                .Save(Path.Combine(directory, "composition.json"));
            NeonWideModels.Manifest(directory);
        }
        return NeonModelBundle.Load(Path.Combine(directory, "bundle.json"));
    }

    /// <summary>Sets a single new neuron without modifying the original encoder or changing the input schema.</summary>
    private static void Add(double[] w, int width, int index, double gain, double bias, params (int Input, double Weight)[] terms)
    {
        int stride = w.Length / width - 1;
        int offset = index * stride;
        Array.Clear(w, offset, stride);
        foreach (var t in terms) w[offset + t.Input] = t.Weight;
        w[offset + stride - 1] = bias;
        w[width * stride + index] = gain / 2;
    }

    /// <summary>Checks each complete result against the frozen manifest before selection or reuse.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.Parse(args, ["--output", "--bundle", "--seconds", "--mode"], "--output", "--bundle");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(Seconds(options)));
        var reference = NeonModelBundle.LoadEmbedded();
        var parent = NeonModelBundle.Load(options["--bundle"]);
        parent.ValidateComplete();
        string path = options["--output"];
        var builds = NeonLeague.Register(reference, reference, reference);
        var cases = Schedule();
        Gains[] population = [new(0, 0, 0, 0, 0), new(14, 0, 0, 0, 0), new(0, 20, 0, 0, 0),
            new(0, 0, 18, 0, 0), new(0, 0, 0, 18, 0), new(0, 0, 0, 0, 22),
            new(12, 16, 16, 0, 0), new(12, 16, 0, 16, 0)];
        population = options.GetValueOrDefault("--mode", "standard") switch
        {
            "standard" => population,
            "motorized" => [population[0], new(0, 0, 0, 0, 0, 28), new(0, 0, 0, 0, 0, 60),
                new(12, 12, 0, 0, 0, 48)],
            _ => throw new ArgumentException("Expected standard or motorized.")
        };
        string identity = ExperienceStore.Digest(new { builds, cases, population, reference.Id, Parent = parent.Id });
        Directory.CreateDirectory(path);
        string manifest = Path.Combine(path, "identity.json");
        if (File.Exists(manifest))
        {
            if (ExperienceStore.Read<string>(manifest) != identity) throw new InvalidDataException("Campaign changed.");
        }
        else
        {
            if (Directory.EnumerateFileSystemEntries(path).Any()) throw new InvalidDataException("Unrelated directory.");
            ExperienceStore.Save(manifest, identity);
            Write(path, "settings.json", new { builds, cases, population, reference.Id, Parent = parent.Id });
        }
        var actors = population.Select((g, i) => Build(Path.Combine(path, $"policy-{i}"), parent, g)).ToArray();
        for (int i = 0; i < actors.Length; i++)
            PlayerAiCatalog.Register(new LeagueBot($"policy-{i}", actors[i]));

        var jobs = from item in cases from i in Enumerable.Range(0, population.Length) select (item, i);
        var rows = jobs.AsParallel().AsOrdered().WithDegreeOfParallelism(4).WithCancellation(limit.Token).Select(job =>
        {
            var (item, i) = job;
            bool swapped = item.Seed % 2 == 1;
            string file = Path.Combine(path, $"game-{item.Seed}-{i}.json");
            if (!File.Exists(file))
            {
                var trace = new LeagueObserver();
                var match = NeonLeague.Create(item, swapped, $"policy-{i}", trace);
                var plans = new Dictionary<CompositionAction, int>();
                DecisionTrials.Manager<StrategyManager>(match).Composition!.DecisionObserver = (_, menu, selected) =>
                {
                    var action = menu[selected].Action;
                    plans[action] = plans.GetValueOrDefault(action) + 1;
                };
                Advance(match, item.Ticks, limit.Token);
                var end = match.CreateResult();
                if (trace.Conflict || trace.Illegal != 0 || end.AiFailures.Count != 0)
                    throw new InvalidDataException($"Unsafe training game {item.Seed}/{i}: {trace.Violation}");
                var position = DecisionTrials.Read(match);
                var result = new Result(item.Seed, swapped, actors[i].Id, position.Outcome, position.Tick,
                    position.OwnHealth, position.EnemyHealth, position.Buildings, position.EnemyBuildings, trace.Damage,
                    position.Kills, position.Losses, plans, end.StateHash);
                ExperienceStore.Save(file, result);
                Console.WriteLine($"{item.Seed}/{i}: {position.Outcome} {result.Fitness:F3}");
            }
            var row = ExperienceStore.Read<Result>(file);
            if (row.Seed != item.Seed || row.Actor != actors[i].Id || row.Swapped != swapped ||
                row.Ticks > item.Ticks || row.Outcome == null && row.Ticks != item.Ticks)
                throw new InvalidDataException("Campaign result mismatch.");
            return (i, row);
        }).ToArray();
        var ranking = rows.GroupBy(r => r.i).Select(g => new { Index = g.Key, Model = actors[g.Key].Id,
            Fitness = g.Average(r => r.row.Fitness), Wins = g.Count(r => r.row.Outcome == 1),
            Losses = g.Count(r => r.row.Outcome == 0) }).OrderByDescending(r => r.Fitness).ToArray();
        var selected = ranking.First();
        Build(Path.Combine(path, "selected"), parent, population[selected.Index]);
        Write(path, "selection.json", new { selected, ranking });
        Console.WriteLine(selected);
    }
}
