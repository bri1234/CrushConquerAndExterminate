using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameCoreLib.Multiplayer.Lobby;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Checks a frozen campaign checkpoint outside its training games, including hidden state and restoration.</summary>
internal static class CampaignReview
{
    /// <summary>Reports the unchanged checkpoint identity before running the screens. Never promotes a model.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.Parse(args, ["--output", "--bundle", "--seconds"], "--output", "--bundle");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(Seconds(options)));
        token = limit.Token;
        string path = options["--output"];
        var reference = NeonModelBundle.LoadEmbedded();
        var candidate = NeonModelBundle.Load(options["--bundle"]);
        candidate.ValidateComplete();
        ExperimentDirectory.Create(path);
        CombatContinuation.Save(path, candidate, candidate.CombatModel!);
        if (NeonModelBundle.Load(Path.Combine(path, "bundle.json")).Id != candidate.Id)
            throw new InvalidDataException("Candidate changed on export.");
        var builds = NeonLeague.Register(reference, reference, reference);
        GameCoreLib.Ai.PlayerAiCatalog.Register(new LeagueBot("trained", candidate));
        Write(path, "inputs.json", new { builds, Reference = reference.Id, Candidate = candidate.Id });
        foreach (var faction in Factions)
        {
            var episode = new CombatEpisode("opening", faction, 8400000 + Array.IndexOf(Factions, faction), 5600, 1);
            DecisionTrials.VerifyFog(episode with { Kind = "attack" }, token, actor: "trained");
            var trace = new LearningTrace();
            var game = Start(episode, trace, MultiplayerFogOfWarMode.LineOfSight, actor: "trained");
            Advance(game, 4800, token);
            var restore = game.CaptureFork();
            trace.Reset();
            Advance(game, episode.MaximumTicks, token);
            var expected = game.CreateResult();
            string orders = trace.Digest();
            var resumed = restore(trace);
            trace.Reset();
            Advance(resumed, episode.MaximumTicks, token);
            var actual = resumed.CreateResult();
            if (actual.AiFailures.Count != 0 || expected.AiFailures.Count != 0 || expected.StateHash != actual.StateHash ||
                trace.Digest() != orders || !trace.Decisions.Any(d => d.AcceptedCommands > 0) ||
                trace.Decisions.Any(d => d.RejectedCommands > 0))
                throw new InvalidDataException($"Campaign replay failed for {faction}.");
            Write(path, $"restore-{faction}.json", new { episode, expected.StateHash, orders });
        }
        EncounterStudy.Evaluate(path, "screen", NeonLeague.Schedule("screen"), token);
        EncounterStudy.Evaluate(path, "holdout", OutcomeStudy.Round(1), token, (11, -2));
        CombatContinuation.Replay(path, reference, candidate.CombatModel!, token);
        Write(path, "retention.json", new { candidate.Id, Regression = Generation.CriticalRegression(path) });
    }
}
