using GameCoreLib.Multiplayer;
using GameCoreLib.Actions;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Managers;
using GameAi.AiBotNeon.Strategy;
using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Enums;
using Microsoft.Xna.Framework;
using GameAi.AiBotNeon.Learning;
using GameAi.AiBotNeon.Planning;
using GameCoreLib;
using GameCoreLib.Production;

namespace GameAi.AiBotNeon.Exploration;

/// <summary>Owns one scout and preserves neural source permissions through the single economic spender.</summary>
public sealed partial class ExplorationManager(NeuralExplorationModel model, EnemyKnowledge knowledge,
    Func<Guid, bool> reserved, bool motorized = false) : GameManager
{
    /// <summary>Optionally selects a legal alternative for a matched offline trial.</summary>
    public Func<IReadOnlyList<ExplorationChoice>, int, int>? DecisionOverride { get; set; }

    private readonly Dictionary<Point, int> _seen = [];
    private readonly Dictionary<Point, int> _postponed = [];
    private readonly Dictionary<Guid, int> _postponedSources = [];
    /// <summary>Forwards lost scouting routes to the owning player only.</summary>
    internal StrategicMemory? RouteHistory { get; set; }

    private readonly HashSet<Guid> _claimed = [];
    private readonly HashSet<Guid> _group = [];
    private readonly Dictionary<Guid, AiOilPatchObservation> _knownSources = [];
    private EconomyDefinitions _definitions = null!;
    private ExplorationChoice? _scout;
    private int _nextDecision;
    private int _cursor;
    private int _lastProgressTick;
    private double _distance = double.MaxValue;
    private int? _lostTick;
    private int? _sourceCommittedTick;
    private Guid? _sourceWatcher;
    private Guid? _watchedSource;
    private int? _sourceWaitSince;
    private int? _scoutWaitSince;
    private int _sourceSelectedTick;
    private Guid? _blockedScout;
    private int _retryScoutTick;

    /// <summary>Retains bounded feedback from fruitless waiting and completed scouting assignments.</summary>
    public ActionExperience Experience { get; } = new();
    /// <summary>Requests one affordable aircraft when ground scouting cannot keep enemy locations current.</summary>
    public bool NeedsAirScout { get; private set; }

    public EnemyKnowledge Knowledge => knowledge;
    public IReadOnlyCollection<AiOilPatchObservation> KnownSources => _knownSources.Values;
    public IReadOnlySet<Guid> ClaimedUnits => _claimed;
    public Guid? SelectedSource { get; private set; }
    public int ScoutLosses { get; private set; }
    public int? LastRecoveryTicks { get; private set; }
    public int RejectedCommands { get; private set; }
    public int AcceptedCommands { get; private set; }
    public IReadOnlyList<ExplorationChoice> LastCandidates { get; private set; } = [];
    public IReadOnlyList<double> LastScores { get; private set; } = [];
    /// <summary>Explicit offline teacher injection; ordinary players always use the neural model.</summary>
    public Func<IReadOnlyList<ExplorationChoice>, int>? TrainingPolicy { get; set; }
    /// <summary>Observes detached decisions for training and deterministic evaluation.</summary>
    public Action<IReadOnlyList<ExplorationChoice>, int>? DecisionObserver { get; set; }

    /// <inheritdoc/>
    protected override void OnPrepare(AiWorldView world)
    {
        _definitions = GameEconomyDefinitions.Capture(world);
        knowledge.Observe(world);
    }

    /// <inheritdoc/>
    protected override void OnDecide(AiWorldView world, AiCommandIssuer commands)
    {
        _claimed.Clear();
        if (_scout is { Group: true })
            foreach (var memberId in _group.Where(memberId => world.OwnUnitObservations.Any(unit => unit.Id == memberId) && !reserved(memberId))) _claimed.Add(memberId);
        else if (_scout?.Unit is { } existing) _claimed.Add(existing);
        knowledge.Observe(world);
        foreach (var sourceObservation in world.VisibleOilPatchObservations) _knownSources[sourceObservation.Id] = sourceObservation;
        Reconcile(world);
        RetainSourceVision(world);
        if (world.CurrentTick < _nextDecision) return;
        _nextDecision = world.CurrentTick + 160;
        for (int y = 6; y < world.MapView.HeightInTiles - 2; y += 12)
            for (int x = 6; x < world.MapView.WidthInTiles - 2; x += 12)
                if (world.MapView.GetVisibility(x, y) == FogOfWarTileState.Visible) _seen[new(x, y)] = world.CurrentTick;

        // An accepted deployment is an execution commitment, not a fresh spatial policy choice.
        bool deploying = SelectedSource is { } source && world.OwnUnitObservations.Any(unit => unit.TargetEntityId == source &&
            unit.PendingActionKind == UnitActionKind.DeployOilExtractor);
        if (!deploying && _sourceCommittedTick is null &&
            (SelectedSource is null || world.CurrentTick - _sourceSelectedTick >= 60 * GameRules.TicksPerSecond))
        {
            var expansion = Select(world, ExplorationCandidates.Sources(world, knowledge, _definitions, SelectedSource, _cursor, _postponedSources), expansion: true);
            if (SelectedSource != expansion.Source) _sourceSelectedTick = world.CurrentTick;
            SelectedSource = expansion.Source;
            RetainSourceVision(world);
        }

        int infantry = _definitions.Roles[BuildOrderRoles.InfantryType1];
        bool needsScout = ExplorationCandidates.IncomeNeed(world) > 0;
        var groundScouts = world.OwnUnitObservations.Where(unit => unit.DefinitionId == infantry && !unit.IsLeavingProducer &&
            unit.ContainerEntityId is null && unit.Id != _sourceWatcher && !reserved(unit.Id) && (unit.TargetEntityId is null || unit.Id == _scout?.Unit ||
                needsScout && !world.VisibleEnemyUnitObservations.Any(enemy => CombatCandidates.Distance(unit.Position, enemy.Position) < 12)))
            .OrderByDescending(unit => unit.Id == _scout?.Unit).ThenByDescending(CombatStrength.HealthFraction)
            .ThenBy(unit => unit.Id).Take(2).ToArray();
        if (motorized && groundScouts.Length > 1)
        {
            // A new destination resets the movement counter even if the scout is still boxed in.
            if (_scout is { Group: false } && groundScouts[0].Id == _scout.Unit &&
                groundScouts[0].BlockedMovementTicks >= 6 * GameRules.TicksPerSecond)
            {
                _blockedScout = _scout.Unit;
                _retryScoutTick = world.CurrentTick + 60 * GameRules.TicksPerSecond;
            }
            if (world.CurrentTick < _retryScoutTick)
                groundScouts = groundScouts.Where(unit => unit.Id != _blockedScout).ToArray();
        }
        var groundChoices = ExplorationCandidates.Scouts(world, knowledge, groundScouts, _seen, _cursor, _scout, _postponed, SelectedSource, knownSources: KnownSources);
        bool missingContact = !world.VisibleEnemyStructureObservations.Any() &&
            !knowledge.Contacts.Any(contact => contact.Building && world.CurrentTick - contact.SeenTick < 1200);
        bool noFrontier = !groundChoices.Any(choice => choice.Unit is not null &&
            (choice.Features[ExplorationFeatures.Information] > 0 || choice.Features[ExplorationFeatures.KnownContact] > 0));
        bool disconnected = groundScouts.Length > 0 && knowledge.Contacts.Where(contact => contact.Building)
            .OrderByDescending(contact => contact.SeenTick).Take(2).Any(contact =>
                RouteEvidence.Inspect(world, groundScouts[0], contact.Position).Access is GroundAccess.Blocked or GroundAccess.Unexplored);
        NeedsAirScout = disconnected || missingContact && (noFrontier || world.CurrentTick >= 120 * GameRules.TicksPerSecond);
        var airScout = world.OwnUnitObservations.Where(unit => unit.Kind == ProductionProductKind.Aircraft &&
            UnitDefinitionCatalog.Get(unit.DefinitionId).TransportCapacity == 0 && !unit.IsLeavingProducer &&
            !reserved(unit.Id) && unit.ContainerEntityId is null && CombatStrength.HealthFraction(unit) >= 0.65 &&
            (NeedsAirScout || unit.Id == _scout?.Unit))
            .OrderByDescending(unit => unit.Id == _scout?.Unit).ThenBy(unit => unit.Id).FirstOrDefault();
        var units = airScout is null ? groundScouts : new[] { airScout }.Concat(groundScouts.Take(1)).ToArray();
        var group = world.OwnUnitObservations.Where(unit => Composition.ArmyCapabilities.IsCombatUnit(unit.DefinitionId) &&
            unit.RepairBayEntityId is null && !unit.IsLeavingProducer &&
            unit.ContainerEntityId is null && unit.Id != _sourceWatcher && !reserved(unit.Id)).OrderBy(unit => unit.Id).Take(48).ToArray();
        // Leave an outmatched force under combat control instead of scouting with every reinforcement.
        if (motorized && group.Length > 1 && knowledge.Contacts.Sum(contact => contact.Power) > group.Sum(CombatStrength.Power))
            group = [];
        var choice = Select(world, ExplorationCandidates.Scouts(world, knowledge, units, _seen, _cursor++, _scout, _postponed, SelectedSource, group, KnownSources));
        if (choice.Unit is not { } id)
        {
            Release(world, commands);
            return;
        }
        var scout = world.OwnUnitObservations.Single(unit => unit.Id == id);
        if (_scout?.Unit != id) Release(world, commands);
        bool same = _scout?.Unit == id && _scout.Group == choice.Group && CombatCandidates.Distance(_scout.Destination, choice.Destination) < 2;
        if (!same || scout.PendingActionKind is null && CombatCandidates.Distance(scout.Position, choice.Destination) > 2)
        {
            if (commands.RemainingBudget == 0) return;
            if (choice.Group)
            {
                var result = commands.MoveGroup(group.Select(unit => unit.Id).ToArray(), choice.Destination);
                RejectedCommands += result.RejectedCount;
                AcceptedCommands += result.AcceptedCount;
                if (!result.Accepted) return;
            }
            else
            {
                var result = commands.Move(id, choice.Destination);
                if (!result.Accepted) { RejectedCommands++; return; }
                AcceptedCommands++;
            }
            // Reissuing a cancelled move is not progress and must not renew the stall deadline.
            if (!same)
            {
                _lastProgressTick = world.CurrentTick;
                _distance = double.MaxValue;
            }
        }
        _scout = choice;
        if (choice.Group)
        {
            _group.Clear();
            foreach (var member in group) { _group.Add(member.Id); _claimed.Add(member.Id); }
        }
        else _claimed.Add(id);
        RetainSourceVision(world);
        if (_lostTick is { } lost) { LastRecoveryTicks = world.CurrentTick - lost; _lostTick = null; }
    }

    /// <summary>Withdraws invalid sources and lost scouts; movement stalls temporarily exclude only the failed destination.</summary>
    private void Reconcile(AiWorldView world)
    {
        if (SelectedSource is { } source && world.VisibleOilPatchObservations.FirstOrDefault(patch => patch.Id == source) is { } patch &&
            (patch.IsBurning || patch.OilContent == 0 || patch.IsOccupied && !world.OwnUnitObservations.Any(unit => unit.TargetEntityId == source)))
        {
            SelectedSource = null;
            _sourceCommittedTick = null;
        }
        if (_sourceCommittedTick is { } committed && world.CurrentTick - committed >= 16000)
        {
            if (SelectedSource is { } failed) _postponedSources[failed] = world.CurrentTick + 1200;
            SelectedSource = null;
            _sourceCommittedTick = null;
        }
        foreach (var postponedSourceId in _postponedSources.Where(pair => pair.Value <= world.CurrentTick).Select(pair => pair.Key).ToArray())
            _postponedSources.Remove(postponedSourceId);
        foreach (var point in _postponed.Where(pair => pair.Value <= world.CurrentTick).Select(pair => pair.Key).ToArray())
            _postponed.Remove(point);
        if (_scout?.Unit is not { } id) return;
        var unit = world.OwnUnitObservations.FirstOrDefault(unit => unit.Id == id);
        if (unit is null)
        {
            Experience.Record(Context(_scout), world.CurrentTick, -1);
            RouteHistory?.Record(_scout.Destination, world.CurrentTick, -.6, "scout");
            ScoutLosses++;
            _lostTick = world.CurrentTick;
            _claimed.Clear();
            _scout = null;
            _nextDecision = 0;
            return;
        }
        double distance = CombatCandidates.Distance(unit.Position, _scout.Destination);
        if (distance < _distance - 0.5) { _distance = distance; _lastProgressTick = world.CurrentTick; }
        var pointAtDestination = AiGeometry.GetCell(_scout.Destination);
        bool observingSource = SelectedSource is { } sourceId && world.VisibleOilPatchObservations.Any(source =>
            source.Id == sourceId && CombatCandidates.Distance(unit.Position, source.Position) <= 6);
        bool groupArrived = _scout.Group && world.OwnUnitObservations.Where(member => _group.Contains(member.Id))
            .Average(member => CombatCandidates.Distance(member.Position, _scout.Destination)) <= 12;
        if (reserved(id) || groupArrived || !observingSource && (!_scout.Group && distance <= 2 || world.CurrentTick - _lastProgressTick >= 800))
        {
            if (!reserved(id)) Experience.Record(Context(_scout), world.CurrentTick, groupArrived || distance <= 2 ? 1 : -1);
            if (distance > 2) _postponed[pointAtDestination] = world.CurrentTick + 1200;
            _claimed.Clear();
            _scout = null;
            _nextDecision = 0;
        }
    }

    /// <summary>Completes a chosen source-observation assignment until deployment no longer needs scout visibility.</summary>
    private void RetainSourceVision(AiWorldView world)
    {
        if (_sourceWatcher is { } watcher)
        {
            bool alive = world.OwnUnitObservations.Any(unit => unit.Id == watcher);
            if (!alive) { ScoutLosses++; _lostTick = world.CurrentTick; }
            if (!alive || reserved(watcher) || SelectedSource != _watchedSource)
            {
                _claimed.Remove(watcher);
                _sourceWatcher = null;
                _watchedSource = null;
            }
            else _claimed.Add(watcher);
        }
        if (_sourceWatcher is null && SelectedSource is { } source && _scout is { Group: false } scout && scout.Features[ExplorationFeatures.ObserveSource] == 1 &&
            world.OwnUnitObservations.FirstOrDefault(unit => unit.Id == scout.Unit) is { } unit && !reserved(unit.Id) &&
            world.VisibleOilPatchObservations.Any(patch => patch.Id == source && CombatCandidates.Distance(scout.Destination, patch.Position) <= 6))
        {
            _sourceWatcher = unit.Id;
            _watchedSource = source;
            _claimed.Add(unit.Id);
            _scout = null;
        }
    }

    /// <summary>Ranks the actual alternatives and records the selected source/unit and complete neural inputs.</summary>
    private ExplorationChoice Select(AiWorldView world, IReadOnlyList<ExplorationChoice> choices, bool expansion = false)
    {
        LastCandidates = choices;
        LastScores = choices.Select(choice => model.Score(choice.Features) +
            (TrainingPolicy is null ? Experience.Correction(Context(choice), world.CurrentTick) : 0)).ToArray();
        int selected = TrainingPolicy?.Invoke(choices) ?? Enumerable.Range(0, choices.Count).MaxBy(index => LastScores[index]);
        if (selected < 0 || selected >= choices.Count) throw new InvalidOperationException("Invalid exploration selection.");
        ref int? waiting = ref (expansion ? ref _sourceWaitSince : ref _scoutWaitSince);
        if (TrainingPolicy is null && choices[selected].Action == ExplorationAction.Wait)
        {
            waiting ??= world.CurrentTick;
            bool needed = expansion ? ExplorationCandidates.IncomeNeed(world) > 0 :
                ExplorationCandidates.IncomeNeed(world) > 0 || world.VisibleEnemyStructureObservations.Count == 0;
            if (needed && world.CurrentTick - waiting >= 60 * GameRules.TicksPerSecond)
            {
                var alternatives = Enumerable.Range(0, choices.Count).Where(index => choices[index].Action != ExplorationAction.Wait &&
                    choices[index].Features[ExplorationFeatures.ObservedRisk] <= 0.1 &&
                    (expansion || choices[index].Features[ExplorationFeatures.Information] > 0 ||
                        choices[index].Features[ExplorationFeatures.KnownContact] > 0)).ToArray();
                if (alternatives.Length > 0)
                {
                    Experience.Record(Context(choices[selected]), world.CurrentTick, -1);
                    selected = alternatives.MaxBy(index => LastScores[index]);
                }
            }
        }
        selected = DecisionOverride?.Invoke(choices, selected) ?? selected;
        if (choices[selected].Action != ExplorationAction.Wait) waiting = null;
        DecisionObserver?.Invoke(choices, selected);
        var choice = choices[selected];
        if (world.Decisions.IsEnabled) world.Decisions.Record(Name, choice.Action.ToString(), "neural spatial ranking",
            values: new Dictionary<string, object?> { ["policy"] = TrainingPolicy is null ? nameof(NeuralExplorationModel) : "OfflineExplorationTeacher",
                ["seed"] = model.Seed, ["source"] = choice.Source, ["unit"] = choice.Unit, ["scores"] = LastScores,
                ["alternatives"] = choices.Select(candidate => new { candidate.Action, candidate.Unit, candidate.Source, candidate.Group,
                    X = candidate.Destination.X.RawValue, Y = candidate.Destination.Y.RawValue, candidate.Features }).ToArray() });
        return choice;
    }

    /// <summary>Separates waiting, scouting and expansion feedback without memorizing map coordinates.</summary>
    private static string Context(ExplorationChoice choice) => $"{choice.Action}:{choice.Features[ExplorationFeatures.IsExpansion] > 0}:{choice.Features[ExplorationFeatures.NeedsIncome] > 0}";

    /// <summary>Stops an abandoned scout before releasing command ownership to combat or gathering.</summary>
    private void Release(AiWorldView world, AiCommandIssuer commands)
    {
        if (_scout?.Unit is { } id && world.OwnUnitObservations.Any(unit => unit.Id == id && unit.PendingActionKind is not null) &&
            !reserved(id) && commands.RemainingBudget > 0)
        {
            if (_scout.Group)
            {
                var result = commands.StopGroup(_group.Where(member => world.OwnUnitObservations.Any(unit => unit.Id == member) && !reserved(member)).ToArray());
                AcceptedCommands += result.AcceptedCount;
                RejectedCommands += result.RejectedCount;
            }
            else
            {
                var result = commands.Stop(id);
                if (result.Accepted) AcceptedCommands++; else RejectedCommands++;
            }
        }
        // Keep a stopped unit reserved for this decision so combat cannot overwrite that command.
        _scout = null;
    }

    /// <summary>Pins the selected source once the spender accepts its vehicle production or deployment.</summary>
    public void CommitSource(int tick)
    {
        if (SelectedSource is not null) _sourceCommittedTick ??= tick;
    }

    /// <summary>Retains the selected identity in demand; existing routes remain maintainable, and spending stays neural.</summary>
    public StrategyPlan Apply(AiWorldView world, StrategyPlan plan)
    {
        var allowed = world.VisibleOilPatchObservations.Where(source => world.OwnStructureObservations.Any(building =>
            building.DefinitionId == _definitions.Roles[BuildOrderRoles.OilExtractor] && GameEconomyGeometry.SameTile(building.Position, source.Position)))
            .Select(source => source.Id).ToList();
        var capacity = plan.Demand.Capacity;
        if (SelectedSource is { } selected)
        {
            allowed.Add(selected);
            capacity = capacity with { MaximumActiveSources = Math.Max(2, capacity.MaximumActiveSources),
                TankersPerSource = Math.Max(2, capacity.TankersPerSource), DesiredIncomePerSecond = Math.Max(4, capacity.DesiredIncomePerSecond) };
        }
        var goals = plan.Demand.Goals.ToList();
        int infantry = _definitions.Roles[BuildOrderRoles.InfantryType1];
        // Without a replacement scout an exhausted camp can never discover the next source.
        if (!world.OwnUnitObservations.Any(unit => unit.DefinitionId == infantry) &&
            goals.OfType<EconomyUnitGoal>().All(goal => goal.ProductId != infantry) &&
            ExplorationCandidates.IncomeNeed(world) > 0)
            goals.Add(new EconomyUnitGoal(StrategyCandidates.GoalId(infantry, 0), infantry, 1, EconomyGoalPriority.Urgent));
        return new(plan.Kind, new(goals, capacity), plan.ResourceReserve, allowed, plan.IsEmergency, plan.Reason);
    }

    /// <inheritdoc/>
    internal override void DescribeState(ICollection<AiStateEntry> entries) => entries.Add(new(Name, "Exploration",
        new Dictionary<string, object?> { ["scout"] = _scout?.Unit, ["source"] = SelectedSource, ["sourceWatcher"] = _sourceWatcher,
            ["losses"] = ScoutLosses, ["recoveryTicks"] = LastRecoveryTicks, ["rejected"] = RejectedCommands,
            ["needsAirScout"] = NeedsAirScout, ["learnedExploration"] = Experience.Outcomes,
            ["contacts"] = knowledge.Contacts.Count(), ["searchContacts"] = knowledge.SearchContacts.Count(), ["knownSources"] = KnownSources.Select(source => source.Id).ToArray() }));
}
