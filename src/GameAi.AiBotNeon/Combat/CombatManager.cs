using GameAi.AiBotNeon.Placement;
using GameCoreLib.Production;
using GameAi.AiBotNeon.Exploration;
using GameAi.AiBotNeon.Managers;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.Enums;
using GameCoreLib.Numerics;

namespace GameAi.AiBotNeon.Combat;

/// <summary>Owns one bounded combat group and ranks legal actions neurally, reopening safe movement after prolonged inactivity.</summary>
public sealed partial class CombatManager(NeuralCombatModel model, Func<Guid, bool>? isReserved = null, EnemyKnowledge? knowledge = null, PlacementController? placement = null) : GameManager
{
    private readonly HashSet<int> _supported = [];
    private readonly HashSet<Guid> _claimed = [];
    private readonly Dictionary<Guid, int> _postponed = [];
    private CombatChoice? _order;
    private bool _cancelOrder;
    private FixedVector2 _home;
    private int _nextDecision;
    private int _lastDecision = -80;
    private bool _urgent;
    /// <summary>Gets temporal inputs captured from permitted observations.</summary>
    public CombatSituation Situation { get; } = new();
    /// <summary>Gets bounded online feedback for accepted attack decisions.</summary>
    public CombatLearning Learning { get; } = new();
    /// <summary>Gets early reevaluations triggered by newly observed danger.</summary>
    public int UrgentEvaluations { get; private set; }
    private int _lastProgressTick;
    private double _lastDistance = double.MaxValue;
    private int _lastTargetHealth = int.MaxValue;

    public int RejectedCommands { get; private set; }
    public int AcceptedCommands { get; private set; }
    public int StalledTargets { get; private set; }
    public CombatAction? LastAction { get; private set; }
    public Guid? TargetId => _order?.Target;
    public IReadOnlySet<Guid> ClaimedUnits => _claimed;
    public IReadOnlyList<CombatChoice> LastCandidates { get; private set; } = [];
    public IReadOnlyList<double> LastScores { get; private set; } = [];
    /// <summary>Explicit offline teacher injection; null in ordinary players.</summary>
    public Func<IReadOnlyList<CombatChoice>, int>? TrainingPolicy { get; set; }
    /// <summary>Overrides one already ranked legal choice in offline experiments, retaining ordinary learning and safeguards.</summary>
    public Func<IReadOnlyList<CombatChoice>, int, int>? DecisionOverride { get; set; }

    /// <summary>Observes detached training examples without executing teacher commands.</summary>
    public Action<IReadOnlyList<CombatChoice>, int>? DecisionObserver { get; set; }

    /// <inheritdoc/>
    protected override void OnPrepare(AiWorldView world)
    {
        var definitions = GameEconomyDefinitions.Capture(world);
        foreach (var product in definitions.Products.Values.Where(product => Composition.ArmyCapabilities.IsCombatUnit(product.Id)))
            _supported.Add(product.Id);
        if (!_restored) _home = world.OwnStructureObservations.FirstOrDefault()?.Position ?? world.OwnUnitObservations.FirstOrDefault()?.Position ?? FixedVector2.FromPixels(0, 0);
    }

