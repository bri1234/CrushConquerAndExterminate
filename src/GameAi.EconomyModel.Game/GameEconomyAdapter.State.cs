using System.Text.Json;

namespace GameAi.EconomyModel.Game;

/// <summary>Persists detached commitments and permitted observations across host save/load.</summary>
public sealed partial class GameEconomyAdapter
{
    /// <summary>Captures only explicitly listed player-owned state.</summary>
    public JsonElement SaveState() => AiStateJson.Write(new SavedState(
        _observations.SaveState(),
        _pending.Values.Select(item => new PendingState(item.Intent, item.Cost, item.Tick, item.Entity, item.Production, item.Level, item.Deployment?.SaveState())).ToArray(),
        _feedback,
        _submitted,
        _lastSubmissionTick));

    /// <summary>Restores state before the next decision without issuing commands.</summary>
    public void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<SavedState>(state);
        _feedback.Clear();
        foreach (var pair in saved.Feedback) _feedback.Add(pair.Key, pair.Value);
        _submitted.Clear();
        foreach (var pair in saved.Submitted) _submitted.Add(pair.Key, pair.Value);
        _lastSubmissionTick = saved.LastSubmissionTick;
        _observations.RestoreState(saved.Observations);
        _pending.Clear();
        foreach (var item in saved.Pending)
        {
            var deployment = item.Deployment is { } data ? new GameEconomyPendingDeployment(item.Tick) : null;
            if (deployment is not null) deployment.RestoreState(item.Deployment!.Value);
            _pending.Add(item.Intent.Id, new(item.Intent, item.Cost, item.Tick, item.Entity, item.Production, item.Level, deployment));
        }
    }

    /// <summary>Detached pending execution and its bounded deployment monitor.</summary>
    private sealed record PendingState(EconomyActionIntent Intent, long Cost, int Tick, Guid Entity,
        ProductionAdmission Production, int Level, JsonElement? Deployment);

    /// <summary>The bounded host-only save contract, never a mutable world reference.</summary>
    private sealed record SavedState(JsonElement Observations,
        PendingState[] Pending,
        Dictionary<Guid, EconomyActionFeedback> Feedback,
        Dictionary<Guid, EconomyActionIntent> Submitted,
        int LastSubmissionTick);
}
