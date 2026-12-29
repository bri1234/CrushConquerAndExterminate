using System.Text.Json;
using GameAi.AiBotNeon.Combat;
using GameAi.EconomyModel.Game;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotNeon.Placement;

/// <summary>Learns bounded rally preferences from this player's accepted movement orders within one match.</summary>
public sealed class RallyLearning
{
    /// <summary>Duration of one accepted movement trial, including time spent at the rally.</summary>
    public const int ObservationTicks = 20 * GameRules.TicksPerSecond;
    /// <summary>Half-life of a learned preference in simulation ticks.</summary>
    public const int DecayTicks = 120 * GameRules.TicksPerSecond;
    /// <summary>Largest absolute adjustment to a neural score.</summary>
    public const double MaximumCorrection = 0.5;
    private const int Capacity = 128;
    private const int ExplorationInterval = 30 * GameRules.TicksPerSecond;
    private const double ExplorationMargin = 0.15;
    private readonly Dictionary<Context, Experience> _experience = [];
    private readonly Dictionary<Guid, Journey> _journeys = [];
    private readonly List<Completed> _completed = [];
    private int _nextExplorationTick = ExplorationInterval;
    private int _explorationCursor;

    /// <summary>Allows controlled evaluation against the unchanged neural policy.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Allows independent comparison of exploration and learned score corrections.</summary>
    public bool ExplorationEnabled { get; set; } = true;

    /// <summary>Gets the number of completed, attributable movement observations.</summary>
    public int Outcomes { get; private set; }

    /// <summary>Gets the number of accepted movements still awaiting their result.</summary>
    public int PendingCount => _journeys.Count;

    /// <summary>Reports an active observation window so a gathering group can finish its trial.</summary>
    public bool IsTracking(Guid unitId) => Enabled && _journeys.ContainsKey(unitId);

    /// <summary>Gets a decaying correction for this site, unit type and observed threat/congestion context.</summary>
    public double Correction(PlacementChoice choice, int unitDefinition, int tick)
    {
        if (!Enabled || choice.Kind != PlacementKind.Rally || choice.Anchor is null) return 0;
        return _experience.TryGetValue(Key(choice, unitDefinition), out var experience)
            ? MaximumCorrection * Decayed(experience, tick) : 0;
    }

    /// <summary>Occasionally tries a similarly scored legal site; waiting and more exposed sites are never exploration targets.</summary>
    public int Select(IReadOnlyList<PlacementChoice> choices, IReadOnlyList<double> scores, int tick)
    {
        int best = Enumerable.Range(0, scores.Count).MaxBy(index => scores[index]);
        if (!Enabled || !ExplorationEnabled || choices[best].Anchor is null || tick < _nextExplorationTick) return best;

        var alternatives = Enumerable.Range(0, choices.Count).Where(index => index != best &&
            choices[index].Anchor is not null && scores[index] >= scores[best] - ExplorationMargin &&
            choices[index].Features[PlacementFeatures.Exposure] <= choices[best].Features[PlacementFeatures.Exposure]).ToArray();
        if (alternatives.Length == 0) return best;

        _nextExplorationTick = tick + ExplorationInterval;
        int selected = alternatives[_explorationCursor % alternatives.Length];
        _explorationCursor = (_explorationCursor + 1) % Capacity;
        return selected;
    }

    /// <summary>Updates one context from a normalized observed result; never changes shared neural weights.</summary>
    public void RecordOutcome(PlacementChoice choice, int unitDefinition, int tick, double reward)
    {
        if (!double.IsFinite(reward) || reward is < -1 or > 1) throw new ArgumentOutOfRangeException(nameof(reward));
        if (!Enabled || choice.Kind != PlacementKind.Rally || choice.Anchor is null) return;

        var key = Key(choice, unitDefinition);
        double previous = _experience.TryGetValue(key, out var experience) ? Decayed(experience, tick) : 0;
        if (!_experience.ContainsKey(key) && _experience.Count >= Capacity)
            _experience.Remove(OrderedExperience().MinBy(pair => pair.Value.Tick).Key);
        _experience[key] = new(previous + 0.25 * (reward - previous), tick);
        Outcomes++;
    }

