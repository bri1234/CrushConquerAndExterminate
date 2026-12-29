using System.Text.Json;
using GameAi.EconomyModel.Game;
using GameAi.AiBotNeon.Strategy;

namespace GameAi.AiBotNeon.Composition;

/// <summary>Persists detached commitments and permitted observations across host save/load.</summary>
public sealed partial class CompositionController
{
    /// <summary>Captures only explicitly listed player-owned state.</summary>
    public JsonElement SaveState() => AiStateJson.Write(new SavedState(
        _deadlines,
        _deadlineTargets,
        ChoiceState.Capture(_target),
        ChoiceState.Capture(Current),
        _nextEvaluation,
        _since));

    /// <summary>Restores state before the next decision without issuing commands.</summary>
    public void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<SavedState>(state);
        _deadlines.Clear();
        foreach (var pair in saved.Deadlines) _deadlines.Add(pair.Key, pair.Value);
        _deadlineTargets.Clear();
        foreach (var pair in saved.DeadlineTargets) _deadlineTargets.Add(pair.Key, pair.Value);
        _nextEvaluation = saved.NextEvaluation;
        _since = saved.Since;
        _target = saved.Target?.Restore(); Current = saved.Current?.Restore();
    }

    /// <summary>Explicit composition totals and their retained strategic package.</summary>
    private sealed record ChoiceState(CompositionAction Action, int Basic, int Secondary, int Vehicles,
        long MissingCost, StrategyPlanState Plan, double[] Features, int Aircraft, int AntiAir, bool RepairBay, int? VehicleProduct)
    {
        /// <summary>Copies a retained target without a live policy reference.</summary>
        internal static ChoiceState? Capture(CompositionChoice? choice) => choice is null ? null : new(choice.Action,
            choice.Basic, choice.Secondary, choice.Vehicles, choice.MissingCost, StrategyPlanState.Capture(choice.Plan)!, choice.Features,
            choice.Aircraft, choice.AntiAir, choice.RepairBay, choice.VehicleProduct);
        /// <summary>Restores the same absolute totals and deadlines.</summary>
        internal CompositionChoice Restore() => new(Action, Basic, Secondary, Vehicles, MissingCost, Plan.Restore(), Features)
            { Aircraft = Aircraft, AntiAir = AntiAir, RepairBay = RepairBay, VehicleProduct = VehicleProduct };
    }

    /// <summary>The host-only save contract contains no mutable world references.</summary>
    private sealed record SavedState(Dictionary<int, int> Deadlines,
        Dictionary<int, int> DeadlineTargets,
        ChoiceState? Target,
        ChoiceState? Current,
        int NextEvaluation,
        int Since);
}
