using GameCoreLib.Multiplayer.Lobby;

namespace GameAi.EconomyModel.Game;

/// <summary>Creates affordable economic exercises with known current strategy and hidden future changes.</summary>
public static class EconomyHeadlessCurriculum
{
    /// <summary>Retains opening cases while introducing throughput, technology, expansion, recovery, reserves and pauses.</summary>
    public static EconomyHeadlessEpisode Configure(EconomyHeadlessEpisode episode, int stage)
    {
        if (stage is < 0 or > 6)
        {
            throw new ArgumentOutOfRangeException(nameof(stage));
        }
        int middle = episode.MaximumTicks / 2;
        var opening = new EconomyHeadlessDemandPhase(0, [new("InfantryType1", Math.Max(8, episode.UnitTarget / 3))],
            new(1, 2, 1, 1, 8));
        var growth = new EconomyHeadlessDemandPhase(middle,
            [new("InfantryType1", episode.UnitTarget, DeadlineAfterTicks: episode.MaximumTicks / 3)], new(2, 3, 2, 2, 18));
        return stage switch
        {
            0 => episode with { Category = "opening", DemandPhases = [opening] },
            1 => episode with { Category = "sustained", DemandPhases = [opening, growth] },
            2 => episode with
            {
                Category = "mixed-technology", DemandPhases = [opening, new(middle,
                    [new("InfantryType1", episode.UnitTarget / 2), new("InfantryType2", Math.Max(5, episode.UnitTarget / 4)),
                        new("InfantryFactory", 2, EconomyHeadlessGoalKind.Upgrade)], new(1, 3, 2, 2, 18))],
            },
            3 => episode with
            {
                Category = "expansion-scarcity", OilDeposits = MultiplayerOilDeposits.Low,
                DemandPhases = [opening, growth with { Capacity = new(2, 4, 2, 2, 25) }],
            },
            4 => episode with
            {
                Category = "recovery", DemandPhases = [opening, growth],
                Disruptions = [new(middle, "Tanker"), new(middle + episode.MaximumTicks / 8, "PowerStation")],
            },
            5 => episode with
            {
                Category = "saving-urgent", DemandPhases = [opening with { ResourceReserve = 600 },
                    new(middle, [new("InfantryType1", episode.UnitTarget, Priority: EconomyGoalPriority.Urgent,
                        DeadlineAfterTicks: episode.MaximumTicks / 4)], new(1, 2, 1, 1, 12))],
            },
            _ => episode with
            {
                Category = "pause-saturation", DemandPhases = [opening, new(episode.MaximumTicks / 3, [], new(1, 1, 0, 1, 0)),
                    growth with { Tick = episode.MaximumTicks / 3 * 2 }],
            },
        };
    }
}
