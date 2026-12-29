using System.Text.Json;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotNeon.Exploration;

/// <summary>Persists detached commitments and permitted observations across host save/load.</summary>
public sealed partial class ExplorationManager
{
    /// <summary>Captures only explicitly listed player-owned state.</summary>
    public override JsonElement SaveState() => AiStateJson.Write(new SavedState(
        _seen.ToArray(),
        _postponed.ToArray(),
        _claimed,
        _group,
        _knownSources,
        _scout,
        _nextDecision,
        _cursor,
        _lastProgressTick,
        _distance,
        _lostTick,
        _sourceCommittedTick,
        _sourceWatcher,
        _watchedSource,
        SelectedSource,
        knowledge.SaveState(),
        ScoutLosses,
        RejectedCommands,
        AcceptedCommands,
        _postponedSources, _sourceWaitSince, _scoutWaitSince, _sourceSelectedTick, Experience.SaveState(), NeedsAirScout,
        _blockedScout, _retryScoutTick));

    /// <summary>Restores state before the next decision without issuing commands.</summary>
    public override void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<SavedState>(state);
        _sourceWaitSince = saved.SourceWaitSince;
        _scoutWaitSince = saved.ScoutWaitSince;
        _sourceSelectedTick = saved.SourceSelectedTick;
        Experience.RestoreState(saved.Experience);
        NeedsAirScout = saved.NeedsAirScout;
        _blockedScout = saved.BlockedScout;
        _retryScoutTick = saved.RetryScoutTick;
        ScoutLosses = saved.ScoutLosses;
        RejectedCommands = saved.RejectedCommands;
        AcceptedCommands = saved.AcceptedCommands;
        _postponedSources.Clear();
        foreach (var pair in saved.PostponedSources) _postponedSources.Add(pair.Key, pair.Value);

        _claimed.Clear();
        _claimed.UnionWith(saved.Claimed);
        _group.Clear();
        _group.UnionWith(saved.Group);
        _knownSources.Clear();
        foreach (var pair in saved.KnownSources) _knownSources.Add(pair.Key, pair.Value);
        _scout = saved.Scout;
        _nextDecision = saved.NextDecision;
        _cursor = saved.Cursor;
        _lastProgressTick = saved.LastProgressTick;
        _distance = saved.Distance;
        _lostTick = saved.LostTick;
        _sourceCommittedTick = saved.SourceCommittedTick;
        _sourceWatcher = saved.SourceWatcher;
        _watchedSource = saved.WatchedSource;
        SelectedSource = saved.SelectedSource;
        _seen.Clear();
        foreach (var pair in saved.Seen) _seen.Add(pair.Key, pair.Value);
        _postponed.Clear();
        foreach (var pair in saved.Postponed) _postponed.Add(pair.Key, pair.Value);
        knowledge.RestoreState(saved.Knowledge);
    }

    /// <summary>The bounded host-only save contract, never a mutable world reference.</summary>
    private sealed record SavedState(KeyValuePair<Point, int>[] Seen,
        KeyValuePair<Point, int>[] Postponed,
        HashSet<Guid> Claimed,
        HashSet<Guid> Group,
        Dictionary<Guid, AiOilPatchObservation> KnownSources,
        ExplorationChoice? Scout,
        int NextDecision,
        int Cursor,
        int LastProgressTick,
        double Distance,
        int? LostTick,
        int? SourceCommittedTick,
        Guid? SourceWatcher,
        Guid? WatchedSource,
        Guid? SelectedSource,
        JsonElement Knowledge, int ScoutLosses, int RejectedCommands, int AcceptedCommands, Dictionary<Guid, int> PostponedSources,
        int? SourceWaitSince, int? ScoutWaitSince, int SourceSelectedTick, JsonElement Experience, bool NeedsAirScout,
        Guid? BlockedScout, int RetryScoutTick);
}
