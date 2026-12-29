using System.Diagnostics;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameCoreLib.Headless;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.Validation;
using GameCoreLib.Entity;
using GameCoreLib.Numerics;
using static GameAi.EconomyModel.TrainingApp.Learning.DecisionTrials;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Freezes a parent encounter before sampling any alternative. Distances determine the split.</summary>
internal sealed record Encounter(LeagueCase Match, int Distance, bool Swapped, int Earliest, int ReinforcedSide, string? Role);

/// <summary>One observed position and a bounded set of single-action interventions from that position.</summary>
internal sealed record EncounterResult(Encounter Setup, int Tick, Option[] Menu, int Selected, Position[] Original,
    Dictionary<int, Position[]> Alternatives);

/// <summary>Generates short paired engagements with a deliberate focus on early Remnants combat.</summary>
internal static class EncounterLab
{
    /// <summary>Crosses all opposing factions with each opponent. One half of starts use Remnants.</summary>
    internal static Encounter Schedule(int index)
    {
        if (index is < 0 or >= 100000) throw new ArgumentOutOfRangeException(nameof(index));
        int seed = 6000000 + index;
        var random = new Random(seed);
        int family = index / 36 % 5 == 2 ? 1 : 0;
        int[] distances = family == 1 ? [9, 13] : [6, 7, 8, 11, 12, 14, 15];
        int distance = distances[random.Next(distances.Length)];
        var faction = Factions[new[] { 0, 1, 0, 2 }[index % 4]];
        var opponent = new[] { "helium", "previous", "argon" }[index / 12 % 3];
        var enemy = Factions[index / 4 % 3];
        var item = new LeagueCase(seed, faction, enemy, opponent, family, false, random.Next(3) == 0,
            random.Next(3, 6), 5000, 300, true);
        string? role = random.Next(6) switch
        {
            0 => BuildOrderRoles.InfantryType1,
            1 => BuildOrderRoles.InfantryType2,
            2 => BuildOrderRoles.VehicleType1,
            _ => null
        };
        return new(item, distance, random.Next(2) == 0, random.Next(4) * 20, random.Next(1, 3), role);
    }

    /// <summary>Varies real unit condition and reinforcement placement without passing scenario metadata to the actor.</summary>
    internal static HeadlessMatch Create(Encounter e, string actor, LeagueObserver trace, int vertical = 0)
    {
        var match = NeonLeague.Create(e.Match, e.Swapped, actor, trace, e.Distance, vertical: vertical);
        var random = new Random(e.Match.Seed + 100000);
        foreach (var unit in match.State.Map.Entities.OfType<MobileEntity>().OrderBy(u => u.Id))
        {
            int damage = random.Next(0, unit.HitPoints * 2 / 3);
            if (damage > 0) unit.ApplyDamage(damage);
        }
        if (e.Role != null)
        {
            var faction = e.ReinforcedSide == 1 ? e.Match.Own : e.Match.Enemy;
            int id = GameEconomyDefinitions.Capture(faction).Roles[e.Role];
            bool right = (e.ReinforcedSide == 2) != e.Swapped;
            int x = right ? 22 + e.Distance : 22;
            int y = (random.Next(2) == 0 ? 17 : 27) + (right ? vertical : 0);
            match.State.Map.AddEntity(CombatScenarioUnits.Create(id, e.ReinforcedSide,
                FixedVector2.FromPixels(x * 32, y * 32), new Guid(e.Match.Seed, 345, 1, new byte[8])));
        }
        return match;
    }

    /// <summary>Explores distinct attack, reposition and withdrawal choices away from emergency defense.</summary>
    internal static int[] Alternatives(Option[] menu, int selected, IReadOnlyList<double> scores, int seed)
    {
        if (menu[selected].Action == CombatAction.Defend || menu[selected].Features[CombatFeatures.ThreatensHome] > 0)
            return [];
        var random = new Random(seed);
        return Enumerable.Range(0, menu.Length)
            .Where(i => i != selected && menu[i].Action is CombatAction.AttackUnit or CombatAction.Retreat or CombatAction.Move or CombatAction.Gather)
            .Where(i => !menu[i].Features.SequenceEqual(menu[selected].Features) &&
                !(menu[i].Action == CombatAction.AttackUnit && menu[i].Target == menu[selected].Target &&
                  menu[selected].Action == CombatAction.Continue))
            .OrderByDescending(i => scores[i]).DistinctBy(i => menu[i].Action)
            .OrderBy(i => menu[i].Action == CombatAction.AttackUnit ? -1 : random.Next()).Take(2).ToArray();
    }

