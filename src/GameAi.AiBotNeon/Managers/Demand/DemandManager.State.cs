using System.Text.Json;
using GameAi.EconomyModel.Game;
using GameAi.AiBotNeon.Strategy;
using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Managers.Demand;

/// <summary>Persists detached commitments and permitted observations across host save/load.</summary>
public sealed partial class DemandManager
{
    /// <summary>Captures only explicitly listed player-owned state.</summary>
    public override JsonElement SaveState() => AiStateJson.Write(new SavedState(
        Demand.Goals.Select(GoalState.Capture).ToArray(),
        Demand.HasCapacityTargets ? Demand.Capacity : null,
        ResourceReserve,
        HasExternalDemand,
        AllowedExpansionSourceIds?.ToArray()));

    /// <summary>Restores state before the next decision without issuing commands.</summary>
    public override void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<SavedState>(state);
        ResourceReserve = saved.Reserve;
        HasExternalDemand = saved.External;
        _publishedDemand = new(saved.Goals.Select(goal => goal.Restore()), saved.Capacity);
        AllowedExpansionSourceIds = saved.Sources?.ToHashSet();
    }

    /// <summary>The host-only save contract contains no mutable world references.</summary>
    private sealed record SavedState(GoalState[] Goals,
        EconomyCapacityTargets? Capacity,
        long Reserve,
        bool External,
        Guid[]? Sources);
}
