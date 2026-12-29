using GameAi.AiBotArgon.Managers.Production;
using GameAi.AiBotArgon.Managers.Units;
using GameAi.AiBotArgon.Perception;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Combat;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.CampDefense;

/// <summary>Finds one affordable reinforcement for a visible attack that outmatches the opening guard.</summary>
internal static class OpeningResponse
{
    /// <summary>Allows a newly built defender to join the first twenty seconds of a fight at home.</summary>
    internal const int ResponseSeconds = 20;

    /// <summary>Ranks only counters that can leave a free factory in time for this attack.</summary>
    internal static UnitCandidate? Choose(AiWorldView world, Point home, IReadOnlyList<AiMobileObservation> defenders,
        IReadOnlyDictionary<int, CampSectorThreat> threats, int available)
    {
        if (available <= 0 || threats.Count == 0) return null;

        var enemies = threats.Values.SelectMany(t => t.VisibleEnemies)
            .Where(unit => !unit.IsAirborne && CombatPower.Of(unit, false) > 0)
            .DistinctBy(unit => unit.Id).ToArray();
        if (enemies.Length == 0) return null;

        var balance = CombatForce.Compare(CombatForce.Of(defenders), CombatForce.Of(enemies));
        if (balance.Own >= balance.Enemy) return null;

        int contact = enemies.Min(unit => ArrivalSeconds(unit, home));
        foreach (var order in world.OwnOrders)
        {
            if (order.IsPaused || order.Kind != ProductionOrderKind.Product ||
                !CombatDefinitionCatalog.TryGet(order.DefinitionId, out var combat) || !combat.IsArmed)
                continue;

            int duration = world.GetProductionTimeSeconds(ProductionDefinitionCatalog.Get(order.DefinitionId).ProductionTimeSeconds);
            if ((long)duration * order.RemainingCost <= (long)contact * order.TotalCost) return null;
        }

        var targets = CampDefenseProductionPlanner.VisibleEnemies(threats);
        return UnitChoice.Fighters(world.Faction)
            .Where(product => world.GetProductionTimeSeconds(product.ProductionTimeSeconds) <= contact + ResponseSeconds &&
                ProductionBudget.Price(world, product.DefinitionId) <= available &&
                world.FindProducers(product.DefinitionId).Any(factory =>
                    !world.OwnOrders.Any(order => order.ProducerEntityId == factory.Id) &&
                    world.CanStart(product.DefinitionId, factory.Id)))
            .Select(product => (Product: product, Value: UnitChoice.ValuePerCost(product, targets)))
            .Where(option => option.Value > 0)
            .OrderByDescending(option => option.Value).ThenBy(option => option.Product.ProductionTimeSeconds)
            .Select(option => new UnitCandidate(option.Product)).FirstOrDefault();
    }

    /// <summary>Estimates seconds to firing range using the same movement speed as the force estimate.</summary>
    private static int ArrivalSeconds(AiMobileObservation unit, Point home)
    {
        Point tile = AiGeometry.GetTile(unit.Position);
        int distance = Math.Max(Math.Abs(home.X - tile.X), Math.Abs(home.Y - tile.Y));
        int gap = Math.Max(0, distance - CombatRange.GetRangeInTiles(unit.DefinitionId));
        int speed = UnitDefinitionCatalog.Get(unit.DefinitionId).MovementSpeed;
        return gap * CombatDefinition.PixelsPerTile * 32 / Math.Max(1, speed * 30);
    }
}