    /// <summary>Replays the prefix under the real opponent and verifies the entire legal menu before intervening.</summary>
    internal static EncounterResult Play(Encounter e, CancellationToken token)
    {
        int tick = -1, selected = -1;
        Option[] menu = [];
        int[] alternatives = [];
        var original = Branch(null);
        var branches = alternatives.ToDictionary(i => i, i => Branch(i));
        return new(e, tick, menu, selected, original, branches);

        /// <summary>Samples two horizons without feeding evaluator-only quantities into a decision.</summary>
        Position[] Branch(int? intervention)
        {
            var trace = new LeagueObserver();
            var game = Create(e, NeonPlayerAiFactory.FactoryId, trace);
            var combat = Manager<CombatManager>(game);
            bool applied = false;
            combat.DecisionOverride = (choices, index) =>
            {
                if (applied || game.CurrentTick < e.Earliest) return index;
                if (intervention.HasValue)
                {
                    if (game.CurrentTick < tick) return index;
                    if (game.CurrentTick != tick || index != selected ||
                        ExperienceStore.Digest(Describe(choices)) != ExperienceStore.Digest(menu))
                        throw new InvalidDataException("Encounter prefix diverged.");
                    applied = true;
                    return intervention.Value;
                }
                var options = Describe(choices);
                var offered = Alternatives(options, index, combat.LastScores, e.Match.Seed);
                if (offered.Length == 0) return index;
                tick = game.CurrentTick;
                menu = options;
                selected = index;
                alternatives = offered;
                applied = true;
                return index;
            };
            while (!game.IsComplete && !applied && game.CurrentTick < 101) Advance(game, game.CurrentTick + 1, token);
            if (!applied && intervention.HasValue) throw new InvalidDataException("Missing intervention.");
            if (!applied) combat.DecisionOverride = null;
            var samples = new List<Position>();
            foreach (int offset in new[] { 80, 200 })
            {
                Advance(game, Math.Max(0, tick) + offset, token);
                samples.Add(Read(game));
                if (game.IsComplete || !applied) break;
            }
            if (trace.Conflict || trace.Illegal != 0) throw new InvalidDataException($"Unsafe encounter {e.Match.Seed}: {trace.Violation}");
            return samples.ToArray();
        }
    }

    /// <summary>Uses terminal outcomes or sustained material differences. A deadline alone never gives a label.</summary>
    internal static double Return(Position[] a, Position[] b)
    {
        if (a[^1].Outcome is double x && b[^1].Outcome is double y) return x - y;
        double early = Balance(a[0]) - Balance(b[0]);
        double late = Balance(a[^1]) - Balance(b[^1]);
        if (Math.Abs(late) < 100 || early * Math.Sign(late) < -50) return 0;
        return Math.Tanh((late + .25 * early) / 400);

        /// <summary>Counts surviving health and gives a modest additional weight to completed kills.</summary>
        static double Balance(Position p) => p.OwnHealth - p.EnemyHealth + 120.0 * (p.Kills - p.Losses);
    }

    /// <summary>Converts branches to observable action pairs with one shared partition per parent.</summary>
    internal static IEnumerable<Experience> Pairs(EncounterResult result, string controller, string simulation)
    {
        var e = result.Setup.Match;
        var episode = new CombatEpisode(e.Opponent, e.Own, e.Seed, e.Ticks, e.Family);
        foreach (var (index, changed) in result.Alternatives)
        {
            if ((uint)index >= result.Menu.Length || (uint)result.Selected >= result.Menu.Length || index == result.Selected ||
                result.Original.Length == 0 || changed.Length == 0) throw new InvalidDataException("Invalid branch.");
            double delta = Return(result.Original, changed);
            if (delta == 0) continue;
            yield return new(0, controller, simulation, new(episode, result.Tick, result.Menu, result.Selected, index,
                result.Original, changed, delta));
        }
    }
}
