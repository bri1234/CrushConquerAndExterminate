using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Exploration;
using GameAi.AiBotNeon.Managers.Economy;
using GameAi.AiBotNeon.Managers.Opening;
using GameAi.AiBotNeon.Managers.Strategy;
using GameAi.AiBotNeon.Strategy;
using GameCoreLib.Headless;
using static GameAi.EconomyModel.TrainingApp.Learning.DecisionTrials;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Chooses one alternative within the owning manager. No probe issues orders directly.</summary>
internal sealed class ObjectiveProbe(bool intervene)
{
    internal int Tick { get; private set; } = -1;
    internal string? Objective { get; private set; }
    internal double[] First { get; private set; } = [];
    internal double[] Second { get; private set; } = [];

    /// <summary>Limits each trial to one policy, leaving recovery and urgent defensive decisions intact.</summary>
    internal void Attach(HeadlessMatch match, string role)
    {
        var strategy = Manager<StrategyManager>(match);
        switch (role)
        {
            case "strategy":
                strategy.Controller.DecisionOverride = (view, definitions, plans, index) =>
                    Choose(plans, index, p => p.Kind.ToString(), p => StrategyCandidateEncoder.Encode(view, definitions, p),
                        p => p.ResourceReserve <= view.Economy.Resources &&
                            p.Kind is StrategyKind.Growth or StrategyKind.MixedArmy or StrategyKind.Production);
                break;
            case "composition":
                strategy.Composition!.DecisionOverride = (choices, index) => Choose(choices, index,
                    c => c.Action.ToString(), c => c.Features, c => c.Action != CompositionAction.Wait && c.MissingCost <= strategy.LastObservation?.Economy.Resources);
                break;
            case "economy":
                Manager<EconomyManager>(match).DecisionOverride = (context, choices, index) => Choose(choices, index,
                    c => c.Action?.Kind.ToString() ?? "Wait", c => EconomyFeatureEncoder.Encode(context, c), _ => true);
                break;
            case "placement":
                Manager<OpeningManager>(match).Placement!.DecisionOverride = (choices, index) => Choose(choices, index,
                    c => c.Kind.ToString(), c => c.Features, c => c.Anchor != null);
                break;
            case "exploration":
                Manager<ExplorationManager>(match).DecisionOverride = (choices, index) => Choose(choices, index,
                    c => c.Action.ToString(), c => c.Features, c => c.Action is ExplorationAction.Scout or ExplorationAction.Expand);
                break;
            case "combat":
                Manager<CombatManager>(match).DecisionOverride = (choices, index) =>
                    choices[index].Action is CombatAction.Retreat or CombatAction.Defend ? index :
                    Choose(choices, index, c => "Pressure second oil field", c => c.Features,
                        c => c.Action == CombatAction.AttackStructure && c.Features[CombatFeatures.EconomicTarget] >= .99 &&
                            c.Target != choices[index].Target);
                break;
            default: throw new ArgumentException("Unknown policy.");
        }

        /// <summary>Compares the incumbent with one feasible challenger using only current player evidence.</summary>
        int Choose<T>(IReadOnlyList<T> choices, int index, Func<T, string> name, Func<T, double[]> encode, Func<T, bool> allowed)
        {
            if (Tick >= 0 || strategy.Controller.Current?.IsEmergency == true) return index;
            for (int i = 0; i < choices.Count; i++)
            {
                if (i == index || !allowed(choices[i])) continue;
                var first = encode(choices[index]);
                var second = encode(choices[i]);
                if (first.SequenceEqual(second)) continue;
                First = first;
                Second = second;
                Tick = match.CurrentTick;
                Objective = name(choices[i]);
                return intervene ? i : index;
            }
            return index;
        }
    }
}
