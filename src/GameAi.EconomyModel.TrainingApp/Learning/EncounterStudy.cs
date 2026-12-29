using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Models;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;
using GameCoreLib.Ai;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Fits only cached examples. Compares frozen models on known and new starts after selection.</summary>
internal static class EncounterStudy
{
    internal static readonly (int Spacing, int Vertical) FreshOffset = (11, 5);

    /// <summary>Loads the prior rejected candidate only for diagnosis. It is never a teacher or opponent.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.Parse(args, ["--output", "--data", "--prior", "--seconds"], "--output", "--data");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(Seconds(options)));
        string path = options["--output"];
        var source = NeonModelBundle.LoadEmbedded();
        var builds = NeonLeague.Register(source, source, source);
        var data = Import(options["--data"], source.Id, builds);
        ExperimentDirectory.Create(path);
        var fit = CombatStudy.Fit(path, data, source, null, limit.Token);
        var model = NeonModelBundle.Load(Path.Combine(path, "bundle.json"));
        PlayerAiCatalog.Register(new LeagueBot("trained", model));
        Write(path, "inputs.json", new { builds, source.Id, Candidate = model.Id, fit, Groups = Groups(data, source, model) });
        if (options.TryGetValue("--prior", out var previous))
        {
            var prior = NeonModelBundle.Load(previous);
            prior.ValidateComplete();
            PlayerAiCatalog.Register(new LeagueBot("prior", prior));
            Write(path, "prior.json", new { prior.Id });
            RemnantReview.Run(path, "prior", limit.Token);
        }
        RemnantReview.Run(path, "trained", limit.Token);
        var screen = Evaluate(path, "screen", NeonLeague.Schedule("screen"), limit.Token);
        var fresh = Evaluate(path, "fresh", Fresh(), limit.Token, FreshOffset);
        RemnantReview.Run(path, "trained", limit.Token, fresh: true);
        var reasons = Generation.Reasons(fit, screen).ToList();
        if (LeagueReport.Interval(fresh.Select(LeagueReport.Delta).ToArray()).Low <= 0 ||
            fresh.GroupBy(b => b.Case.Own).Any(g => g.Average(LeagueReport.Delta) < -.05))
            reasons.Add("fresh encounters inconclusive or regressed");
        if (reasons.Count == 0)
        {
            CombatContinuation.Replay(path, source, model.CombatModel!, limit.Token);
            if (Generation.CriticalRegression(path)) reasons.Add("tactical regression");
        }
        Write(path, "review.json", new { Candidate = model.Id, reasons, Decision = reasons.Count == 0
            ? "Require independent qualification" : "Keep embedded reference" });
    }

    /// <summary>Rejects mixed actor, engine and opponent identities. Analysis code can evolve independently.</summary>
    internal static Experience[] Import(string path, string controller, Dictionary<string, string> builds)
    {
        var identity = ExperienceStore.Read<EncounterStore.Identity>(Path.Combine(path, "encounters.json"));
        if (identity.Controller != controller || builds.Any(b => b.Key != nameof(NeonLeague) &&
            identity.Builds.GetValueOrDefault(b.Key) != b.Value))
            throw new InvalidDataException("Encounter actor, simulation or opponents changed.");
        var data = EncounterStore.Load(path, identity);
        if (data.Length == 0) throw new InvalidDataException("No measured comparisons.");
        if (!data.Any(e => e.Trial.Episode.MapFamily == 0) || !data.Any(e => e.Trial.Episode.MapFamily == 1))
            throw new InvalidDataException("Collect both training and validation comparisons before fitting.");
        return data;
    }

    /// <summary>Separates the training and validation reports, including the direction of each tactical error.</summary>
    private static object[] Groups(Experience[] data, NeonModelBundle source, NeonModelBundle candidate)
    {
        return data.GroupBy(x => (x.Trial.Episode.MapFamily, x.Trial.Episode.Faction)).Select(g =>
        {
            var trials = g.Select(x => x.Trial).ToArray();
            return (object)new { Family = g.Key.MapFamily, g.Key.Faction, Count = trials.Length,
                Starts = trials.DistinctBy(t => t.Episode.Seed).Count(), Reference = trials.Count(t => Correct(source, t)),
                Candidate = trials.Count(t => Correct(candidate, t)),
                Actions = trials.GroupBy(t => (t.Choices[t.Selected].Action, Other: t.Choices[t.Alternative!.Value].Action))
                    .Select(group => new { group.Key.Action, group.Key.Other, Count = group.Count(),
                        PreferredOriginal = group.Count(t => t.Preference > 0),
                        Reference = group.Count(t => Correct(source, t)), Candidate = group.Count(t => Correct(candidate, t)) }) };
        }).ToArray();

        /// <summary>Scores the policy in isolation from match-local feedback.</summary>
        static bool Correct(NeonModelBundle bundle, Trial trial) =>
            (bundle.CombatModel!.Score(trial.Choices[trial.Selected].Features) -
             bundle.CombatModel.Score(trial.Choices[trial.Alternative!.Value].Features)) * trial.Preference > 0;
    }

    /// <summary>Forms one independent 27-block round, with all nine faction pairs for each real opponent.</summary>
    internal static LeagueCase[] Fresh() => (from opponent in new[] { "argon", "helium", "previous" }
        from own in Factions from enemy in Factions select (opponent, own, enemy))
        .Select((c, i) => new LeagueCase(7100000 + i, c.own, c.enemy, c.opponent, 2, false,
            i % 2 == 0, i % 3 + 3, 10000, 800, true)).ToArray();

    /// <summary>Evaluates both sides against exactly the same frozen opponent, including self-play.</summary>
    internal static List<LeagueBlock> Evaluate(string path, string name, LeagueCase[] cases, CancellationToken token,
        (int Spacing, int Vertical)? offset = null)
    {
        var blocks = cases.AsParallel().AsOrdered().WithDegreeOfParallelism(4).WithCancellation(token).Select(item =>
        {
            var games = new List<LeagueGame>();
            foreach (bool swapped in new[] { false, true })
                foreach (bool challenger in new[] { swapped, !swapped })
                {
                    var game = NeonLeague.Play(item, swapped, challenger, "screen", token,
                        challenger ? "trained" : NeonPlayerAiFactory.FactoryId,
                        offset?.Spacing ?? 10, offset?.Vertical ?? 0);
                    if (game.Illegal > 0 || game.Failures > 0 || game.Conflict) throw new InvalidDataException("Unsafe screen.");
                    games.Add(game with { Times = [] });
                }
            var block = new LeagueBlock(item, games.ToArray());
            LeagueReport.Validate(item, block);
            return block;
        }).ToList();
        var interval = LeagueReport.Interval(blocks.Select(LeagueReport.Delta).ToArray());
        var delta = blocks.Average(LeagueReport.Delta);
        Write(path, name + ".json", new { delta, interval.Low, interval.High, Factions = blocks.GroupBy(b => b.Case.Own)
            .Select(g => new { Faction = g.Key, Delta = g.Average(LeagueReport.Delta) }), blocks });
        Console.WriteLine($"{name}: {blocks.Count} paired blocks, delta {delta:F4}, interval {interval.Low:F4} to {interval.High:F4}");
        return blocks;
    }
}
