namespace GameAi.BuildPlanner;

/// <summary>Whether and where the backbone builds a third extractor with its tankers.</summary>
public enum ThirdExtractorTiming
{
    /// <summary>No third extractor.</summary>
    None,

    /// <summary>After the first block of passive-income buildings.</summary>
    Late,

    /// <summary>Directly after the power stations of the second extractor.</summary>
    Early,
}

/// <summary>
/// The few parameters from which <see cref="CandidateBuilder"/> assembles one build order: a variant
/// of the economic backbone, the credit and order limit, and a defense and an attack package. The towers
/// are inserted before a position of the backbone, the attack package before a position of the list
/// that includes the towers. Positions are clamped to the range from
/// <see cref="EconomyBackbone.FirstPackagePosition"/> to the end of the list.
/// </summary>
/// <param name="LowYieldFirst">Builds the low-yield buildings before the high-yield ones.</param>
/// <param name="EarlyResearch">Starts the research building and headquarters upgrades before the last power stations.</param>
/// <param name="ThirdExtractor">Whether and where a third extractor, the vehicle factory level for tankers, and two tankers are added.</param>
/// <param name="CreditIndex">Index into <see cref="BuildPlannerOptions.Credits"/>.</param>
/// <param name="OrderLimitIndex">Index into <see cref="BuildPlannerOptions.OrderLimits"/>.</param>
/// <param name="TowerIndex">Index into <see cref="BuildPlannerOptions.TowerRoles"/>.</param>
/// <param name="TowerCount">Number of towers, zero for no defense package.</param>
/// <param name="TowerPosition">Backbone index before which the towers are started.</param>
/// <param name="AttackUnitIndex">Index into <see cref="BuildPlannerOptions.AttackUnitRoles"/>.</param>
/// <param name="AttackValueLevel">Unit value in multiples of <see cref="BuildPlannerOptions.AttackValueStep"/>, zero for no attack package.</param>
/// <param name="AttackFactories">Number of factories that produce the attack units.</param>
/// <param name="AttackPosition">Index in the backbone with towers before which the attack package is started.</param>
public sealed record PlanCandidate(bool LowYieldFirst = false, bool EarlyResearch = false, ThirdExtractorTiming ThirdExtractor = ThirdExtractorTiming.None,
    int CreditIndex = 0, int OrderLimitIndex = 0, int TowerIndex = 0, int TowerCount = 0, int TowerPosition = EconomyBackbone.FirstPackagePosition,
    int AttackUnitIndex = 0, int AttackValueLevel = 0, int AttackFactories = 1, int AttackPosition = EconomyBackbone.FirstPackagePosition);
