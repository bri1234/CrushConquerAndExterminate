using System.Text.Json;

namespace GameAi.EconomyModel.Game;

/// <summary>Persists detached commitments and permitted observations across host save/load.</summary>
public sealed partial class GameEconomyObservation
{
    /// <summary>Captures only explicitly listed player-owned state.</summary>
    public JsonElement SaveState() => AiStateJson.Write(new SavedState(_ids, _rates.SaveState()));

    /// <summary>Restores state before the next decision without issuing commands.</summary>
    public void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<SavedState>(state);
        _ids.Clear();
        foreach (var pair in saved.Ids) _ids.Add(pair.Key, pair.Value);
        _rates.RestoreState(saved.Rates);
        _entities.Clear();
        foreach (var pair in _ids) _entities.Add(pair.Value, pair.Key);
    }

    /// <summary>The bounded host-only save contract, never a mutable world reference.</summary>
    private sealed record SavedState(Dictionary<Guid, int> Ids, JsonElement Rates);
}
