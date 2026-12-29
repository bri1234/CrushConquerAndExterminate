namespace GameAi.EconomyModel.Game;

/// <summary>A deterministic loss exercise applied by the scenario host, never included in policy observations in advance.</summary>
public sealed record EconomyHeadlessDisruption(int Tick, string Role, int Count = 1);
