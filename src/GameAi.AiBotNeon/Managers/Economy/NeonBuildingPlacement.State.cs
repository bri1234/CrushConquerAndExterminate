using System.Text.Json;
using GameAi.EconomyModel.Game;

namespace GameAi.AiBotNeon.Managers.Economy;

/// <summary>Persists detached commitments and permitted observations across host save/load.</summary>
public sealed partial class NeonBuildingPlacement
{
    /// <summary>Captures only explicitly listed player-owned state.</summary>
    public JsonElement SaveState() => AiStateJson.Write(new SavedState(_pending, _clearance.SaveOrders()));

    /// <summary>Restores state before the next decision without issuing commands.</summary>
    public void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<SavedState>(state);
        _pending.Clear();
        foreach (var pair in saved.Pending) _pending.Add(pair.Key, pair.Value);
        _clearance.RestoreOrders(saved.Clearance);
    }

    /// <summary>The host-only save contract contains no mutable world references.</summary>
    private sealed record SavedState(Dictionary<int, PendingSite> Pending,
        Dictionary<Guid, int> Clearance);
}
