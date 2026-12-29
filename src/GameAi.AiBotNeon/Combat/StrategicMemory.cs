using System.Text.Json;
using GameAi.EconomyModel.Game;
using GameCoreLib.Numerics;

namespace GameAi.AiBotNeon.Combat;

/// <summary>Stores up to sixteen locally observed route outcomes and a short enemy trend per player.</summary>
public sealed class StrategicMemory
{
    /// <summary>A detached local outcome, with no reference to a hidden opponent.</summary>
    private sealed record Event(int X, int Y, int Tick, double Reward, string Source, Guid? Target);

    /// <summary>Serializes only observations needed to resume the same decisions.</summary>
    private sealed record State(bool Enabled, int Tick, int Count, double Vehicles, double Air, double Trend, Event[] Events);

    private readonly List<Event> _events = [];
    private int _tick = -1;
    private int _count;
    private double _vehicles;
    private double _air;
    private double _trend;

    /// <summary>Opt-in pending independent qualification of the controller.</summary>
    public bool Enabled { get; set; }

    /// <summary>Retains the last observed proportions and decays evidence between contacts.</summary>
    public void Observe(int tick, int visible, int vehicles, int aircraft)
    {
        if (!Enabled || visible <= 0 || tick <= _tick) return;
        _trend = _tick < 0 ? 0 : Math.Clamp((_trend + (visible - _count) / (double)Math.Max(visible, _count))
            * Confidence(tick), -1, 1);
        _tick = tick;
        _count = visible;
        _vehicles = vehicles / (double)visible;
        _air = aircraft / (double)visible;
    }

    /// <summary>Forgets contacts and outcomes with a thirty-second half-life.</summary>
    public double Confidence(int tick) => _tick < 0 ? 0 : Decay(tick - _tick);

    /// <summary>Tracks the direction of change at the latest observed contact.</summary>
    public double Trend(int tick) => _trend * Confidence(tick);

    /// <summary>Returns confidence-weighted enemy composition from the last sighting.</summary>
    public (double Vehicles, double Air) Composition(int tick) => (_vehicles * Confidence(tick), _air * Confidence(tick));

    /// <summary>Records only completed, witnessed effects and confirmed own losses.</summary>
    public void Record(FixedVector2 point, int tick, double reward, string source, Guid? target = null)
    {
        if (!Enabled || Math.Abs(reward) < .05) return;
        if (_events.Count == 16) _events.RemoveAt(0);
        _events.Add(new(Cell(point.X), Cell(point.Y), tick, Math.Clamp(reward, -1, 1), source, target));
    }

    /// <summary>Recent failures matter more than older evidence. Successful crossings restore confidence.</summary>
    public double Route(FixedVector2 point, int tick, Guid? target = null)
    {
        double score = 0;
        int x = Cell(point.X), y = Cell(point.Y);
        foreach (var e in _events)
        {
            if (e.Target.HasValue && target.HasValue)
            {
                if (e.Target != target) continue;
            }
            else if (Math.Abs(x - e.X) > 5 || Math.Abs(y - e.Y) > 5) continue;
            score = score * .8 + e.Reward * Decay(tick - e.Tick);
        }
        return Math.Clamp(score, -2, 2);
    }

    /// <summary>Reconsiders comparable attacks while preserving mandatory defensive and withdrawal decisions.</summary>
    public int Reconsider(IReadOnlyList<CombatChoice> choices, IReadOnlyList<double> scores, int selected, int tick)
    {
        if (!Enabled || (choices[selected].ContinuedAction ?? choices[selected].Action) is not (CombatAction.AttackUnit or CombatAction.AttackStructure)) return selected;
        double evidence = Route(choices[selected].Destination, tick, choices[selected].Target);
        if (evidence > -1 || choices[selected].Features[CombatFeatures.ThreatensHome] > 0) return selected;
        int best = selected;
        double high = scores[selected] + 3 * evidence - Trend(tick);
        // After repeated failures, remove the incumbent's continuation advantage against a comparable target.
        double bestAlternative = double.NegativeInfinity;
        for (int i = 0; i < choices.Count; i++)
        {
            if (i == selected || choices[i].Action is not (CombatAction.AttackUnit or CombatAction.AttackStructure)) continue;
            double local = Route(choices[i].Destination, tick, choices[i].Target);
            double adjusted = scores[i] + 3 * local;
            bool comparable = choices[i].Features[CombatFeatures.EconomicTarget] >= choices[selected].Features[CombatFeatures.EconomicTarget]
                && choices[i].Features[CombatFeatures.DestinationPressure] <= choices[selected].Features[CombatFeatures.DestinationPressure] + .05;
            if (local > evidence && adjusted > bestAlternative && (adjusted > high || comparable && local >= 0))
            {
                bestAlternative = adjusted;
                best = i;
            }
        }
        return best;
    }

    /// <summary>Captures player-owned memory for exact replay.</summary>
    public JsonElement SaveState() => AiStateJson.Write(new State(Enabled, _tick, _count, _vehicles, _air, _trend, _events.ToArray()));

    /// <summary>Rejects malformed or unbounded state before restoring it.</summary>
    public void RestoreState(JsonElement data)
    {
        var s = AiStateJson.Read<State>(data);
        if (s.Events is null || s.Events.Length > 16 || s.Tick < -1 || s.Count < 0 ||
            !double.IsFinite(s.Trend + s.Air + s.Vehicles) || Math.Abs(s.Trend) > 1 ||
            s.Air is < 0 or > 1 || s.Vehicles is < 0 or > 1 ||
            s.Events.Any(e => e.Tick < 0 || !double.IsFinite(e.Reward) || Math.Abs(e.Reward) > 1))
            throw new InvalidDataException("Invalid route history.");
        (Enabled, _tick, _count, _vehicles, _air, _trend) = (s.Enabled, s.Tick, s.Count, s.Vehicles, s.Air, s.Trend);
        _events.Clear();
        _events.AddRange(s.Events);
    }

    /// <summary>Converts a map coordinate to tile space.</summary>
    private static int Cell(Fixed64 value) => (int)(value.RawValue >> Fixed64.FractionalBits) / 32;

    /// <summary>Bounds stale evidence and eliminates it after six half-lives.</summary>
    private static double Decay(int age) => age >= 3600 ? 0 : Math.Pow(.5, Math.Max(0, age) / 600.0);
}
