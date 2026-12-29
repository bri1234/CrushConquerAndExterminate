using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Managers.Strategy;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameCoreLib;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer.Lobby;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Records only legal alternatives and the observation available to their scorer.</summary>
internal sealed record Option(CombatAction Action, Guid? Target, long X, long Y, double[] Features);

/// <summary>Separates observed inputs from omniscient evaluation statistics.</summary>
internal sealed record Position(int Tick, float[] State, int Losses, int Kills, int Buildings, int EnemyBuildings,
    int EnemyResources, int OwnHealth, int EnemyHealth, double? Outcome, ulong Hash, long? Earned = null, long? EnemyEarned = null, bool Route = false);

/// <summary>A bounded paired exercise. A null alternative denotes missing coverage.</summary>
internal sealed record Trial(CombatEpisode Episode, int Tick, Option[] Choices, int Selected, int? Alternative,
    Position[] Reference, Position[] Changed, double Preference);

/// <summary>Reuses the original prefix, intervenes once and keeps future orders under normal control.</summary>
internal static class DecisionTrials
{
    /// <summary>Rejects incomplete datasets and mixed splits before fitting.</summary>
    internal static Trial[] Load(string directory)
    {
        var json = TrainingJson.CompactStrictWithEnums;
        var cases = JsonSerializer.Deserialize<CombatEpisode[]>(File.ReadAllText(Path.Combine(directory, "cases.json")), json)!;
        if (!cases.SequenceEqual(Cases())) throw new InvalidDataException("Unexpected case list.");
        var trials = cases.Select(e => JsonSerializer.Deserialize<Trial>(
            File.ReadAllText(Path.Combine(directory, $"trial-{e.Seed}.json")), json)!).ToArray();
        if (!trials.Select(t => t.Episode).SequenceEqual(cases) ||
            trials.Any(t => t.Preference != Preference(t.Reference, t.Changed) ||
                t.Changed.Length > 0 && (t.Alternative is not int index || (uint)index >= t.Choices.Length ||
                    (uint)t.Selected >= t.Choices.Length || t.Selected == index)))
            throw new InvalidDataException("Invalid training and validation partition.");
        return trials;
    }

    /// <summary>Freezes two independent scenario families. The release suite is never read here.</summary>
    private static List<CombatEpisode> Cases()
    {
        var cases = new List<CombatEpisode>();
        foreach (int family in new[] { 0, 1 })
            foreach (string kind in new[] { "ambush", "defense", "attack", "opening" })
                foreach (var faction in Factions)
                    cases.Add(new(kind, faction, 13200 + family * 100 + cases.Count, 2400, family));

        return cases;
    }

