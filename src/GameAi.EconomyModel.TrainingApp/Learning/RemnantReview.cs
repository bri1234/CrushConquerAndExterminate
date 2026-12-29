using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;
using GameCoreLib.SpriteFiles;
using static GameAi.EconomyModel.TrainingApp.Learning.DecisionTrials;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Diagnoses exposed Remnants starts separately from all fitting and checkpoint selection.</summary>
internal static class RemnantReview
{
    /// <summary>A ranked decision need not issue a command. Keep those signals separate.</summary>
    private sealed record Choice(int Tick, int Selected, Option[] Menu, double[] Scores);

    /// <summary>Preserves the accepted order stream and terminal status of a single run.</summary>
    private sealed record Replay(Choice[] Choices, Dictionary<int, List<string>> Commands, double? Result, int Damage, ulong Hash);

    /// <summary>For each changed result, substitute only the first differing selection in both directions.</summary>
    internal static void Run(string output, string actor, CancellationToken token, bool fresh = false)
    {
        var cases = fresh ? EncounterStudy.Fresh() : NeonLeague.Schedule("screen");
        var schedule = from item in cases
                       where item.Own == GameSpriteFaction.Remnants
                       from swapped in new[] { false, true }
                       select (item, swapped);
        var results = schedule.AsParallel().AsOrdered().WithDegreeOfParallelism(4).WithCancellation(token)
            .Select(pair => Compare(pair.item, pair.swapped, actor, output, token, fresh)).ToArray();
        Write(output, actor + (fresh ? "-fresh" : "") + "-remnants.json", results);
    }

    /// <summary>Distinguishes order changes from later interactions by replaying the same legal menu.</summary>
    private static object Compare(LeagueCase item, bool swapped, string actor, string output, CancellationToken token, bool fresh)
    {
        var reference = Play(NeonPlayerAiFactory.FactoryId);
        var candidate = Play(actor);
        var ticks = reference.Commands.Keys.Union(candidate.Commands.Keys).Order();
        int order = ticks.FirstOrDefault(t => !(reference.Commands.GetValueOrDefault(t) ?? [])
            .SequenceEqual(candidate.Commands.GetValueOrDefault(t) ?? []), -1);
        var diff = reference.Choices.Zip(candidate.Choices).FirstOrDefault(p => p.First.Selected != p.Second.Selected);
        bool paired = diff.First != null && diff.Second != null && diff.First.Tick == diff.Second.Tick &&
            ExperienceStore.Digest(diff.First.Menu) == ExperienceStore.Digest(diff.Second.Menu);
        Replay? corrected = null, reversed = null;
        if (reference.Result != candidate.Result && paired)
        {
            corrected = Play(actor, diff.First);
            reversed = Play(NeonPlayerAiFactory.FactoryId, diff.Second);
            Write(output, $"{actor}-{item.Seed}-{swapped}.json", new { item, reference, candidate, corrected, reversed });
        }
        // On shared losses, check one opening alternative per action type without changing either model.
        var opening = candidate.Choices.FirstOrDefault();
        var probes = new List<object>();
        if (fresh && reference.Result == 0 && candidate.Result == 0 && opening != null)
        {
            foreach (int i in Enumerable.Range(0, opening.Menu.Length)
                .Where(i => opening.Menu[i].Action != opening.Menu[opening.Selected].Action)
                .DistinctBy(i => opening.Menu[i].Action))
            {
                var alternative = opening with { Selected = i };
                probes.Add(Summary(Play(actor, alternative), alternative));
            }
        }
        return new { item.Seed, item.Opponent, item.Enemy, swapped, FirstOrder = order, paired, probes,
            Reference = Summary(reference, diff.First), Candidate = Summary(candidate, diff.Second),
            Corrected = corrected == null ? null : Summary(corrected, diff.First),
            Reversed = reversed == null ? null : Summary(reversed, diff.Second) };

        /// <summary>Retains the observable target condition, force balance and tactical action at divergence.</summary>
        static object Summary(Replay replay, Choice? choice)
        {
            var option = choice?.Menu[choice.Selected];
            return new { replay.Result, replay.Damage, replay.Hash, choice?.Tick, option?.Action,
                Target = option?.Target, Health = option?.Features[CombatFeatures.GroupHealth],
                Power = option?.Features[CombatFeatures.LocalPowerShare],
                TargetHealth = option?.Features[CombatFeatures.TargetHealth] };
        }

        /// <summary>Intervenes at most once and allows all subsequent ordinary decisions to respond naturally.</summary>
        Replay Play(string id, Choice? replace = null)
        {
            var orders = new Dictionary<int, List<string>>();
            var choices = new List<Choice>();
            var trace = new LeagueObserver();
            trace.Order = (tick, cmd) =>
            {
                if (!orders.TryGetValue(tick, out var list)) orders[tick] = list = [];
                list.Add(JsonSerializer.Serialize(cmd));
            };
            var match = fresh
                ? NeonLeague.Create(item, swapped, id, trace, EncounterStudy.FreshOffset.Spacing,
                    vertical: EncounterStudy.FreshOffset.Vertical)
                : NeonLeague.Create(item, swapped, id, trace);
            var manager = Manager<CombatManager>(match);
            bool applied = false;
            manager.DecisionOverride = (menu, index) =>
            {
                var options = Describe(menu);
                if (replace != null && match.CurrentTick == replace.Tick && !applied)
                {
                    if (ExperienceStore.Digest(options) != ExperienceStore.Digest(replace.Menu))
                        throw new InvalidDataException("Counterfactual menu changed.");
                    index = replace.Selected;
                    applied = true;
                }
                choices.Add(new(match.CurrentTick, index, options, manager.LastScores.ToArray()));
                return index;
            };
            Advance(match, item.Ticks, token);
            var end = Read(match);
            if (match.CreateResult().AiFailures.Count != 0 || trace.Conflict || trace.Illegal != 0 || replace != null && !applied)
                throw new InvalidDataException("Unreliable diagnostic replay.");
            return new(choices.ToArray(), orders, end.Outcome, trace.Damage, end.Hash);
        }
    }
}
