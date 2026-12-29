using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Exploration;
using GameAi.AiBotNeon.Models;
using GameCoreLib;
using GameCoreLib.Entity;
using GameCoreLib.Numerics;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Replays the two land stalls without exposing evaluator observations to either bot.</summary>
internal static class StallReview
{
    /// <summary>Uses the original schedules so both the map and starting conditions stay paired.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.Parse(args, ["--output", "--bundle", "--seconds", "--mode"], "--output", "--bundle");
        string mode = options.GetValueOrDefault("--mode", "full");
        if (mode is not ("full" or "contact")) throw new ArgumentException("Expected full or contact.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(Seconds(options)));
        string output = options["--output"];
        var reference = NeonModelBundle.LoadEmbedded();
        var candidate = NeonModelBundle.Load(options["--bundle"]);
        candidate.ValidateComplete();
        var builds = NeonLeague.Register(reference, reference, candidate);
        ExperimentDirectory.Create(output);
        var cases = Schedule();
        Write(output, "inputs.json", new { builds, candidate.Id, mode, cases });
        var checks = cases.AsParallel().WithDegreeOfParallelism(2).WithCancellation(limit.Token)
            .Select(item => Replay(item, output, mode == "contact", limit.Token)).ToArray();
        if (checks.Contains(false))
            throw new InvalidDataException("A stall replay failed. See the per-game results.");
    }

    /// <summary>Retains the two first-side Helium regressions without consuming qualification starts.</summary>
    internal static LeagueCase[] Schedule() =>
    [
        NeonLeague.Schedule("fixed").Single(c => c.Seed == 43012),
        NeonLeague.Schedule("extension").Single(c => c.Seed == 45011)
    ];

    /// <summary>Requires actual pressure, safe execution and no conversion of a timeout into a defeat.</summary>
    internal static bool Passed(LeagueGame game, int lastOutgoingDamage, int fullTicks) =>
        game.Failures == 0 && game.Illegal == 0 && !game.Conflict && game.Damage > 0 &&
        game.Result != 0 && !LeagueReport.Stalled(game) &&
        (game.Result == 1 || lastOutgoingDamage > fullTicks - 3600 * GameRules.TicksPerSecond);

    /// <summary>Records decisions and actual movement in successive one-minute windows.</summary>
    private static bool Replay(LeagueCase item, string output, bool contactOnly, CancellationToken token)
    {
        var trace = new LeagueObserver();
        var match = NeonLeague.Create(item, false, "current", trace);
        var combat = DecisionTrials.Manager<CombatManager>(match);
        var scouts = DecisionTrials.Manager<ExplorationManager>(match);
        var actions = new List<string>();
        combat.DecisionObserver = (menu, index) =>
        {
            var choice = menu[index];
            actions.Add($"{choice.Action} {Tile(choice.Destination)}");
        };
        var orders = new List<string>();
        trace.Order = (_, command) => orders.Add(command.Kind.ToString());
        const int interval = 60 * GameRules.TicksPerSecond;
        int horizon = contactOnly ? 30 * interval : item.Ticks;
        while (!match.IsComplete && match.CurrentTick < horizon)
        {
            Advance(match, Math.Min(match.CurrentTick + interval, horizon), token);
            var troops = match.State.Map.Entities.OfType<MobileEntity>().Where(u => !u.IsDestroyed)
                .Select(u => new { u.OwnerId, u.DefinitionId, u.Id, At = Tile(u.Position), To = Tile(u.Destination),
                    u.BlockedMovementTicks, Path = u.NavigationPath.Count, u.PendingActionKind,
                    Combat = combat.ClaimedUnits.Contains(u.Id), Scout = scouts.ClaimedUnits.Contains(u.Id) });
            Write(output, $"{item.Seed}-{match.CurrentTick}.json", new { match.CurrentTick, trace.Damage, trace.LastDamage,
                combat.StalledTargets, scouts.NeedsAirScout, scouts.SelectedSource, Contacts = scouts.Knowledge.Contacts.Count(),
                Actions = actions.CountBy(a => a), Orders = orders.CountBy(o => o), troops });
            actions.Clear();
            orders.Clear();
        }
        var game = NeonLeague.Result(match, trace, challenger: true, swapped: false);
        bool passed = Passed(game, trace.LastOutgoingDamage, item.Ticks);
        Write(output, $"{item.Seed}-result.json", new { item.Seed, contactOnly, game.Ticks, game.Result, game.Hash,
            game.Damage, trace.LastOutgoingDamage, game.LastDamage, game.Illegal, game.Conflict, game.Failures, passed });
        return passed;
    }

    /// <summary>Converts fixed-point pixel positions to map tiles.</summary>
    private static string Tile(FixedVector2 position) =>
        $"{(position.X.RawValue >> Fixed64.FractionalBits) / 32},{(position.Y.RawValue >> Fixed64.FractionalBits) / 32}";
}
