using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using static GameAi.EconomyModel.TrainingApp.Learning.DecisionTrials;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>One choice between two legal actions at a verified observation.</summary>
internal sealed record SequenceChoice(int Tick, string Menu, Option Original, Option Alternative);

/// <summary>Two continuations of a particular opening, observed at the same two deadlines.</summary>
internal sealed record Continuations(SequenceChoice Choice, Position[] Normal, Position[] Changed);

/// <summary>One complete two-step decision tree or an explicitly unbranchable start.</summary>
internal sealed record SequenceTree(Encounter Setup, SequenceChoice? Root, Continuations? Left, Continuations? Right);

/// <summary>One preference from a tree. The first choice compares the better continuation on each side.</summary>
internal sealed record SequencePair(Encounter Setup, bool Opening, SequenceChoice Choice, double Return);

/// <summary>Replays each prefix from the same seed. Later menus depend on the actual earlier order.</summary>
internal static class SequenceLab
{
    /// <summary>Keeps the distance split and faction rotation while using separate seeds and start offsets.</summary>
    internal static Encounter Schedule(int index)
    {
        var e = EncounterLab.Schedule(index);
        return e with { Match = e.Match with { Seed = 7200000 + index, Ticks = 400 }, Earliest = e.Earliest % 40 };
    }

    /// <summary>Runs a complete binary tree. Incomplete trees cannot contribute biased opening labels.</summary>
    internal static SequenceTree Play(Encounter setup, CancellationToken token)
    {
        SequenceChoice? root = null;
        var left = Expand(false);
        var right = left == null ? null : Expand(true);
        return right == null ? new(setup, null, null, null) : new(setup, root, left, right);

        /// <summary>Substitutes at most one follow-up, after allowing the first order to affect the match.</summary>
        Continuations? Expand(bool changeOpening)
        {
            SequenceChoice? follow = null;
            var normal = Run(false);
            if (follow == null) return null;
            var changed = Run(true);
            return new(follow, normal, changed);

            /// <summary>Rejects any mismatch in tick, menu, original choice or sampled alternative on replay.</summary>
            Position[] Run(bool changeFollow)
            {
                var trace = new LeagueObserver();
                int vertical = new[] { -6, -3, 0, 3, 6 }[new Random(setup.Match.Seed + 10).Next(5)];
                var match = EncounterLab.Create(setup, NeonPlayerAiFactory.FactoryId, trace, vertical);
                var manager = Manager<CombatManager>(match);
                int depth = 0;
                manager.DecisionOverride = (choices, selected) =>
                {
                    if (depth == 2 || match.CurrentTick < (depth == 0 ? setup.Earliest : root!.Tick + 20))
                        return selected;
                    var menu = Describe(choices);
                    int seed = setup.Match.Seed + depth * 100003;
                    var options = EncounterLab.Alternatives(menu, selected, manager.LastScores, seed);
                    if (options.Length == 0) return selected;
                    int alternate = options[seed % options.Length];
                    var choice = new SequenceChoice(match.CurrentTick,
                        ExperienceStore.Digest(new { menu, selected, alternate }), menu[selected], menu[alternate]);
                    var expected = depth == 0 ? (root ??= choice) : (follow ??= choice);
                    if (expected.Tick != choice.Tick || expected.Menu != choice.Menu)
                        throw new InvalidDataException("Sequence prefix changed.");
                    bool change = depth++ == 0 ? changeOpening : changeFollow;
                    return change ? alternate : selected;
                };
                Advance(match, 200, token);
                if (trace.Conflict || trace.Illegal != 0 || match.CreateResult().AiFailures.Count != 0)
                    throw new InvalidDataException("Unsafe sequence prefix.");
                if (depth < 2)
                {
                    if (changeFollow || changeOpening && depth == 0)
                        throw new InvalidDataException("Missing replay choice.");
                    return [];
                }
                var early = Read(match);
                Advance(match, 400, token);
                var late = Read(match);
                if (trace.Conflict || trace.Illegal != 0) throw new InvalidDataException("Unsafe sequence.");
                return [early, late];
            }
        }
    }

    /// <summary>Propagates a measured improvement to the parent only through its own legal continuation.</summary>
    internal static IEnumerable<SequencePair> Pairs(SequenceTree tree)
    {
        if (tree is { Root: null, Left: null, Right: null }) yield break;
        if (tree.Root == null || tree.Left == null || tree.Right == null)
            throw new InvalidDataException("Partial decision tree.");
        var best = new List<Position[]>();
        foreach (var branch in new[] { tree.Left, tree.Right })
        {
            if (branch.Choice.Tick < tree.Root.Tick + 20 || branch.Choice.Tick >= 200 ||
                branch.Normal.Length != 2 || branch.Changed.Length != 2)
                throw new InvalidDataException("Invalid follow-up.");
            double delta = EncounterLab.Return(branch.Normal, branch.Changed);
            if (delta != 0) yield return new(tree.Setup, false, branch.Choice, delta);
            best.Add(delta < 0 ? branch.Changed : branch.Normal);
        }
        double opening = EncounterLab.Return(best[0], best[1]);
        if (opening != 0) yield return new(tree.Setup, true, tree.Root, opening);
    }
}
