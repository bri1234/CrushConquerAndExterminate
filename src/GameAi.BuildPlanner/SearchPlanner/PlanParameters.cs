namespace GameAi.BuildPlanner;

/// <summary>One coordinate of the planner's search: a single field of <see cref="PlanCandidate"/>.</summary>
internal enum PlanParameter
{
    LowYieldFirst, EarlyResearch, ThirdExtractor, Credit, OrderLimit,
    TowerRole, TowerCount, TowerPosition,
    AttackUnit, AttackValue, AttackFactories, AttackPosition,
}

/// <summary>The values each search coordinate can take, and the coordinate sets of the searches.</summary>
internal static class PlanParameters
{
    /// <summary>Coordinates of the economic backbone and the credit.</summary>
    public static IReadOnlyList<PlanParameter> Economy { get; } =
        [PlanParameter.LowYieldFirst, PlanParameter.EarlyResearch, PlanParameter.ThirdExtractor, PlanParameter.Credit, PlanParameter.OrderLimit];

    /// <summary>Coordinates of the defense package together with the economy.</summary>
    public static IReadOnlyList<PlanParameter> Defense { get; } =
        [.. Economy, PlanParameter.TowerRole, PlanParameter.TowerCount, PlanParameter.TowerPosition];

    /// <summary>Coordinates of the attack package together with the economy.</summary>
    public static IReadOnlyList<PlanParameter> Attack { get; } =
        [.. Economy, PlanParameter.AttackUnit, PlanParameter.AttackValue, PlanParameter.AttackFactories, PlanParameter.AttackPosition];

    /// <summary>Every coordinate; the packages come first, because they change the plan most.</summary>
    public static IReadOnlyList<PlanParameter> All { get; } =
    [
        PlanParameter.TowerCount, PlanParameter.TowerRole, PlanParameter.TowerPosition,
        PlanParameter.AttackValue, PlanParameter.AttackUnit, PlanParameter.AttackFactories, PlanParameter.AttackPosition,
        .. Economy,
    ];

    /// <summary>
    /// Lists the candidates that differ from a candidate in one coordinate, without the candidate itself.
    /// The details of a package that the candidate does not contain are not varied, since they cannot
    /// change the build order.
    /// </summary>
    public static IEnumerable<PlanCandidate> Neighbors(PlanCandidate candidate, PlanParameter parameter, BuildPlannerOptions options)
    {
        int positions = CandidateBuilder.BackboneLength(candidate);
        bool towers = candidate.TowerCount > 0, attack = candidate.AttackValueLevel > 0;
        IEnumerable<PlanCandidate> variants = parameter switch
        {
            PlanParameter.LowYieldFirst => [candidate with { LowYieldFirst = !candidate.LowYieldFirst }],
            PlanParameter.EarlyResearch => [candidate with { EarlyResearch = !candidate.EarlyResearch }],
            PlanParameter.ThirdExtractor => Enum.GetValues<ThirdExtractorTiming>().Select(t => candidate with { ThirdExtractor = t }),
            PlanParameter.Credit => Range(options.Credits.Count).Select(i => candidate with { CreditIndex = i }),
            PlanParameter.OrderLimit => Range(options.OrderLimits.Count).Select(i => candidate with { OrderLimitIndex = i }),
            PlanParameter.TowerRole when towers => Range(options.TowerRoles.Count).Select(i => candidate with { TowerIndex = i }),
            PlanParameter.TowerCount => Range(options.MaximumTowers + 1).Select(i => candidate with { TowerCount = i }),
            PlanParameter.TowerPosition when towers => Positions(positions).Select(i => candidate with { TowerPosition = i }),
            PlanParameter.AttackUnit when attack => Range(options.AttackUnitRoles.Count).Select(i => candidate with { AttackUnitIndex = i }),
            PlanParameter.AttackValue => Range(options.MaximumAttackValueLevel + 1).Select(i => candidate with { AttackValueLevel = i }),
            PlanParameter.AttackFactories when attack => Range(options.MaximumAttackFactories).Select(i => candidate with { AttackFactories = i + 1 }),
            PlanParameter.AttackPosition when attack => Positions(positions + candidate.TowerCount).Select(i => candidate with { AttackPosition = i }),
            _ => [],
        };
        return variants.Where(variant => variant != candidate);
    }

    /// <summary>Enumerates the package positions up to the end of a list of the given length.</summary>
    private static IEnumerable<int> Positions(int length) => Enumerable.Range(EconomyBackbone.FirstPackagePosition,
        length - EconomyBackbone.FirstPackagePosition + 1);

    /// <summary>Enumerates 0 to count − 1.</summary>
    private static IEnumerable<int> Range(int count) => Enumerable.Range(0, count);
}
