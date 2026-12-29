using GameCoreLib.Ai;
using GameCoreLib.Production;
using GameCoreLib.Buildings;
using GameCoreLib.Numerics;

namespace GameAi.AiBotNeon.Combat;

/// <summary>Offers a bounded mixture of threats, economic opportunities and nearby targets to the neural scorer.</summary>
public static class CombatTargets
{
    /// <summary>Retains nearby opponents while reserving alternatives for base defense and high-value targets.</summary>
    public static IReadOnlyList<IAiObservation> Select(AiWorldView world, IReadOnlyList<IAiObservation> enemies, FixedVector2 center)
    {
        var close = enemies.OrderBy(enemy => CombatCandidates.Distance(enemy.Position, center)).ThenBy(enemy => enemy.Id).Take(6);
        var threats = enemies.Where(enemy => CombatStrength.Power(enemy) > 0 && world.OwnStructureObservations
            .Any(building => CombatCandidates.Distance(building.Position, enemy.Position) <= 20))
            .OrderByDescending(CombatStrength.Power).ThenBy(enemy => enemy.Id).Take(3);
        var opportunities = enemies.OrderByDescending(EconomicValue).ThenByDescending(Value)
            .ThenBy(enemy => CombatCandidates.Distance(enemy.Position, center)).ThenBy(enemy => enemy.Id).Take(3);
        return close.Concat(threats).Concat(opportunities).DistinctBy(enemy => enemy.Id).ToArray();
    }

    /// <summary>Exposes public replacement value without reading any hidden owner state.</summary>
    public static double Value(IAiObservation target)
    {
        int id = target is AiMobileObservation unit ? unit.DefinitionId : ((AiStructureObservation)target).DefinitionId;
        return ProductionDefinitionCatalog.TryGet(id, out var product) ? Math.Clamp(product.Cost / 3000.0, 0, 1) : 0;
    }

    /// <summary>Identifies observable economic targets from public catalog capabilities.</summary>
    public static double EconomicValue(IAiObservation target)
    {
        if (target is AiMobileObservation unit) return unit.IsOilTanker ? 1 : 0;
        if (target is not AiStructureObservation building) return 0;
        var definition = BuildingDefinitionCatalog.Get(building.DefinitionId);
        return definition.RequiresOilPatch || definition.AcceptsOilDeliveries ? 1 : definition.ProducesMobileUnits ? 0.6 : 0.2;
    }
}
