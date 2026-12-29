using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Strategy;

/// <summary>Scores feasible target packages without submitting commands or changing economic state.</summary>
public interface IStrategyPolicy
{
    /// <summary>Returns a finite preference; greater values are preferred.</summary>
    double Score(StrategyObservation observation, EconomyDefinitions definitions, StrategyPlan candidate);
}
