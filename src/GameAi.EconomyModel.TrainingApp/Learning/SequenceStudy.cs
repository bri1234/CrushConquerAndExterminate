using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameCoreLib.Ai;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Evaluates a frozen sequence policy on both paired games and previously successful skills.</summary>
internal static class SequenceStudy
{
    /// <summary>All model decisions precede the four screening rounds and tactical replay.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.Parse(args, ["--data", "--output", "--seconds"], "--data", "--output");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(Seconds(options)));
        token = limit.Token;
        string path = options["--output"];
        var source = NeonModelBundle.LoadEmbedded();
        var identity = new EncounterStore.Identity(source.Id, NeonLeague.Register(source, source, source));
        var pairs = SequenceStore.Load(options["--data"], identity);
        ExperimentDirectory.Create(path);
        Write(path, "identity.json", identity);
        var rehearsal = TacticalRetention.Collect(path, source, token);
        var (fit, retained) = SequenceFit.Fit(path, pairs, rehearsal, source, token);
        var model = NeonModelBundle.Load(Path.Combine(path, "bundle.json"));
        PlayerAiCatalog.Register(new LeagueBot("trained", model));
        var screen = EncounterStudy.Evaluate(path, "screen", NeonLeague.Schedule("screen"), token);
        var reasons = Generation.Reasons(fit, screen).ToList();
        if (!retained) reasons.Add("opening or follow-up validation regression");
        Check("fresh", EncounterStudy.Fresh(), EncounterStudy.FreshOffset);
        Check("diagonal", NewCases(), (12, -4));
        Check("offset", NewCases().Select(c => c with { Seed = c.Seed + 100000 }).ToArray(), (10, 4));

        // The unprotected control uses the same seed and examples and cannot replace the selected checkpoint.
        string directory = Path.Combine(path, "control");
        Directory.CreateDirectory(directory);
        var raw = NeuralCombatModel.Load(Path.Combine(path, $"raw-{model.CombatModel!.Seed}.json"));
        CombatContinuation.Save(directory, source, raw);
        var control = NeonModelBundle.Load(Path.Combine(directory, "bundle.json"));
        CombatContinuation.Replay(path, source, model.CombatModel, token, control);
        if (Generation.CriticalRegression(path)) reasons.Add("tactical regression");
        Write(path, "review.json", new { Reference = source.Id, Candidate = model.Id, Control = control.Id, reasons,
            Decision = reasons.Count == 0 ? "Require independent qualification" : "Keep embedded reference" });

        /// <summary>Requires positive paired evidence and protects each faction from a substantial regression.</summary>
        void Check(string name, LeagueCase[] cases, (int Spacing, int Vertical) offset)
        {
            var blocks = EncounterStudy.Evaluate(path, name, cases, token, offset);
            if (LeagueReport.Interval(blocks.Select(LeagueReport.Delta).ToArray()).Low <= 0 ||
                blocks.GroupBy(b => b.Case.Own).Any(g => g.Average(LeagueReport.Delta) < -.05))
                reasons.Add(name + " inconclusive or regressed");
        }
    }

    /// <summary>New geometry and seeds with technology balanced for each opposing faction across opponents.</summary>
    internal static LeagueCase[] NewCases() => EncounterStudy.Fresh().Select((c, i) => c with
        { Seed = 7500000 + i, Tech = 3 + (i + i / 3 + i / 9) % 3, Fog = !c.Fog }).ToArray();
}
