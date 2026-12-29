using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameCoreLib.Ai;

namespace GameAi.AiBotNeon.Strategy;

/// <summary>Adds a bounded support-unit target through the existing economic spender and prerequisite budget.</summary>
public static class SupportProduction
{
    /// <summary>Preserves emergency reserves, checks technology and merges absolute targets without queueing commands.</summary>
    public static StrategyPlan Apply(AiWorldView world, StrategyObservation observation, EconomyDefinitions definitions,
        StrategyPlan plan, IEnumerable<(int? Product, int Count)> requests)
    {
        if (plan.IsEmergency) return plan;
        var goals = plan.Demand.Goals.ToList();
        double budget = Math.Max(0, world.Resources - plan.ResourceReserve - observation.OutstandingCosts) +
            Math.Max(0, observation.Economy.Metrics.IncomePerSecond) * 60;
        var fundedBuildings = new Dictionary<int, int>();
        var fundedUnits = new Dictionary<int, int>();
        foreach (var (id, count) in requests)
        {
            if (id is not int productId) continue;
            var product = definitions.Products[productId];
            if (!StrategyCandidates.CanRequest(product, observation, definitions)) continue;
            int owned = world.OwnUnitObservations.Count(unit => unit.DefinitionId == productId) +
                world.OwnOrders.Where(order => order.DefinitionId == productId).Sum(order => order.RemainingCount);
            // A scout can share a product with a later, more expensive raid request.
            int covered = Math.Max(owned, fundedUnits.GetValueOrDefault(productId));
            long cost = (long)Math.Max(0, count - covered) * product.Cost;
            var additions = new List<EconomyGoal>(goals);
            var required = new Dictionary<int, int>();
            Require(product.ProducerId, product.RequiredLevel);
            if (product.RequiredWeaponsDefinitionId != 0) Require(product.RequiredWeaponsDefinitionId, product.RequiredWeaponsLevel);
            bool possible = true;
            foreach (var (buildingId, level) in required)
            {
                var buildingProduct = definitions.Products[buildingId];
                if (!StrategyCandidates.CanRequest(buildingProduct, observation, definitions)) { possible = false; break; }
                if (!observation.ExpectedBuildings.ContainsKey(buildingId) && !fundedBuildings.ContainsKey(buildingId)) cost += buildingProduct.Cost;
                if (!additions.OfType<EconomyBuildingGoal>().Any(goal => goal.ProductId == buildingId))
                    additions.Add(new EconomyBuildingGoal(StrategyCandidates.GoalId(buildingId, 1), buildingId, 1));
                var building = observation.Economy.Buildings.Where(item => item.DefinitionId == buildingId)
                    .OrderByDescending(item => item.Level).ThenBy(item => item.Id).FirstOrDefault();
                int fundedLevel = Math.Max(building?.Level ?? 0, fundedBuildings.GetValueOrDefault(buildingId));
                for (int upgrade = fundedLevel; upgrade < level; upgrade++)
                    cost += definitions.Upgrades[upgrade].Cost;
                if (building is not null && building.Level < level)
                {
                    var upgrade = additions.OfType<EconomyUpgradeGoal>().FirstOrDefault(goal => goal.BuildingId == building.Id);
                    if (upgrade is null) additions.Add(new EconomyUpgradeGoal(StrategyCandidates.GoalId(buildingId, 2, building.Id), building.Id, level));
                    else if (upgrade.Level < level) { additions.Remove(upgrade); additions.Add(upgrade with { Level = level }); }
                }
            }
            if (!possible || cost > budget) continue;
            var existing = goals.OfType<EconomyUnitGoal>().FirstOrDefault(goal => goal.ProductId == productId);
            if (existing is null) additions.Add(new EconomyUnitGoal(StrategyCandidates.GoalId(productId, 0), productId, count));
            else if (existing.Count < count) { additions.Remove(existing); additions.Add(existing with { Count = count }); }
            fundedUnits[productId] = Math.Max(covered, count);
            foreach (var (buildingId, level) in required)
                fundedBuildings[buildingId] = Math.Max(fundedBuildings.GetValueOrDefault(buildingId), level);
            goals = additions;
            budget -= cost;

            /// <summary>Closes the small producer and research prerequisite graph before budgeting it.</summary>
            void Require(int buildingId, int level)
            {
                if (buildingId == 0 || required.GetValueOrDefault(buildingId, -1) >= level) return;
                required[buildingId] = level;
                var building = definitions.Products[buildingId];
                Require(building.ProducerId, building.RequiredLevel);
                if (building.RequiredWeaponsDefinitionId != 0) Require(building.RequiredWeaponsDefinitionId, building.RequiredWeaponsLevel);
                if (level > 0 && definitions.Resolve(BuildOrderRoles.ResearchBuilding) is { } research) Require(research.Id, 0);
            }
        }
        return new(plan.Kind, new EconomyDemand(goals, plan.Demand.Capacity), plan.ResourceReserve,
            plan.AllowedExpansionSourceIds, plan.IsEmergency, plan.Reason);
    }

}
