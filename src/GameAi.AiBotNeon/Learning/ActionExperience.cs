using System.Text.Json;
using GameAi.EconomyModel.Game;
using GameCoreLib;

namespace GameAi.AiBotNeon.Learning;

/// <summary>Stores bounded, decaying outcome corrections for comparable situations within one player's match.</summary>
public sealed class ActionExperience
{
    private const int Capacity = 128;
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    /// <summary>Allows matched evaluations with and without outcome learning.</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>Gets completed independent feedback windows.</summary>
    public int Outcomes { get; private set; }

    /// <summary>Returns a confidence-weighted correction that can never exceed half a score unit.</summary>
    public double Correction(string context, int tick)
    {
        if (!Enabled || !_entries.TryGetValue(context, out var entry)) return 0;
        return 0.5 * Decayed(entry, tick) * entry.Count / (entry.Count + 3.0);
    }

    /// <summary>Updates one context once per completed trial rather than once per unit or decision tick.</summary>
    public void Record(string context, int tick, double reward)
    {
        if (!double.IsFinite(reward) || reward is < -1 or > 1 || tick < 0) throw new ArgumentOutOfRangeException(nameof(reward));
        if (!Enabled) return;
        _entries.TryGetValue(context, out var prior);
        if (prior is null && _entries.Count >= Capacity)
            _entries.Remove(_entries.OrderBy(pair => pair.Value.Tick).ThenBy(pair => pair.Key, StringComparer.Ordinal).First().Key);
        double previous = prior is null ? 0 : Decayed(prior, tick);
        _entries[context] = new(previous + 0.25 * (reward - previous), tick, Math.Min(32, (prior?.Count ?? 0) + 1));
        Outcomes++;
    }

    /// <summary>Forgets stale conclusions when the opponent or match conditions change.</summary>
    private static double Decayed(Entry entry, int tick) => entry.Value * Math.Pow(0.5,
        Math.Max(0, (double)tick - entry.Tick) / (120 * GameRules.TicksPerSecond));

    /// <summary>Captures values in a canonical order independent of dictionary slot reuse.</summary>
    public JsonElement SaveState() => AiStateJson.Write(new State(Enabled, Outcomes,
        _entries.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary()));

    /// <summary>Restores bounded memory without consulting a model or changing any shared weight.</summary>
    public void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<State>(state);
        if (saved.Entries is null || saved.Entries.Count > Capacity || saved.Outcomes < 0 ||
            saved.Entries.Any(pair => pair.Key.Length > 128 || pair.Value is null || !double.IsFinite(pair.Value.Value) ||
                pair.Value.Value is < -1 or > 1 || pair.Value.Count is < 1 or > 32 || pair.Value.Tick < 0))
            throw new InvalidDataException("Invalid action experience.");
        _entries.Clear();
        foreach (var pair in saved.Entries) _entries.Add(pair.Key, pair.Value);
        Enabled = saved.Enabled;
        Outcomes = saved.Outcomes;
    }

    /// <summary>Represents bounded evidence and its last observation tick.</summary>
    private sealed record Entry(double Value, int Tick, int Count);
    /// <summary>Defines the player-local outcome memory contract.</summary>
    private sealed record State(bool Enabled, int Outcomes, Dictionary<string, Entry> Entries);
}
