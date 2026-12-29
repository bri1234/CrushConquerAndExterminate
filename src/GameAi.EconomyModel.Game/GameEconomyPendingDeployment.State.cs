using System.Text.Json;
using GameCoreLib.Numerics;

namespace GameAi.EconomyModel.Game;

/// <summary>Persists detached commitments and permitted observations across host save/load.</summary>
internal sealed partial class GameEconomyPendingDeployment
{
    /// <summary>Captures only explicitly listed player-owned state.</summary>
    public JsonElement SaveState() => AiStateJson.Write(new SavedState(
        _startedTick,
        _lastProgressTick,
        _lastOrderTick,
        _lastPosition,
        NeedsRetry,
        Attempts,
        RetryReason,
        Failure));

    /// <summary>Restores state before the next decision without issuing commands.</summary>
    public void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<SavedState>(state);
        _startedTick = saved.StartedTick;
        _lastProgressTick = saved.LastProgressTick;
        _lastOrderTick = saved.LastOrderTick;
        _lastPosition = saved.LastPosition;
        NeedsRetry = saved.NeedsRetry;
        Attempts = saved.Attempts;
        RetryReason = saved.RetryReason;
        Failure = saved.Failure;

    }

    /// <summary>The bounded host-only save contract, never a mutable world reference.</summary>
    private sealed record SavedState(int StartedTick,
        int LastProgressTick,
        int LastOrderTick,
        FixedVector2? LastPosition,
        bool NeedsRetry,
        int Attempts,
        string RetryReason,
        string Failure);
}