    /// <inheritdoc/>
    protected override void OnDecide(AiWorldView world, AiCommandIssuer commands)
    {
        knowledge?.Observe(world);
        _urgent |= Situation.Observe(world);
        Learning.Observe(world, isReserved);
        _claimed.Clear();
        MaintainRepairs(world, commands);
        var units = world.OwnUnitObservations.Where(unit => _supported.Contains(unit.DefinitionId) &&
            !unit.IsLeavingProducer && unit.ContainerEntityId is null && !_claimed.Contains(unit.Id) && isReserved?.Invoke(unit.Id) != true)
            .OrderByDescending(unit => _order is not null && unit.TargetEntityId == _order.Target && _order.Target is not null)
            .ThenBy(unit => CombatCandidates.Distance(unit.Position, _order?.Destination ?? _home)).ThenBy(unit => unit.Id).Take(48).ToArray();
        foreach (var unit in units) _claimed.Add(unit.Id);
        if (units.Length == 0 || world.CurrentTick < _nextDecision && (!_urgent || world.CurrentTick - _lastDecision < 20)) return;
        if (_urgent && world.CurrentTick < _nextDecision) UrgentEvaluations++;
        _urgent = false;
        _lastDecision = world.CurrentTick;
        _nextDecision = world.CurrentTick + 80;
        Reconcile(world, units);
        FixedVector2? rally = null;
        if (placement is not null)
        {
            int headquarters = GameAi.BuildingPlacement.Common.CampBuildingSet.Resolve(world.Faction).HeadquartersDefinitionId;
            _home = world.OwnStructureObservations.FirstOrDefault(building => building.DefinitionId == headquarters)?.Position ?? _home;
            var largest = units.OrderByDescending(unit => UnitDefinitionCatalog.Get(unit.DefinitionId).NavigationSizeInTiles).ThenBy(unit => unit.Id).First();
            rally = _order?.Action == CombatAction.Gather && units.Any(unit => placement.Learning.IsTracking(unit.Id))
                ? _order.Destination : placement.Rally(world, _home, largest.DefinitionId, largest.Position);
        }
        LastCandidates = CombatCandidates.Create(world, units, _home, _order, _postponed, knowledge, rally, placement is not null, Situation);
        if (TrainingPolicy is null && _order?.Target is { } activeTarget)
        {
            var active = LastCandidates.FirstOrDefault(candidate => candidate.Target == activeTarget && candidate.Action == _order.Action);
            if (active is not null) Learning.Track(world, units.Where(unit => unit.TargetEntityId == activeTarget).ToArray(), active);
        }
        if (_order?.Target is { } target && !LastCandidates.Any(choice => choice.Target == target))
        {
            _cancelOrder = true;
            _order = null;
        }
        if (_cancelOrder && commands.RemainingBudget > 0)
        {
            var members = units.Where(unit => unit.PendingActionKind is not null).Select(unit => unit.Id).ToArray();
            if (members.Length > 0)
            {
                var stopped = commands.StopGroup(members);
                RejectedCommands += stopped.RejectedCount;
                AcceptedCommands += stopped.AcceptedCount;
                foreach (var item in stopped.Items.Where(item => item.Accepted)) placement?.Learning.Cancel(item.EntityId);
                if (stopped.RejectedCount > 0) return;
            }
            _cancelOrder = false;
        }
        if (_cancelOrder) return;
        LastScores = LastCandidates.Select(choice => model.Score(choice.Features) +
            (TrainingPolicy is null ? Learning.Correction(choice, world.CurrentTick) : 0)).ToArray();
        int selected = TrainingPolicy?.Invoke(LastCandidates) ?? Enumerable.Range(0, LastScores.Count).MaxBy(index => LastScores[index]);
        if (selected < 0 || selected >= LastCandidates.Count) throw new InvalidOperationException("Invalid combat policy selection.");
        if (TrainingPolicy is null && world.CurrentTick - _lastProgressTick >= 1200 &&
            Situation.RecentDamage < 0.01 && Situation.RecentLosses < 0.01 &&
            units.All(unit => CombatStrength.HealthFraction(unit) >= 0.5) &&
            LastCandidates[selected].Action is CombatAction.Continue or CombatAction.Gather)
        {
            var alternatives = Enumerable.Range(0, LastCandidates.Count).Where(index =>
                LastCandidates[index].Action == CombatAction.Move &&
                LastCandidates[index].Features[CombatFeatures.DestinationPressure] < 0.1 &&
                CombatCandidates.Distance(units[0].Position, LastCandidates[index].Destination) > 4).ToArray();
            if (alternatives.Length > 0)
            {
                Learning.Experience.Record(CombatLearning.Context(LastCandidates[selected]), world.CurrentTick, -1);
                selected = alternatives.MaxBy(index => LastScores[index]);
                _lastProgressTick = world.CurrentTick;
            }
        }
        if (TrainingPolicy is null && Learning.Memory.Enabled)
        {
            var contacts = world.VisibleEnemyUnitObservations;
            Learning.Memory.Observe(world.CurrentTick, contacts.Count,
                contacts.Count(u => u.Kind == ProductionProductKind.Vehicle), contacts.Count(u => u.IsAirborne));
            selected = Learning.Memory.Reconsider(LastCandidates, LastScores, selected, world.CurrentTick);
        }
        if (DecisionOverride is not null)
        {
            selected = DecisionOverride(LastCandidates, selected);
            if ((uint)selected >= LastCandidates.Count) throw new InvalidOperationException("Invalid combat override.");
        }
        var choice = LastCandidates[selected];
        LastAction = choice.Action;
        DecisionObserver?.Invoke(LastCandidates, selected);
        if (world.Decisions.IsEnabled) world.Decisions.Record(Name, choice.Action.ToString(), "ranked legal group alternatives", values: new Dictionary<string, object?>
        {
            ["policy"] = TrainingPolicy is null ? nameof(NeuralCombatModel) : "OfflineCombatTeacher",
            ["seed"] = model.Seed, ["members"] = units.Select(unit => unit.Id).ToArray(), ["target"] = choice.Target,
            ["alternatives"] = LastCandidates.Select(candidate => new { Action = candidate.Action.ToString(), candidate.Target,
                X = candidate.Destination.X.RawValue, Y = candidate.Destination.Y.RawValue }).ToArray(),
            ["scores"] = LastScores, ["inputs"] = choice.Features,
        });
        if (choice.Action == CombatAction.Continue || commands.RemainingBudget == 0) return;
        Execute(world, commands, units, choice);
    }

