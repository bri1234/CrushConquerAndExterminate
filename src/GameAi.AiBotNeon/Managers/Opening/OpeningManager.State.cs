using System.Text.Json;
using GameAi.EconomyModel.Game;
using GameAi.BuildingPlacement.Headquarters;
using GameAi.BuildingPlacement.Opening;

namespace GameAi.AiBotNeon.Managers.Opening;

/// <summary>Persists detached commitments and permitted observations across host save/load.</summary>
public sealed partial class OpeningManager
{
    /// <summary>Captures only explicitly listed player-owned state.</summary>
    public override JsonElement SaveState() => AiStateJson.Write(new SavedState(
        Site,
        IsCompleted,
        _nextSiteTick,
        _headquarters.SaveState(),
        _extractorClearance.SaveOrders(),
        placement?.Learning.SaveState()));

    /// <summary>Restores state before the next decision without issuing commands.</summary>
    public override void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<SavedState>(state);
        Site = saved.Site;
        IsCompleted = saved.Completed;
        _nextSiteTick = saved.NextSiteTick;
        _headquarters.RestoreState(saved.Headquarters);
        _extractorClearance.RestoreOrders(saved.ExtractorClearance);
        if ((placement is null) != (saved.RallyLearning is null))
            throw new InvalidDataException("Incompatible rally learning controller.");
        if (saved.RallyLearning is { } learning) placement!.Learning.RestoreState(learning);
        _restored = true;
    }

    private bool _restored;

    /// <summary>The host-only save contract contains no mutable world references.</summary>
    private sealed record SavedState(HeadquartersSite? Site,
        bool Completed,
        int NextSiteTick,
        HeadquartersDeploymentState Headquarters,
        Dictionary<Guid, int> ExtractorClearance,
        JsonElement? RallyLearning);
}
