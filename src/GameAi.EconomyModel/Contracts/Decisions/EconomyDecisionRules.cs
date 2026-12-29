namespace GameAi.EconomyModel;

/// <summary>Runtime limits shared by training and live decisions, without an episode end or future events.</summary>
/// <param name="MaximumTechnologyLevel">Highest permitted building level, inclusive.</param>
/// <param name="DecisionIntervalTicks">Simulation ticks between decisions.</param>
/// <param name="MaximumActions">Maximum number of intents returned by one decision.</param>
public sealed record EconomyDecisionRules(int MaximumTechnologyLevel, int DecisionIntervalTicks, int MaximumActions);
