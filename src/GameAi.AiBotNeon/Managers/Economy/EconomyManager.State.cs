using System.Text.Json;
using GameAi.EconomyModel.Game;

namespace GameAi.AiBotNeon.Managers.Economy;

/// <summary>Persists detached commitments and permitted observations across host save/load.</summary>
public sealed partial class EconomyManager
{
    /// <summary>Captures only explicitly listed player-owned state.</summary>
    public override JsonElement SaveState() => AiStateJson.Write(new SavedState(
        _adapter!.SaveState(),
        Placement.SaveState(),
        AcceptedActions,
        WaitingForPlacementActions,
        RejectedActions, FundedIdleDecisions, ProductionDecisions, Learning.SaveState(), _idleSince));

    /// <summary>Restores state before the next decision without issuing commands.</summary>
    public override void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<SavedState>(state);
        AcceptedActions = saved.AcceptedActions;
        WaitingForPlacementActions = saved.WaitingForPlacementActions;
        RejectedActions = saved.RejectedActions;
        FundedIdleDecisions = saved.FundedIdleDecisions;
        ProductionDecisions = saved.ProductionDecisions;
        Learning.RestoreState(saved.Learning);
        _idleSince = saved.IdleSince;

        _resumeAdapter = saved.Adapter;
        Placement.RestoreState(saved.Placement);
    }

    private JsonElement? _resumeAdapter;

    /// <summary>The host-only save contract contains no mutable world references.</summary>
    private sealed record SavedState(JsonElement Adapter,
        JsonElement Placement, int AcceptedActions, int WaitingForPlacementActions, int RejectedActions,
        int FundedIdleDecisions, int ProductionDecisions, JsonElement Learning, int? IdleSince);
}
