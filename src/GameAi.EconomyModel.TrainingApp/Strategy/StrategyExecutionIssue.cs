namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Preserves rejected execution feedback so failed command admission and unobserved effects can be investigated.</summary>
internal sealed record StrategyExecutionIssue(int Tick, string Reason);
