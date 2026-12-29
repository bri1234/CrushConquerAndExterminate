using System.Text.Json;
using GameAi.EconomyModel.Game;

namespace GameAi.AiBotNeon.Strategy;

/// <summary>Persists detached commitments and permitted observations across host save/load.</summary>
public sealed partial class GameStrategyObservation
{
    /// <summary>Captures only explicitly listed player-owned state.</summary>
    public JsonElement SaveState() => AiStateJson.Write(new SavedState(
        _economy.SaveState(),
        _contacts,
        _establishedBuildings,
        _recentLosses.ToArray(),
        _ownCombatUnits,
        _ownBuildings,
        _wasEconomyEstablished));

    /// <summary>Restores state before the next decision without issuing commands.</summary>
    public void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<SavedState>(state);
        _contacts.Clear();
        foreach (var pair in saved.Contacts) _contacts.Add(pair.Key, pair.Value);
        _establishedBuildings.Clear(); _establishedBuildings.UnionWith(saved.EstablishedBuildings);
        _ownCombatUnits = saved.OwnCombatUnits;
        _ownBuildings = saved.OwnBuildings;
        _wasEconomyEstablished = saved.WasEconomyEstablished;
        _economy.RestoreState(saved.Economy);
        _recentLosses.Clear();
        foreach (var item in saved.RecentLosses) _recentLosses.Enqueue(item);
    }

    /// <summary>The host-only save contract contains no mutable world references.</summary>
    private sealed record SavedState(JsonElement Economy,
        Dictionary<Guid, EnemyContact> Contacts,
        HashSet<int> EstablishedBuildings,
        (int Tick, bool Building)[] RecentLosses,
        HashSet<Guid> OwnCombatUnits,
        HashSet<Guid> OwnBuildings,
        bool WasEconomyEstablished);
}
