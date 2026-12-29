namespace GameAi.EconomyModel.Game;

/// <summary>Extends economic learning with verifiable losses, natural depletion and transport investment.</summary>
public static class EconomyHeadlessRecoveryCurriculum
{
    /// <summary>Gets the number of exercises required in each faction and partition.</summary>
    public const int CaseCount = 12;

    /// <summary>Creates current external tasks without exposing the later interventions to the acting network.</summary>
    public static EconomyHeadlessEpisode Configure(EconomyHeadlessEpisode episode, int stage)
    {
        if (stage is < 0 or >= CaseCount)
        {
            throw new ArgumentOutOfRangeException(nameof(stage));
        }
        int middle = episode.MaximumTicks / 2;
        int deadline = episode.MaximumTicks / 3;
        var opening = new EconomyHeadlessDemandPhase(0, [new("InfantryType1", 12)], new(1, 2, 0, 1, 12));
        var growth = new EconomyHeadlessDemandPhase(middle, [new("InfantryType1", 40, DeadlineAfterTicks: deadline)], new(1, 2, 0, 2, 16));
        var recovery = episode with { DemandPhases = [opening, growth] };
        if (stage < 7)
        {
            var original = EconomyHeadlessCurriculum.Configure(episode, stage);
            return stage == 2 ? original with
            {
                DemandPhases = [opening, new(middle, [new("InfantryType1", 24), new("InfantryType2", 8),
                    new("VehicleType1", 4), new("InfantryFactory", 2, EconomyHeadlessGoalKind.Buildings),
                    new("InfantryFactory", 2, EconomyHeadlessGoalKind.Upgrade, DeadlineAfterTicks: deadline)], new(1, 2, 0, 2, 16))],
            } : original;
        }
        return stage switch
        {
            7 => recovery with { Category = "extractor-recovery", Disruptions = [new(middle, "OilExtractor")] },
            8 => recovery with { Category = "producer-recovery", Disruptions = [new(middle, "InfantryFactory")] },
            9 => recovery with
            {
                Category = "research-recovery",
                DemandPhases = [new(0, [new("InfantryType1", 12), new("ResearchBuilding", 1, EconomyHeadlessGoalKind.Buildings)], new(1, 2, 0, 1, 12)),
                    new(middle, [new("InfantryType1", 24), new("InfantryType2", 8), new("InfantryFactory", 2, EconomyHeadlessGoalKind.Upgrade),
                        new("ResearchBuilding", 1, EconomyHeadlessGoalKind.Buildings)], new(1, 2, 0, 1, 12))],
                Disruptions = [new(middle, "ResearchBuilding")],
            },
            10 => recovery with { Category = "depletion", InitialPrimaryOil = 240,
                DemandPhases = [opening, growth with { Capacity = new(1, 2, 0, 2, 16) }] },
            _ => recovery with { Category = "useful-tankers", DemandPhases =
                [new(0, [new("InfantryType1", 64, DeadlineAfterTicks: episode.MaximumTicks * 3 / 4)], new(1, 2, 0, 2, 24))] },
        };
    }
}