    /// <summary>Starts feedback only after a movement command was accepted, preserving repeated orders to the same site.</summary>
    public void Track(AiWorldView world, AiMobileObservation unit, PlacementChoice choice, bool formation = false)
    {
        if (!Enabled || choice.Anchor is not { } anchor) return;
        if (_journeys.TryGetValue(unit.Id, out var existing) && existing.Choice.Anchor == anchor) return;
        if (!_journeys.ContainsKey(unit.Id) && _journeys.Count + _completed.Count >= Capacity) return;

        double distance = CombatCandidates.Distance(unit.Position, AiGeometry.GetPosition(anchor));
        var route = world.Spatial.FindPathCost(unit.DefinitionId, AiGeometry.GetCell(unit.Position), anchor, 4096);
        double tiles = route.Cost is { } cost ? cost / 10.0 : distance;
        double pixelsPerSecond = UnitDefinitionCatalog.Get(unit.DefinitionId).MovementSpeed * 30.0 / 32;
        int expectedTicks = (int)Math.Clamp(tiles * 32 / pixelsPerSecond * GameRules.TicksPerSecond,
            2 * GameRules.TicksPerSecond, 60 * GameRules.TicksPerSecond);
        _journeys[unit.Id] = new(choice with { Features = (double[])choice.Features.Clone() }, unit.DefinitionId,
            world.CurrentTick, unit.HitPoints, unit.MaximumHitPoints, distance, null, 0, 0,
            formation ? null : AiGeometry.GetPosition(anchor), expectedTicks);
    }

    /// <summary>Discards feedback when another manager or command takes ownership of a unit.</summary>
    public void Cancel(Guid unitId) => _journeys.Remove(unitId);

    /// <summary>Measures arrival, travel delay, blocked movement and damage using only permitted own-unit observations.</summary>
    public void Observe(AiWorldView world, Func<Guid, bool>? isReserved = null)
    {
        if (!Enabled) { _journeys.Clear(); _completed.Clear(); return; }
        if (_journeys.Count == 0 && _completed.Count == 0) return;
        var units = world.OwnUnitObservations.ToDictionary(unit => unit.Id);
        foreach (var pair in _journeys.OrderBy(pair => pair.Key).ToArray())
        {
            var journey = pair.Value;
            int elapsed = world.CurrentTick - journey.StartTick;
            if (elapsed <= 0) continue;
            if (isReserved?.Invoke(pair.Key) == true) { Cancel(pair.Key); continue; }
            if (!units.TryGetValue(pair.Key, out var unit))
            {
                Complete(pair.Key, journey, world.CurrentTick, -1);
                continue;
            }

            // Group commands assign individual formation destinations on the next simulation tick.
            var destination = journey.Destination ?? unit.Destination;
            if (unit.PendingActionKind is not null || unit.ContainerEntityId is not null ||
                CombatCandidates.Distance(unit.Destination, destination) > 1)
            {
                Cancel(pair.Key);
                continue;
            }

            double distance = CombatCandidates.Distance(unit.Position, destination);
            journey = journey with
            {
                ArrivalTicks = journey.ArrivalTicks ?? (distance <= 3 ? elapsed : null),
                Damage = Math.Max(journey.Damage, Math.Max(0, journey.InitialHealth - unit.HitPoints)),
                BlockedTicks = Math.Max(journey.BlockedTicks, unit.BlockedMovementTicks),
                Destination = destination,
            };
            _journeys[pair.Key] = journey;
            if (elapsed < Math.Max(ObservationTicks, journey.ExpectedTicks + 10 * GameRules.TicksPerSecond)) continue;

            double progress = Math.Clamp(1 - distance / Math.Max(1, journey.InitialDistance), 0, 1);
            double travel = journey.ArrivalTicks is int arrival
                ? 1 - 0.5 * Math.Clamp((arrival - journey.ExpectedTicks) / (double)ObservationTicks, 0, 1) : 0.5 * progress - 0.5;
            double damage = (double)journey.Damage / Math.Max(1, journey.MaximumHealth);
            double blocked = Math.Min(1, (double)journey.BlockedTicks / (5 * GameRules.TicksPerSecond));
            Complete(pair.Key, journey, world.CurrentTick, Math.Clamp(travel - 2 * damage - 0.75 * blocked, -1, 1));
        }
        foreach (var group in _completed.GroupBy(item => (Context: Key(item.Journey.Choice, item.Journey.UnitDefinition), item.Journey.StartTick)).ToArray())
        {
            if (_journeys.Values.Any(journey => journey.StartTick == group.Key.StartTick && Key(journey.Choice, journey.UnitDefinition) == group.Key.Context)) continue;
            var first = group.First().Journey;
            RecordOutcome(first.Choice, first.UnitDefinition, world.CurrentTick, group.Average(item => item.Reward));
            foreach (var item in group) _completed.Remove(item);
        }
    }

    /// <summary>Publishes one outcome and removes its pending journey exactly once.</summary>
    private void Complete(Guid id, Journey journey, int tick, double reward)
    {
        _completed.Add(new(journey, reward));
        _journeys.Remove(id);
    }

    /// <summary>Separates quiet and threatened or congested sites, and different movement capabilities.</summary>
    private static Context Key(PlacementChoice choice, int definition) => new(choice.Anchor!.Value, definition,
        choice.Features[PlacementFeatures.Exposure] > 0, choice.Features[PlacementFeatures.Congestion] >= 0.25);

