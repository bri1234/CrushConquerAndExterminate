using System.Diagnostics;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameCoreLib.Headless;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Samples one alternative in a frozen league match and replays its exact prefix.</summary>
internal static class LeagueExperience
{
    /// <summary>Rotates force matchups, oil and visibility independently of the held-out screen.</summary>
    internal static LeagueCase[] Schedule(int generation) => NeonLeague.Schedule("screen").Select((item, i) => item with
    {
        Seed = 3000000 + generation * 100 + i, Family = 0, Fog = (i + generation) % 2 == 0,
        Tech = 3 + (i + generation) % 3, Resources = (i + generation) % 4 == 0 ? 5000 : 22000,
        Own = Factions[(i + generation) % 3], Enemy = Factions[(i / 3 + generation) % 3]
    }).ToArray();

    /// <summary>Pairs the same seeded start, even for opponents without a serializable player state.</summary>
    internal static Experience Play(LeagueCase item, string actor, string id, string simulation, int generation, CancellationToken token)
    {
        var random = new Random(item.Seed);
        bool swapped = (item.Seed + generation) % 2 == 1;
        int tick = -1, selected = -1;
        int? alternative = null;
        Option[] options = [];
        var baseline = Run(false);
        Position[] changed = alternative.HasValue ? [Run(true)] : [];
        var episode = new CombatEpisode(item.Opponent, item.Own, item.Seed, item.Ticks, 0);
        return new(generation, id, simulation, new(episode, tick, options, selected, alternative, [baseline], changed,
            DecisionTrials.Preference([baseline], changed)));

        /// <summary>Declines urgent decisions and verifies that the sampled menu is identical on replay.</summary>
        Position Run(bool intervene)
        {
            var trace = new LeagueObserver();
            var match = NeonLeague.Create(item, swapped, actor, trace, 8 + (item.Seed + generation) % 5,
                1 + (item.Seed + generation) % 2);
            var combat = DecisionTrials.Manager<CombatManager>(match);
            bool applied = false;
            combat.DecisionOverride = (choices, index) =>
            {
                if (applied) return index;
                if (intervene)
                {
                    if (match.CurrentTick != tick) return index;
                    if (index != selected || ExperienceStore.Digest(DecisionTrials.Describe(choices)) != ExperienceStore.Digest(options))
                        throw new InvalidDataException("Self-play prefix mismatch.");
                    applied = true;
                    return alternative!.Value;
                }
                if (choices[index].Action is CombatAction.Defend or CombatAction.Retreat) return index;
                var others = Enumerable.Range(0, choices.Count).Where(i => i != index &&
                    choices[i].Action is CombatAction.AttackUnit or CombatAction.AttackStructure or CombatAction.Move &&
                    (choices[i].Target != choices[index].Target || choices[i].Action != choices[index].Action))
                    .OrderByDescending(i => combat.LastScores[i]).Take(3).ToArray();
                if (others.Length == 0 || random.NextDouble() >= ExplorationAudit.Probability(25, generation * 5)) return index;
                options = DecisionTrials.Describe(choices);
                tick = match.CurrentTick;
                selected = index;
                alternative = others[random.Next(others.Length)];
                applied = true;
                return index;
            };
            Advance(match, item.Ticks, token);
            if (intervene && !applied || trace.Conflict || trace.Illegal != 0) throw new InvalidDataException("Invalid self-play branch.");
            return DecisionTrials.Read(match);
        }
    }
}
