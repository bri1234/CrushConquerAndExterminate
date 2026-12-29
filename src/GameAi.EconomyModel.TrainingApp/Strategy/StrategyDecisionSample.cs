using GameAi.AiBotNeon.Strategy;

namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Records an actual ranking evaluation using only the bot's permitted current observation.</summary>
internal sealed record StrategyDecisionSample(int Tick, StrategyKind Kind, bool IsEmergency, int Switches,
    int Army, bool HasIncomeChain, int MissingBuildings, int RecentUnitLosses, int Goals, int AllowedSources)
{
    /// <summary>Identifies the actual scorer so teacher and neural trajectories cannot be confused.</summary>
    public string Policy { get; init; } = "";
    /// <summary>Preserves every ranked alternative at this evaluation.</summary>
    public IReadOnlyDictionary<StrategyKind, double> Scores { get; init; } = new Dictionary<StrategyKind, double>();
}
