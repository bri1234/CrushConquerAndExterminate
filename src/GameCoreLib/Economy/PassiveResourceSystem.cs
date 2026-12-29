using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Production;

namespace GameCoreLib.Economy;

/// <summary>Credits operational passive resource buildings after production and lifecycle advancement.</summary>
public static class PassiveResourceSystem
{
    /// <summary>Pays on the first operational tick and every complete interval thereafter.</summary>
    /// <remarks>
    /// The persisted lifecycle age preserves each building's independent payment phase through
    /// level saves, lockstep snapshots and ownership changes. Leaving the operational state resets it.
    /// </remarks>
    public static void AdvanceTick(GameMap map, IReadOnlyDictionary<int, PlayerProductionState> players)
    {
        foreach (var building in map.Entities.OfType<Building>())
        {
            if (building.State != StructureState.Operational || building.IsDestroyed ||
                PassiveResourceIncome.ForBuilding(building.DefinitionId) is not { } income)
            {
                continue;
            }

            bool due = building.StateElapsedTicks % income.IntervalTicks == 0;
            building.AdvanceStateTick();
            if (due && players.TryGetValue(building.OwnerId, out var player))
            {
                player.AddResources(income.Amount, isIncome: true);
            }
        }
    }
}