    /// <summary>Evaluates the registered cases on independent workers after a fog control.</summary>
    internal static void Collect(string output, CancellationToken token)
    {
        var cases = Cases();
        Write(output, "cases.json", cases);
        VerifyFog(cases[0], token);
        Parallel.ForEach(cases, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = token }, episode =>
        {
            var match = Start(episode);
            int prefix = episode.Kind switch { "opening" => 4800, "ambush" => 240, _ => 0 };
            Advance(match, prefix, token);
            if (episode.Kind == "ambush") CombatScenario.Reinforce(match, episode, episode.MapFamily == 0 ? 28 : 22);
            var trial = Compare(episode, match, token);
            Write(output, $"trial-{episode.Seed}.json", trial);
            Console.WriteLine($"{episode.Seed} {episode.Kind} {episode.Faction} tick={trial.Tick} preference={trial.Preference:F2}");
        });
    }

    /// <summary>Changes hidden health on a distant enemy base and compares all early player orders.</summary>
    internal static void VerifyFog(CombatEpisode episode, CancellationToken token, bool memory = false,
        string actor = NeonPlayerAiFactory.FactoryId)
    {
        string? reference = null;
        foreach (bool damaged in new[] { false, true })
        {
            var trace = new LearningTrace();
            var match = Start(episode, trace, MultiplayerFogOfWarMode.LineOfSight, actor: actor);
            Manager<CombatManager>(match).Learning.Memory.Enabled = memory;
            if (damaged) match.State.Map.Entities.OfType<StructureEntity>().First(e => e.OwnerId == 2).ApplyDamage(50);
            Advance(match, 120, token);
            reference ??= trace.Digest();
            if (reference != trace.Digest() || match.CreateResult().AiFailures.Count != 0 ||
                !trace.Decisions.Any(d => d.AcceptedCommands > 0))
                throw new InvalidDataException("Hidden-state control failed.");
        }
    }

    /// <summary>Replays the same choice set before accepting a paired label.</summary>
    internal static Trial Compare(CombatEpisode episode, HeadlessMatch match, CancellationToken token, int? variant = null)
    {
        var fork = match.CaptureFork();
        if (variant.HasValue) match = fork(null);
        var manager = Manager<CombatManager>(match);
        int tick = -1, selected = -1;
        int? alternative = null;
        Option[] options = [];
        manager.DecisionObserver = (choices, index) =>
        {
            manager.DecisionObserver = null;
            tick = match.CurrentTick;
            selected = index;
            options = Describe(choices);
            alternative = Enumerable.Range(0, choices.Count)
                .Where(i => i != index && (variant.HasValue || choices[i].Action != choices[index].Action))
                .OrderByDescending(i => !variant.HasValue && choices[i].Action == CombatAction.Retreat)
                .ThenByDescending(i => manager.LastScores[i]).Select(i => (int?)i).FirstOrDefault();
            if (variant.HasValue && choices.Count > 1)
            {
                var other = Enumerable.Range(0, choices.Count).Where(i => i != index)
                    .OrderByDescending(i => manager.LastScores[i]).ToArray();
                alternative = other[variant.Value % Math.Min(4, other.Length)];
            }
        };
        int deadline = match.CurrentTick + episode.MaximumTicks;
        while (tick < 0 && !match.IsComplete && match.CurrentTick < deadline)
            Advance(match, match.CurrentTick + 1, token);

        Position[] baseline = tick < 0 ? [Read(match)] : Measure(match, token, tick, variant.HasValue);
        Position[] changed = [];
        if (alternative is int other)
        {
            var replay = fork(null);
            var second = Manager<CombatManager>(replay);
            bool applied = false;
            second.DecisionOverride = (choices, index) =>
            {
                second.DecisionOverride = null;
                if (index != selected || replay.CurrentTick != tick ||
                    JsonSerializer.Serialize(options) != JsonSerializer.Serialize(Describe(choices)))
                    throw new InvalidDataException("Different legal decisions at the fork.");
                applied = true;
                return other;
            };
            changed = Measure(replay, token, tick, variant.HasValue);
            if (!applied) throw new InvalidDataException("Intervention was skipped.");
        }
        return new(episode, tick, options, selected, alternative, baseline, changed, Preference(baseline, changed));
    }

    /// <summary>Persists exact destinations, including distinct retreat positions.</summary>
    internal static Option[] Describe(IReadOnlyList<CombatChoice> choices) =>
        choices.Select(c => new Option(c.Action, c.Target, c.Destination.X.RawValue, c.Destination.Y.RawValue, c.Features)).ToArray();

    /// <summary>Resolves a manager on the current controller, including after a fork.</summary>
    internal static T Manager<T>(HeadlessMatch match) =>
        match.ComputerPlayers.OfType<NeonPlayerAi>().First(p => p.PlayerId == 1).Commander.Managers.OfType<T>().Single();

    /// <summary>Measures the same three horizons, stopping at an actual result.</summary>
    internal static Position[] Measure(HeadlessMatch match, CancellationToken token, int? decisionTick = null, bool brief = false)
    {
        int start = decisionTick ?? match.CurrentTick;
        var positions = new List<Position>();
        foreach (int seconds in brief ? new[] { 5, 15, 30 } : new[] { 30, 60, 120 })
        {
            Advance(match, start + seconds * GameRules.TicksPerSecond, token);
            positions.Add(Read(match));
            if (match.IsComplete) break;
        }
        return positions.ToArray();
    }

    /// <summary>Records score separately so a tick limit is never a draw label.</summary>
    internal static Position Read(HeadlessMatch match)
    {
        var result = match.CreateResult();
        if (result.AiFailures.Count != 0) throw new InvalidDataException(result.AiFailures[0].ToString());
        var own = result.Players[0];
        var enemy = result.Players[1];
        double? score = !match.IsComplete ? null : result.WinningTeamId switch { 1 => 1, 2 => 0, _ => .5 };
        return new(match.CurrentTick, Manager<StrategyManager>(match).LastFeatures.ToArray(), own.Losses, own.Kills,
            own.BuildingCount, enemy.BuildingCount, enemy.Resources, Health(1), Health(2), score, result.StateHash,
            match.State.Production.Players[1].EarnedResources, match.State.Production.Players[2].EarnedResources,
            Manager<CombatManager>(match).LastCandidates.Any(c => c.Action is CombatAction.AttackStructure or CombatAction.AttackUnit));

        /// <summary>Includes partial damage before a kill.</summary>
        int Health(int player) => match.State.Map.Entities.OfType<DamageableEntity>()
            .Where(e => e.OwnerId == player).Sum(e => e.HitPoints);
    }

    /// <summary>Scores actual victories first. Ignore small swings and reversals between horizons.</summary>
    internal static double Preference(Position[] original, Position[] alternative)
    {
        if (alternative.Length == 0) return 0;
        if (original.Length == 0) throw new InvalidDataException("A comparison needs a reference branch.");
        var a = original[^1];
        var b = alternative[^1];
        if (a.Outcome != b.Outcome) return (a.Outcome ?? .5) - (b.Outcome ?? .5);
        var differences = original.Zip(alternative, (x, y) => Utility(x) - Utility(y)).ToArray();
        if (Math.Abs(differences[^1]) < .5 || differences.Any(d => d * differences[^1] < -.25)) return 0;
        return Math.Tanh(differences.Average() / 4);
    }

    /// <summary>Weights protected structures more than a single mobile unit. Resource balances alone earn no credit.</summary>
    internal static double Utility(Position p) => p.Kills - p.Losses + 4 * (p.Buildings - p.EnemyBuildings)
        + (p.OwnHealth - p.EnemyHealth) / 1000.0;
}
