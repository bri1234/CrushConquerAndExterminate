using System.Text.Json;

namespace GameAi.EconomyModel.Game;

/// <summary>Persists detached commitments and permitted observations across host save/load.</summary>
internal sealed partial class GameEconomyRateTracker
{
    /// <summary>Captures only explicitly listed player-owned state.</summary>
    public JsonElement SaveState() => AiStateJson.Write(new SavedState(
        _tick,
        _orders,
        _resources,
        _units,
        _metrics));

    /// <summary>Restores state before the next decision without issuing commands.</summary>
    public void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<SavedState>(state);
        _tick = saved.Tick;
        _orders = saved.Orders;
        _resources = saved.Resources;
        _units = saved.Units;
        _metrics = saved.Metrics;

    }

    /// <summary>The host-only save contract contains no mutable world references.</summary>
    private sealed record SavedState(int? Tick,
        Dictionary<Guid, PaymentState> Orders,
        long Resources,
        int Units,
        EconomyOperatingMetrics Metrics);
}
