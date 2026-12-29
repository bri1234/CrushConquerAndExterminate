using System.Text.Json;
using GameAi.EconomyModel.Game;
using GameCoreLib.Numerics;

namespace GameAi.AiBotNeon.Combat;

/// <summary>Persists detached commitments and permitted observations across host save/load.</summary>
public sealed partial class CombatManager
{
    /// <summary>Captures only explicitly listed player-owned state.</summary>
    public override JsonElement SaveState() => AiStateJson.Write(new SavedState(
        _claimed,
        _postponed,
        _order,
        _cancelOrder,
        _home,
        _nextDecision,
        _lastProgressTick,
        _lastDistance,
        _lastTargetHealth,
        LastAction,
        RejectedCommands,
        AcceptedCommands,
        StalledTargets,
        _repairStarted, Situation.SaveState(), _lastDecision, _urgent, UrgentEvaluations, Learning.SaveState()));

    /// <summary>Restores state before the next decision without issuing commands.</summary>
    public override void RestoreState(JsonElement state)
    {
        _restored = true;
        var saved = AiStateJson.Read<SavedState>(state);
        RejectedCommands = saved.RejectedCommands;
        AcceptedCommands = saved.AcceptedCommands;
        StalledTargets = saved.StalledTargets;
        Situation.RestoreState(saved.Situation);
        _lastDecision = saved.LastDecision;
        _urgent = saved.Urgent;
        UrgentEvaluations = saved.UrgentEvaluations;
        Learning.RestoreState(saved.Learning);
        _repairStarted.Clear();
        foreach (var pair in saved.RepairStarted) _repairStarted.Add(pair.Key, pair.Value);

        _claimed.Clear();
        _claimed.UnionWith(saved.Claimed);
        _postponed.Clear();
        foreach (var pair in saved.Postponed) _postponed.Add(pair.Key, pair.Value);
        _order = saved.Order;
        _cancelOrder = saved.CancelOrder;
        _home = saved.Home;
        _nextDecision = saved.NextDecision;
        _lastProgressTick = saved.LastProgressTick;
        _lastDistance = saved.LastDistance;
        _lastTargetHealth = saved.LastTargetHealth;
        LastAction = saved.LastAction;

    }

    private bool _restored;

    /// <summary>The bounded host-only save contract, never a mutable world reference.</summary>
    private sealed record SavedState(HashSet<Guid> Claimed,
        Dictionary<Guid, int> Postponed,
        CombatChoice? Order,
        bool CancelOrder,
        FixedVector2 Home,
        int NextDecision,
        int LastProgressTick,
        double LastDistance,
        int LastTargetHealth,
        CombatAction? LastAction, int RejectedCommands, int AcceptedCommands, int StalledTargets, Dictionary<Guid, int> RepairStarted,
        JsonElement Situation, int LastDecision, bool Urgent, int UrgentEvaluations, JsonElement Learning);
}
