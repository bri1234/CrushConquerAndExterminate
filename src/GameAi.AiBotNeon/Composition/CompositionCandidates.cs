using GameAi.AiBotNeon.Strategy;
using GameAi.BuildOrder;
using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Composition;

/// <summary>Offers a small capability-checked army menu without incremental queue requests.</summary>
public static class CompositionCandidates
{
    /// <summary>Returns the baseline ground roles shared with the ground-production curriculum.</summary>
    public static IReadOnlyList<string> Roles { get; } = Array.AsReadOnly(new[] {
        BuildOrderRoles.InfantryType1, BuildOrderRoles.InfantryType2, BuildOrderRoles.VehicleType1 });

    /// <summary>Creates two mixes at two sizes, plus legal continuation, replenishment and waiting.</summary>
    public static IReadOnlyList<CompositionChoice> Create(StrategyObservation observation, EconomyDefinitions definitions,
        StrategyPlan package, CompositionChoice? current, IReadOnlyDictionary<int, int> deadlines, bool motorized = false)
    {
        var choices = new List<CompositionChoice>();
        var products = ArmyCapabilities.Products(definitions);
        int? counter = observation.EnemyVehicles > 0
            ? ArmyCapabilities.GroundCounter(definitions, observation, GameCoreLib.Combat.DamageClass.Vehicle)?.Id
            : observation.Economy.Tick >= 300 * definitions.TicksPerSecond && observation.Economy.Resources >= 4000
                ? ArmyCapabilities.GroundCounter(definitions, observation, GameCoreLib.Combat.DamageClass.Building)?.Id : null;
        int requestedBasic = package.Demand.Goals.OfType<EconomyUnitGoal>()
            .Where(goal => goal.ProductId == products[0]?.Id).Select(goal => goal.Count).DefaultIfEmpty(16).Max();
        int largeBasic = Math.Clamp(Math.Min(requestedBasic, observation.Economy.UnitCount(products[0]!.Id) + 8), 16, 32);
        Add(CompositionAction.Wait, 0, 0, 0);
        if (!observation.HasIncomeChain(definitions) &&
            observation.Economy.Resources - observation.OutstandingCosts - package.ResourceReserve < 2000) return choices;
        Add(CompositionAction.InfantrySmall, 8, 4, 0);
        Add(CompositionAction.InfantryLarge, largeBasic, largeBasic / 2, 0);
        Add(CompositionAction.VehiclesSmall, 8, 0, 2, vehicleProduct: counter);
        Add(CompositionAction.VehiclesLarge, largeBasic, 0, Math.Max(4, largeBasic / 4), vehicleProduct: counter);
        if (motorized && ArmyCapabilities.MotorizedUnit(definitions) is { } vehicle)
        {
            // Increase an absolute target in affordable batches. Queued vehicles already count towards the target.
            int covered = observation.Economy.UnitCount(vehicle.Id, queued: true);
            int maximum = Math.Min(28, vehicle.MaximumCount);
            foreach (int batch in new[] { 6, 3, 1 })
            {
                int target = current?.VehicleProduct == vehicle.Id && current.Basic == 0 && current.Vehicles > covered
                    ? current.Vehicles : maximum;
                int count = Math.Min(target, covered + batch);
                if (count <= 0) break;
                int before = choices.Count;
                Add(CompositionAction.Motorized, 0, 0, count, vehicleProduct: vehicle.Id);
                if (choices.Count > before) break;
            }
        }
        if (observation.EnemyAircraft > 0)
            Add(CompositionAction.AirDefense, 8, 0, 2, antiAir: Math.Clamp(observation.EnemyAircraft * 2, 2, 8));
        Add(CompositionAction.AirSupport, 8, 0, 2, aircraft: 2);
        if (observation.DamagedVehicles > 0)
            Add(CompositionAction.Repair, 8, 0, 2, repair: true);
        if (current is not null)
        {
            Add(CompositionAction.Continue, current.Basic, current.Secondary, current.Vehicles, current.Aircraft, current.AntiAir, current.RepairBay, current.VehicleProduct);
            if (observation.RecentUnitLosses > 0)
                Add(CompositionAction.Replenish, current.Basic, current.Secondary, current.Vehicles, current.Aircraft, current.AntiAir, current.RepairBay, current.VehicleProduct);
        }
        return choices.AsReadOnly();

        /// <summary>Builds one independent complete plan, including affordable missing prerequisites.</summary>
        void Add(CompositionAction action, int basic, int secondary, int vehicles, int aircraft = 0, int antiAir = 0, bool repair = false, int? vehicleProduct = null)
        {
            var products = ArmyCapabilities.Products(definitions);
            if (vehicleProduct is { } vehicleId) products[2] = definitions.Products[vehicleId];
            int[] counts = [basic, secondary, vehicles, aircraft, antiAir];
            var goals = package.Demand.Goals.Where(goal => goal is not EconomyUnitGoal unit || !ArmyCapabilities.IsCombatUnit(unit.ProductId)).ToList();
            var required = new Dictionary<int, int>();
            long missingCost = 0;
            int missingUnits = 0;
            // Air defense can resolve to an existing ground role: merge its absolute target, never queue twice.
            for (int index = 0; index < 4; index++)
                if (products[index]?.Id == products[4]?.Id) { counts[index] = Math.Max(counts[index], counts[4]); counts[4] = 0; }
            for (int index = 0; index < products.Length; index++)
            {
                var product = products[index];
                if (counts[index] == 0) continue;
                if (product is null) return;
                if (!StrategyCandidates.CanRequest(product, observation, definitions)) return;
                int covered = observation.Economy.UnitCount(product.Id, queued: true);
                int missing = Math.Max(0, counts[index] - covered);
                if (missing > 0 && deadlines.TryGetValue(product.Id, out int deadline) && deadline <= observation.Economy.Tick) return;
                missingUnits += missing;
                missingCost += (long)missing * product.Cost;
                if (missing > 0)
                {
                    Require(product.ProducerId, product.RequiredLevel);
                    if (product.RequiredWeaponsDefinitionId != 0) Require(product.RequiredWeaponsDefinitionId, product.RequiredWeaponsLevel);
                }
                var urgency = action == CompositionAction.Replenish ? EconomyGoalPriority.Urgent : EconomyGoalPriority.Normal;
                goals.Add(new EconomyUnitGoal(StrategyCandidates.GoalId(product.Id, 0), product.Id, counts[index], urgency,
                    missing > 0 ? deadlines.GetValueOrDefault(product.Id, observation.Economy.Tick + 300 * definitions.TicksPerSecond) : null));
            }
            if (repair)
            {
                var bay = definitions.Resolve(BuildOrderRoles.RepairBuilding);
                if (bay is null || !StrategyCandidates.CanRequest(bay, observation, definitions)) return;
                Require(bay.Id, 0);
                Require(bay.ProducerId, bay.RequiredLevel);
                if (bay.RequiredWeaponsDefinitionId != 0) Require(bay.RequiredWeaponsDefinitionId, bay.RequiredWeaponsLevel);
            }
            foreach (var (id, level) in required.ToArray())
            {
                var product = definitions.Products[id];
                if (!StrategyCandidates.CanRequest(product, observation, definitions)) return;
                if (!observation.ExpectedBuildings.ContainsKey(id)) missingCost += product.Cost;
                var existing = goals.OfType<EconomyBuildingGoal>().FirstOrDefault(goal => goal.ProductId == id);
                if (existing is null) goals.Add(new EconomyBuildingGoal(StrategyCandidates.GoalId(id, 1), id, 1));
                var building = observation.Economy.Buildings.Where(building => building.DefinitionId == id)
                    .OrderByDescending(building => building.Level).ThenBy(building => building.Id).FirstOrDefault();
                for (int upgrade = building?.Level ?? 0; upgrade < level; upgrade++) missingCost += definitions.Upgrades[upgrade].Cost;
                if (level > (building?.Level ?? 0))
                {
                    var research = definitions.Resolve(BuildOrderRoles.ResearchBuilding)!;
                    if (!observation.ExpectedBuildings.ContainsKey(research.Id) && goals.OfType<EconomyBuildingGoal>().All(goal => goal.ProductId != research.Id))
                        missingCost += research.Cost;
                    if (goals.OfType<EconomyBuildingGoal>().All(goal => goal.ProductId != research.Id))
                        goals.Add(new EconomyBuildingGoal(StrategyCandidates.GoalId(research.Id, 1), research.Id, 1));
                    if (building is not null && goals.OfType<EconomyUpgradeGoal>().All(goal => goal.BuildingId != building.Id))
                        goals.Add(new EconomyUpgradeGoal(StrategyCandidates.GoalId(id, 2, building.Id), building.Id, level));
                }
            }
            double funds = Math.Max(0, observation.Economy.Resources - observation.OutstandingCosts - package.ResourceReserve);
            double budget = funds + Math.Max(0, observation.Economy.Metrics.IncomePerSecond) * 120;
            if (missingCost > budget) return;
            var plan = new StrategyPlan(package.Kind, new EconomyDemand(goals, package.Demand.Capacity), package.ResourceReserve,
                package.AllowedExpansionSourceIds, package.IsEmergency, $"neural composition: {action}");
            var features = new double[NeuralCompositionModel.FeatureCount];
            StrategyFeatureEncoder.Encode(observation, definitions).Select(value => (double)value).ToArray().CopyTo(features, 0);
            // Share the vehicle action input. Absolute infantry and vehicle totals distinguish the two mixes.
            int category = (int)(action == CompositionAction.Motorized ? CompositionAction.VehiclesLarge : action);
            features[category < 7 ? 48 + category : 64 + category - 7] = 1;
            features[55] = Math.Min(1, basic / 24.0);
            features[56] = Math.Min(1, secondary / 12.0);
            features[57] = Math.Min(1, vehicles / 6.0);
            features[58] = Math.Min(1, missingCost / 30000.0);
            features[59] = Math.Min(1, missingUnits / 32.0);
            features[60] = current is not null && current.Basic == basic && current.Secondary == secondary && current.Vehicles == vehicles &&
                current.Aircraft == aircraft && current.AntiAir == antiAir && current.RepairBay == repair &&
                current.VehicleProduct == (vehicles > 0 ? products[2]?.Id : null) ? 1 : 0;
            features[61] = Math.Min(1, funds / 30000.0);
            features[62] = Math.Min(1, (basic + secondary + vehicles + aircraft + antiAir) / 32.0);
            features[63] = observation.RecentUnitLosses > 0 && missingUnits > 0 ? 1 : 0;
            features[67] = aircraft / 4.0;
            features[68] = antiAir / 8.0;
            features[69] = repair ? 1 : 0;
            features[70] = Math.Min(1, observation.EnemyAircraft / 8.0);
            features[71] = Math.Min(1, observation.EnemyVehicles / 16.0);
            features[72] = Math.Min(1, observation.EnemyAirDefenses / 8.0);
            features[73] = Math.Min(1, observation.DamagedVehicles / 8.0);
            choices.Add(new(action, basic, secondary, vehicles, missingCost, plan, features)
                { Aircraft = aircraft, AntiAir = antiAir, RepairBay = repair, VehicleProduct = vehicles > 0 ? products[2]?.Id : null });

            /// <summary>Merges duplicate producer/weapon prerequisites and their required technology.</summary>
            void Require(int id, int level)
            {
                required[id] = Math.Max(required.GetValueOrDefault(id), level);
            }
        }
    }
}