    /// <summary>Halves old evidence every two simulation minutes without mutating reads.</summary>
    private static double Decayed(Experience experience, int tick) =>
        experience.Value * Math.Pow(0.5, Math.Max(0, (double)tick - experience.Tick) / DecayTicks);

    /// <summary>Keeps serialization and tied eviction independent of dictionary slot reuse after loading.</summary>
    private IOrderedEnumerable<KeyValuePair<Context, Experience>> OrderedExperience() => _experience
        .OrderBy(pair => pair.Key.Anchor.X).ThenBy(pair => pair.Key.Anchor.Y)
        .ThenBy(pair => pair.Key.UnitDefinition).ThenBy(pair => pair.Key.Exposed).ThenBy(pair => pair.Key.Congested);

    /// <summary>Captures learned values, pending results and deterministic exploration state.</summary>
    public JsonElement SaveState() => AiStateJson.Write(new SavedState(Enabled, ExplorationEnabled, Outcomes, _nextExplorationTick,
        _explorationCursor, OrderedExperience().Select(pair => new Entry(pair.Key, pair.Value)).ToArray(),
        _journeys.OrderBy(pair => pair.Key).Select(pair => new Pending(pair.Key, pair.Value)).ToArray(), _completed.ToArray()));

    /// <summary>Restores bounded player-local memory before the next observation.</summary>
    public void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<SavedState>(state);
        if (saved.Experience is null || saved.Journeys is null || saved.Completed is null || saved.Completed.Length > Capacity * 4 ||
            saved.Experience.Length > Capacity || saved.Journeys.Length > Capacity ||
            saved.Outcomes < 0 || saved.NextExplorationTick < 0 || saved.ExplorationCursor is < 0 or >= Capacity ||
            saved.Experience.Any(entry => !double.IsFinite(entry.Value.Value) || entry.Value.Value is < -1 or > 1 || entry.Value.Tick < 0) ||
            saved.Journeys.Any(entry => entry.Value.Choice.Kind != PlacementKind.Rally || entry.Value.Choice.Anchor is null ||
                entry.Value.Choice.Features.Length != NeuralPlacementModel.FeatureCount ||
                entry.Value.Choice.Features.Any(value => !double.IsFinite(value) || value is < -1 or > 1) ||
                entry.Value.StartTick < 0 || !double.IsFinite(entry.Value.InitialDistance) || entry.Value.InitialDistance < 0 ||
                entry.Value.MaximumHealth <= 0 || entry.Value.InitialHealth < 0 || entry.Value.Damage < 0 ||
                entry.Value.BlockedTicks < 0 || entry.Value.ArrivalTicks < 0 || entry.Value.ExpectedTicks is < 40 or > 1200) ||
            saved.Completed.Any(item => !double.IsFinite(item.Reward) || item.Reward is < -1 or > 1))
            throw new InvalidDataException("Invalid rally learning state.");

        _experience.Clear();
        _journeys.Clear();
        _completed.Clear();
        _completed.AddRange(saved.Completed);
        foreach (var entry in saved.Experience)
            if (!_experience.TryAdd(entry.Key, entry.Value)) throw new InvalidDataException("Duplicate rally experience.");
        foreach (var entry in saved.Journeys)
            if (!_journeys.TryAdd(entry.Id, entry.Value)) throw new InvalidDataException("Duplicate rally journey.");
        Enabled = saved.Enabled;
        ExplorationEnabled = saved.ExplorationEnabled;
        Outcomes = saved.Outcomes;
        _nextExplorationTick = saved.NextExplorationTick;
        _explorationCursor = saved.ExplorationCursor;
    }

    /// <summary>Identifies a location and the observable conditions under which it was selected.</summary>
    private sealed record Context(Point Anchor, int UnitDefinition, bool Exposed, bool Congested);
    /// <summary>Stores a bounded moving average and its last update tick.</summary>
    private sealed record Experience(double Value, int Tick);
    /// <summary>Retains a detached accepted movement until its observation window ends.</summary>
    private sealed record Journey(PlacementChoice Choice, int UnitDefinition, int StartTick, int InitialHealth,
        int MaximumHealth, double InitialDistance, int? ArrivalTicks, int Damage, int BlockedTicks, FixedVector2? Destination, int ExpectedTicks);
    /// <summary>Holds member feedback until the complete group trial can be averaged once.</summary>
    private sealed record Completed(Journey Journey, double Reward);
    /// <summary>Serializes a context-keyed value without string dictionary keys.</summary>
    private sealed record Entry(Context Key, Experience Value);
    /// <summary>Serializes one pending result in stable identifier order.</summary>
    private sealed record Pending(Guid Id, Journey Value);
    /// <summary>Defines the complete per-player learning contract.</summary>
    private sealed record SavedState(bool Enabled, bool ExplorationEnabled, int Outcomes, int NextExplorationTick, int ExplorationCursor,
        Entry[] Experience, Pending[] Journeys, Completed[] Completed);
}
