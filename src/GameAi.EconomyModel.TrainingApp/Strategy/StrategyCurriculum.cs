using GameAi.EconomyModel.Game;
using GameCoreLib.Multiplayer.Lobby;

namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Defines independent economic tasks that exercise strategic investment, composition and recovery.</summary>
internal static class StrategyCurriculum
{
    /// <summary>Gets the categories required for economic strategy screening in every faction.</summary>
    internal static IReadOnlyList<string> Categories { get; } = Array.AsReadOnly(new[]
    {
        "opening", "growth", "production", "mixed-army", "technology", "replacement", "recovery", "scarcity",
    });

    /// <summary>Configures scoring tasks and actual losses without publishing the requested plans to the bot.</summary>
    internal static EconomyHeadlessEpisode Configure(EconomyHeadlessEpisode episode, int stage)
    {
        if (stage < 0 || stage >= Categories.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(stage));
        }
        int middle = episode.MaximumTicks / 2;
        int deadline = episode.MaximumTicks / 3;
        var opening = new EconomyHeadlessDemandPhase(0,
            [new("InfantryType1", 12), new("PowerStation", 1, EconomyHeadlessGoalKind.Buildings)], new(1, 2, 1, 1, 8));
        var sustained = new EconomyHeadlessDemandPhase(middle,
            [new("InfantryType1", 48, DeadlineAfterTicks: deadline)], new(2, 3, 1, 2, 16));
        var result = episode with { Category = Categories[stage], DemandPhases = [opening, sustained] };
        return stage switch
        {
            0 => result with { DemandPhases = [opening] },
            1 => result,
            2 => result with
            {
                DemandPhases = [opening, sustained with
                {
                    Goals = [new("InfantryType1", 64, DeadlineAfterTicks: deadline),
                        new("InfantryFactory", 2, EconomyHeadlessGoalKind.Buildings, DeadlineAfterTicks: deadline)],
                    Capacity = new(2, 3, 1, 2, 20),
                }],
            },
            3 => result with
            {
                DemandPhases = [opening, sustained with
                {
                    Goals = [new("InfantryType1", 32), new("InfantryType2", 8, DeadlineAfterTicks: deadline), new("VehicleType1", 4)],
                }],
            },
            4 => result with
            {
                DemandPhases = [opening, sustained with
                {
                    Goals = [new("InfantryType1", 32), new("InfantryFactory", 1, EconomyHeadlessGoalKind.Upgrade,
                        DeadlineAfterTicks: deadline), new("InfantryType2", 8)],
                }],
            },
            5 => result with
            {
                DemandPhases = [opening, sustained with
                {
                    Goals = [new("InfantryType1", 32, Priority: EconomyGoalPriority.Urgent, DeadlineAfterTicks: deadline)],
                }],
                Disruptions = [new(middle, "InfantryType1", 4)],
            },
            6 => result with
            {
                DemandPhases = [opening, sustained with
                {
                    Goals = [new("InfantryType1", 24), new("PowerStation", 1, EconomyHeadlessGoalKind.Buildings,
                        EconomyGoalPriority.Urgent, deadline)],
                }],
                Disruptions = [new(middle, "PowerStation")],
            },
            _ => result with { OilDeposits = MultiplayerOilDeposits.Low, Obstacles = true },
        };
    }
}
