using System.Text.Json;
using GameAi.EconomyModel.Game;

namespace GameAi.AiBotNeon.Managers.Gathering;

/// <summary>Persists detached commitments and permitted observations across host save/load.</summary>
public sealed partial class GatheringManager
{
    /// <summary>Captures only explicitly listed player-owned state.</summary>
    public override JsonElement SaveState() => AiStateJson.Write(new SavedState(_gathered, _rallied, _nextRefreshTick));

    /// <summary>Restores state before the next decision without issuing commands.</summary>
    public override void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<SavedState>(state);
        _gathered.Clear(); _gathered.UnionWith(saved.Gathered);
        _rallied.Clear(); _rallied.UnionWith(saved.Rallied);
        _nextRefreshTick = saved.NextRefreshTick;

    }

    /// <summary>The bounded host-only save contract, never a mutable world reference.</summary>
    private sealed record SavedState(HashSet<Guid> Gathered,
        HashSet<Guid> Rallied, int NextRefreshTick);
}
