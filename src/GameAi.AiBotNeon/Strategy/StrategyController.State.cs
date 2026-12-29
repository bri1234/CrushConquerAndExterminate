using System.Text.Json;
using GameAi.EconomyModel.Game;

namespace GameAi.AiBotNeon.Strategy;

/// <summary>Persists detached commitments and permitted observations across host save/load.</summary>
public sealed partial class StrategyController
{
    /// <summary>Captures only explicitly listed player-owned state.</summary>
    public JsonElement SaveState() => AiStateJson.Write(new SavedState(
        _lastEvaluationTick,
        StrategyPlanState.Capture(Current),
        StrategySinceTick,
        SwitchCount,
        EvaluationCount,
        LastScores.ToDictionary()));

    /// <summary>Restores state before the next decision without issuing commands.</summary>
    public void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<SavedState>(state);
        _lastEvaluationTick = saved.LastEvaluationTick;
        StrategySinceTick = saved.Since;
        SwitchCount = saved.Switches;
        EvaluationCount = saved.Evaluations;
        Current = saved.Current?.Restore();
        LastScores = saved.Scores;
    }

    /// <summary>The host-only save contract contains no mutable world references.</summary>
    private sealed record SavedState(int LastEvaluationTick,
        StrategyPlanState? Current,
        int Since,
        int Switches,
        int Evaluations,
        Dictionary<StrategyKind, double> Scores);
}
