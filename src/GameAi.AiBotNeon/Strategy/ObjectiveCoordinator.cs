using GameAi.AiBotNeon.Air;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Exploration;
using GameAi.AiBotNeon.Managers.Strategy;
using GameAi.BuildOrder;
using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Strategy;

/// <summary>Proposes bounded objectives from legal manager menus. The experiment never submits a command.</summary>
public sealed class ObjectiveCoordinator
{
    /// <summary>Describes a feasible objective for diagnostics, independent of any scenario identity.</summary>
    public sealed record Proposal(string Kind, double Value, long Cost, Guid? Target = null);

    private readonly Dictionary<string, Proposal> _choices = [];
    private readonly List<Proposal> _selected = [];
    private bool _blocked;
    private long _funds;
    private long _expansionCost = long.MaxValue;

    /// <summary>Gets the last proposal of each kind for offline comparison.</summary>
    public IReadOnlyCollection<Proposal> Proposals => _choices.Values;

    /// <summary>Gets the bounded sequence of changes actually selected.</summary>
    public IReadOnlyList<Proposal> Sequence => _selected;

    /// <summary>Connects an experimental controller to a single player. Managers retain emergency, legality and ownership checks.</summary>
    public void Attach(StrategyManager strategy, ExplorationManager exploration, CombatManager combat, AirMissionManager air)
    {
        air.PrioritizeTransport = (view, transport, raid) =>
        {
            _blocked = exploration.NeedsAirScout || combat.StalledTargets > 0 &&
                !combat.LastCandidates.Any(c => c.Action == CombatAction.AttackStructure);
            if (!_blocked) return false;
            if (transport.HasValue) Offer(new("transport route", 1, 0));
            if (raid.HasValue) Offer(new("air route", 1.0 / (1 + view.EnemyAirDefenses), 0));
            // The air manager still checks actual lanes, capacity, prerequisites and remaining funds.
            return transport.HasValue && (raid == null || view.EnemyAirDefenses > 0 || view.VisibleEnemyStrength < 4);
        };
        strategy.Controller.DecisionOverride = (view, definitions, plans, index) =>
        {
            _funds = Math.Max(0, view.Economy.Resources - view.OutstandingCosts - view.ResourceReserve);
            int extractor = definitions.Roles[BuildOrderRoles.OilExtractor];
            _expansionCost = definitions.Products.Values.FirstOrDefault(p => p.DeploymentTarget == extractor)?.Cost ?? long.MaxValue;
            _blocked = exploration.NeedsAirScout || combat.StalledTargets > 0 &&
                !combat.LastCandidates.Any(c => c.Action == CombatAction.AttackStructure);
            if (air.Transport != null) Choose(new("transport", 1, 0, air.Transport.Target));
            if (air.Raid != null) Choose(new("air raid", 1, 0, air.Raid.Target));
            var scores = new List<(int Index, Proposal Plan)>();
            for (int i = 0; i < plans.Count; i++)
            {
                var plan = plans[i];
                if (plan.ResourceReserve > _funds) continue;
                if (plan.Kind == StrategyKind.Growth && view.Sources.Any(s => !s.Own && s.Allowed && s.Oil > 0)
                    && _expansionCost <= _funds - plan.ResourceReserve)
                    scores.Add((i, new("expansion", 1.0 / (1 + view.ActiveSources), _expansionCost + plan.ResourceReserve)));
                if (plan.Kind is StrategyKind.Production or StrategyKind.MixedArmy && !_blocked)
                    scores.Add((i, new("ground pressure", Math.Min(1, view.ArmyCount(definitions) / 20.0), plan.ResourceReserve)));
            }
            foreach (var proposal in scores) Offer(proposal.Plan);
            if (scores.Count == 0) return index;
            var best = scores.MaxBy(s => s.Plan.Value);
            Choose(best.Plan);
            return best.Index;
        };
        exploration.DecisionOverride = (menu, index) =>
        {
            if (strategy.Controller.Current?.IsEmergency == true) return index;
            var choices = new List<(int Index, Proposal Plan)>();
            for (int i = 0; i < menu.Count; i++)
            {
                var option = menu[i];
                bool expand = option.Action == ExplorationAction.Expand;
                if (!expand && option.Action != ExplorationAction.Scout || expand && _expansionCost > _funds) continue;
                double[] f = option.Features;
                double value = (expand ? f[ExplorationFeatures.OilStock] : f[ExplorationFeatures.Information])
                    - f[ExplorationFeatures.ObservedRisk] - .2 * f[ExplorationFeatures.TravelCost];
                choices.Add((i, new(expand ? "expansion" : "scout", value, expand ? _expansionCost : 0, option.Source)));
            }
            if (choices.Count == 0) return index;
            var best = choices.MaxBy(c => c.Plan.Value);
            Offer(best.Plan);
            if (best.Plan.Value <= 0) return index;
            Choose(best.Plan);
            return best.Index;
        };
        if (strategy.Composition != null)
            strategy.Composition.DecisionOverride = (menu, index) =>
            {
                if (!_blocked || strategy.LastObservation is not { } observation) return index;
                long funds = observation.Economy.Resources - observation.OutstandingCosts - observation.ResourceReserve;
                for (int i = 0; i < menu.Count; i++)
                {
                    if (menu[i].Action != CompositionAction.AirSupport || menu[i].MissingCost > funds) continue;
                    Choose(new("air support", 1, menu[i].MissingCost));
                    return i;
                }
                return index;
            };
        combat.DecisionOverride = (menu, index) =>
        {
            if (strategy.Controller.Current?.IsEmergency == true ||
                (menu[index].ContinuedAction ?? menu[index].Action) is CombatAction.Defend or CombatAction.Retreat) return index;
            var oil = Enumerable.Range(0, menu.Count).Where(i => menu[i].Action == CombatAction.AttackStructure &&
                menu[i].Features[CombatFeatures.EconomicTarget] >= .99).ToArray();
            if (oil.Length < 2)
            {
                if (menu[index].Target.HasValue) Choose(new("ground pressure", 1, 0, menu[index].Target));
                return index;
            }
            int target = oil.MaxBy(i => Value(menu[i]));
            var proposal = new Proposal("oil pressure", Value(menu[target]), 0, menu[target].Target);
            Offer(proposal);
            if (menu[target].Target == menu[index].Target || Value(menu[target]) < Value(menu[index]) + .15) return index;
            Choose(proposal);
            return target;
        };
    }

    /// <summary>Favors exposed targets that can be finished quickly by a connected group.</summary>
    private static double Value(CombatChoice c) => c.Features[CombatFeatures.EconomicTarget] -
        c.Features[CombatFeatures.TargetHealth] - c.Features[CombatFeatures.DestinationPressure] -
        .2 * c.Features[CombatFeatures.TravelDistance];

    /// <summary>Updates diagnostics without retaining a world reference.</summary>
    private void Offer(Proposal plan) => _choices[plan.Kind] = plan;

    /// <summary>Retains the most recent changes while avoiding repeated copies of a held objective.</summary>
    private void Choose(Proposal plan)
    {
        Offer(plan);
        if (_selected.Count > 0 && _selected[^1].Kind == plan.Kind && _selected[^1].Target == plan.Target) return;
        if (_selected.Count == 32) _selected.RemoveAt(0);
        _selected.Add(plan);
    }
}