    /// <summary>Releases lost targets and temporarily excludes orders with no movement or damage progress.</summary>
    private void Reconcile(AiWorldView world, IReadOnlyList<AiMobileObservation> units)
    {
        foreach (var id in _postponed.Where(pair => pair.Value <= world.CurrentTick).Select(pair => pair.Key).ToArray()) _postponed.Remove(id);
        if (_order?.Target is not { } targetId)
        {
            if (_order is null) return;
            double remaining = units.Average(unit => CombatCandidates.Distance(unit.Position, _order.Destination));
            if (remaining < _lastDistance - 1)
            {
                _lastDistance = remaining;
                _lastProgressTick = world.CurrentTick;
            }
            else if (_order.Action == CombatAction.Move && remaining > 4 && world.CurrentTick - _lastProgressTick >= 1200)
            {
                Learning.Experience.Record(CombatLearning.Context(_order), world.CurrentTick, -1);
                _order = null;
                _cancelOrder = true;
                StalledTargets++;
            }
            return;
        }
        IAiObservation? target = world.VisibleEnemyUnitObservations.FirstOrDefault(unit => unit.Id == targetId);
        target ??= world.VisibleEnemyStructureObservations.FirstOrDefault(building => building.Id == targetId);
        if (target is null) { _cancelOrder = true; _order = null; return; }
        double distance = units.Average(unit => CombatCandidates.Distance(unit.Position, target.Position));
        int health = CombatStrength.Health(target);
        if (distance < _lastDistance - 1 || health < _lastTargetHealth)
        {
            _lastProgressTick = world.CurrentTick;
            _lastDistance = distance;
            _lastTargetHealth = health;
        }
        else if (world.CurrentTick - _lastProgressTick >= 1200)
        {
            Learning.Memory.Record(_order.Destination, world.CurrentTick, -1, "blocked", targetId);
            _postponed[targetId] = world.CurrentTick + 1200;
            StalledTargets++;
            _cancelOrder = true;
            _order = null;
        }
    }

    /// <summary>Submits at most one group command, filtering members through current command legality.</summary>
    private void Execute(AiWorldView world, AiCommandIssuer commands, AiMobileObservation[] units, CombatChoice choice)
    {
        bool attack = choice.Action is CombatAction.AttackUnit or CombatAction.AttackStructure or CombatAction.Defend;
        var members = attack
            ? units.Where(unit => unit.TargetEntityId != choice.Target && world.Spatial.EvaluateAttack(unit.Id, choice.Target!.Value).CanIssueOrder &&
                CombatCandidates.Reach(world, unit, choice.Destination) is not null).Select(unit => unit.Id).ToArray()
            : units.Where(unit => unit.PendingActionKind is not null || CombatCandidates.Distance(unit.Position, choice.Destination) > 3)
                .Where(unit => choice.Action != CombatAction.Gather || placement?.Learning.IsTracking(unit.Id) != true)
                .Where(unit => _order?.Action != choice.Action || CombatCandidates.Distance(unit.Destination, choice.Destination) > 3 || unit.BlockedMovementTicks >= 400)
                .Where(unit => CombatCandidates.Reach(world, unit, choice.Destination) is not null)
                .Select(unit => unit.Id).ToArray();
        if (members.Length > 0)
        {
            var result = attack ? commands.AttackGroup(members, choice.Target!.Value) : commands.MoveGroup(members, choice.Destination);
            RejectedCommands += result.RejectedCount;
            AcceptedCommands += result.AcceptedCount;
            if (placement is not null)
                foreach (var item in result.Items.Where(item => item.Accepted))
                {
                    if (choice.Action == CombatAction.Gather)
                        placement.TrackRally(world, units.First(unit => unit.Id == item.EntityId), choice.Destination, formation: true);
                    else
                        placement.Learning.Cancel(item.EntityId);
                }
            if (!result.Accepted) return;
            if (_order?.Target != choice.Target || _order?.Action != choice.Action) Learning.Finish(world.CurrentTick);
            if (attack && TrainingPolicy is null)
                Learning.Track(world, units.Where(unit => result.Items.Any(item => item.Accepted && item.EntityId == unit.Id)).ToArray(), choice);
        }
        if (_order?.Target != choice.Target || _order?.Action != choice.Action)
        {
            _lastProgressTick = world.CurrentTick;
            _lastDistance = double.MaxValue;
            _lastTargetHealth = int.MaxValue;
        }
        _order = choice;
    }

    /// <inheritdoc/>
    internal override void DescribeState(ICollection<AiStateEntry> entries) => entries.Add(new(Name, "GroundGroup",
        new Dictionary<string, object?> { ["action"] = LastAction?.ToString(), ["target"] = TargetId,
            ["members"] = _claimed.Order().ToArray(), ["rejected"] = RejectedCommands, ["stalledTargets"] = StalledTargets,
            ["urgentEvaluations"] = UrgentEvaluations, ["learnedEngagements"] = Learning.Experience.Outcomes }));
}
