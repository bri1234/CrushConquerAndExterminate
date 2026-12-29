namespace GameAi.EconomyModel.Validation;

/// <summary>Combines the economic model run with its comparison against the normal game simulation.</summary>
public sealed record EconomyValidationResult(EconomyResult Model, EconomyReplayReport Replay);
