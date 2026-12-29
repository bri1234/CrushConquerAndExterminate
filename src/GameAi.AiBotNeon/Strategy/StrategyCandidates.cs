using GameAi.BuildOrder;
using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Strategy;

/// <summary>Generates bounded target packages; affordability and command legality remain economic execution checks.</summary>
public static class StrategyCandidates
{
    /// <summary>The role-based package schema, independent of the economy's action shortlist.</summary>
    public const string Schema = "neon-strategy-packages-2";

    /// <summary>Builds only alternatives supported by the current faction, technology ceiling and observed sources.</summary>
    public static IReadOnlyList<StrategyPlan> Create(StrategyObservation observation, EconomyDefinitions definitions)
    {
        var candidates = new List<StrategyPlan>();
        bool incomeChain = observation.HasIncomeChain(definitions);
        int army = observation.ArmyCount(definitions);
        bool alternativeUnits = new[] { BuildOrderRoles.InfantryType2, BuildOrderRoles.VehicleType1 }
            .Any(role => CanRequest(definitions.Resolve(role), observation, definitions));
        bool recovery = observation.MissingEstablishedBuildings.Count > 0 || observation.WasEconomyEstablished && !incomeChain;

        Add(StrategyKind.Bootstrap, false, "establish oil income and initial infantry production");
        if (incomeChain || observation.Sources.Any(source => source.Allowed))
        {
            Add(StrategyKind.Growth, false, "permit useful extraction, tanker and conversion investment");
        }
        if (incomeChain && (observation.Economy.Metrics.IncomePerSecond >= 8 || observation.Economy.Resources >= 2500))
        {
            Add(StrategyKind.Production, false, "increase requested output and parallel production");
            if (alternativeUnits)
            {
                Add(StrategyKind.MixedArmy, false, "combine basic infantry with available infantry and vehicle roles");
            }
        }
        var factory = HighestBuilding(observation, definitions.Resolve(BuildOrderRoles.InfantryFactory)?.Id ?? 0);
        int nextLevel = factory is null ? 0 : factory.Level + 1;
        long researchCost = definitions.Resolve(BuildOrderRoles.ResearchBuilding)?.Cost ?? 0;
        if (incomeChain && army >= 12 && nextLevel > 0 && nextLevel <= observation.MaximumTechnologyLevel &&
            definitions.Resolve(BuildOrderRoles.InfantryFactory) is { Upgradeable: true } &&
            CanRequest(definitions.Resolve(BuildOrderRoles.ResearchBuilding), observation, definitions) &&
            nextLevel < definitions.Upgrades.Count && observation.Economy.Resources - observation.OutstandingCosts >=
                researchCost + definitions.Upgrades[0].Cost)
        {
            Add(StrategyKind.Technology, false, "fund the next useful infantry-production technology level");
        }
        if (observation.RecentUnitLosses > 0 || observation.NearbyThreatStrength >= 1)
        {
            Add(StrategyKind.Replacement, true, "replace own losses and reinforce against local observed pressure");
        }
        if (recovery)
        {
            Add(StrategyKind.Recovery, true, "restore previously operational infrastructure or exhausted income routes");
        }
        return candidates.AsReadOnly();

        /// <summary>Adds one package with stable role-based goal identities.</summary>
        void Add(StrategyKind kind, bool emergency, string reason) => candidates.Add(Build(kind, emergency, reason, observation, definitions));
    }

    /// <summary>Constructs desired totals, never incremental production commands.</summary>
    private static StrategyPlan Build(StrategyKind kind, bool emergency, string reason,
        StrategyObservation observation, EconomyDefinitions definitions)
    {
        int seconds = observation.Economy.Tick / definitions.TicksPerSecond;
        int basicTarget = Math.Clamp(12 + seconds / 60 * 8, 12, 80);
        int producers = kind is StrategyKind.Production or StrategyKind.MixedArmy or StrategyKind.Technology ? 2 : 1;
        int desiredSources = kind is StrategyKind.Growth or StrategyKind.MixedArmy ? 2 : 1;
        if (kind == StrategyKind.Growth && observation.ActiveSources >= 2 && observation.Economy.Metrics.IncomePerSecond < 16 &&
            observation.Economy.Metrics.BlockedTankerFraction < 0.25)
            desiredSources = 3;
        int usefulSources = observation.Sources.Count(source => source.Allowed || source.Own && source.Oil > 0);
        int maximumSources = Math.Min(desiredSources, usefulSources);
        if (!CanRequest(definitions.Resolve(BuildOrderRoles.OilExtractor), observation, definitions) ||
            !CanRequest(definitions.Resolve(BuildOrderRoles.PowerStation), observation, definitions))
        {
            maximumSources = 0;
        }
        int fleet = kind == StrategyKind.Growth ? 3 : 2;
        if (kind == StrategyKind.Growth && observation.Economy.Metrics.BlockedTankerFraction >= 0.25)
            fleet = 2;
        int economicLevel = kind == StrategyKind.Bootstrap ? 0 : Math.Min(1, observation.MaximumTechnologyLevel);
        double income = kind switch
        {
            StrategyKind.Bootstrap => 8,
            StrategyKind.Growth => 16,
            StrategyKind.Production or StrategyKind.MixedArmy or StrategyKind.Technology => 20,
            _ => 12,
        };
        var goals = new List<EconomyGoal>();
        var priority = emergency ? EconomyGoalPriority.Urgent : EconomyGoalPriority.Normal;
        int? deadline = emergency ? observation.Economy.Tick + 90 * definitions.TicksPerSecond : null;

        AddBuilding(BuildOrderRoles.Headquarters, 1, priority);
        if (usefulSources > 0)
        {
            AddBuilding(BuildOrderRoles.OilExtractor, 1, priority);
            AddBuilding(BuildOrderRoles.PowerStation, 1, priority);
        }
        AddBuilding(BuildOrderRoles.InfantryFactory, producers, EconomyGoalPriority.Normal);
        if (kind == StrategyKind.Recovery)
        {
            foreach (int id in observation.MissingEstablishedBuildings)
            {
                var product = definitions.Products[id];
                if (!product.IsExtractor || usefulSources > 0)
                {
                    AddBuildingProduct(product, 1, EconomyGoalPriority.Urgent);
                }
            }
        }

        int primaryTarget = kind == StrategyKind.Bootstrap ? 12 : kind == StrategyKind.MixedArmy ? Math.Max(12, basicTarget * 2 / 3) : basicTarget;
        if (kind == StrategyKind.Replacement)
        {
            primaryTarget = Math.Clamp(Math.Max(primaryTarget + Math.Min(20, observation.RecentUnitLosses),
                (int)Math.Ceiling(observation.NearbyThreatStrength * 2)), 12, 120);
        }
        AddUnit(BuildOrderRoles.InfantryType1, primaryTarget, kind == StrategyKind.Replacement ? EconomyGoalPriority.Urgent : EconomyGoalPriority.Normal);
        if (kind == StrategyKind.MixedArmy)
        {
            AddUnit(BuildOrderRoles.InfantryType2, Math.Max(8, basicTarget / 4), EconomyGoalPriority.Normal);
            AddUnit(BuildOrderRoles.VehicleType1, Math.Max(4, basicTarget / 8), EconomyGoalPriority.Normal);
        }
        // Prototype reinforcement uses supported mobile ground roles; tower tactics are deferred.
        if (kind == StrategyKind.Technology)
        {
            var product = definitions.Resolve(BuildOrderRoles.InfantryFactory)!;
            var factory = HighestBuilding(observation, product.Id);
            if (factory is not null)
            {
                int level = Math.Min(factory.Level + 1, observation.MaximumTechnologyLevel);
                goals.Add(new EconomyUpgradeGoal(GoalId(product.Id, 2, factory.Id), factory.Id, level));
            }
        }

        // Reserves protect a small future emergency buffer, never money needed to bootstrap or recover.
        long uncommitted = Math.Max(0, observation.Economy.Resources - observation.OutstandingCosts);
        long reserve = !emergency && kind != StrategyKind.Bootstrap && observation.HasIncomeChain(definitions) &&
            observation.Economy.Metrics.IncomePerSecond >= income / 2 && uncommitted >= 1000
            ? Math.Min(100, uncommitted / 10) : 0;
        var capacity = new EconomyCapacityTargets(maximumSources, maximumSources == 0 ? 0 : fleet,
            economicLevel, producers, maximumSources == 0 ? 0 : income);
        return new(kind, new(goals, capacity), reserve,
            observation.Sources.Where(source => source.Allowed).Select(source => source.EntityId), emergency, reason);

        /// <summary>Requests a legal building total, merging prerequisites and recovery requests.</summary>
        void AddBuilding(string role, int count, EconomyGoalPriority urgency)
        {
            if (definitions.Resolve(role) is { IsBuilding: true } product && CanRequest(product, observation, definitions))
            {
                AddBuildingProduct(product, count, urgency);
            }
        }

        /// <summary>Merges duplicate building requests without changing their stable goal identity.</summary>
        void AddBuildingProduct(EconomyProduct product, int count, EconomyGoalPriority urgency)
        {
            if (!CanRequest(product, observation, definitions))
            {
                return;
            }
            int covered = observation.ExpectedBuildings.GetValueOrDefault(product.Id);
            if (count > covered && !CanRequest(product, observation, definitions, requireNew: true))
            {
                count = covered;
            }
            if (count <= 0)
            {
                return;
            }
            int index = goals.FindIndex(goal => goal is EconomyBuildingGoal building && building.ProductId == product.Id);
            var existing = index >= 0 ? (EconomyBuildingGoal)goals[index] : null;
            var goal = new EconomyBuildingGoal(GoalId(product.Id, 1), product.Id,
                Math.Min(product.MaximumCount, Math.Max(count, existing?.Count ?? 0)),
                existing?.Priority == EconomyGoalPriority.Urgent ? existing.Priority : urgency,
                urgency == EconomyGoalPriority.Urgent ? deadline : existing?.DeadlineTick);
            if (index >= 0)
            {
                goals[index] = goal;
            }
            else
            {
                goals.Add(goal);
            }
        }

        /// <summary>Adds a supported combat role whose prerequisite technology fits the match limit.</summary>
        void AddUnit(string role, int count, EconomyGoalPriority urgency)
        {
            if (definitions.Resolve(role) is { IsBuilding: false, IsTanker: false, DeploymentTarget: 0 } product &&
                CanRequest(product, observation, definitions))
            {
                goals.Add(new EconomyUnitGoal(GoalId(product.Id, 0), product.Id, Math.Min(count, 120), urgency,
                    urgency == EconomyGoalPriority.Urgent ? deadline : null));
            }
        }
    }

    /// <summary>Checks reachable catalog prerequisites, including deployment vehicles and the producer's technology.</summary>
    internal static bool CanRequest(EconomyProduct? product, StrategyObservation observation, EconomyDefinitions definitions, bool requireNew = false)
    {
        return Reachable(product, [], requireNew);

        /// <summary>Follows prerequisite paths without accepting cycles that lack existing production capability.</summary>
        bool Reachable(EconomyProduct? candidate, HashSet<int> path, bool newBuilding = false)
        {
            if (candidate is null || candidate.RequiredLevel > observation.MaximumTechnologyLevel ||
                candidate.RequiredWeaponsLevel > observation.MaximumTechnologyLevel || !path.Add(candidate.Id))
            {
                return false;
            }
            try
            {
                if (!newBuilding && candidate.IsBuilding && observation.ExpectedBuildings.GetValueOrDefault(candidate.Id) > 0 ||
                    candidate.DeploymentTarget != 0 && observation.Economy.UnitCount(candidate.Id, queued: true) > 0)
                {
                    return true;
                }
                if (candidate.IsBuilding)
                {
                    var vehicles = definitions.Products.Values.Where(vehicle => vehicle.DeploymentTarget == candidate.Id).ToArray();
                    if (vehicles.Length > 0)
                    {
                        return vehicles.Any(vehicle => Reachable(vehicle, path));
                    }
                }
                var producer = definitions.Products.GetValueOrDefault(candidate.ProducerId);
                if (!Reachable(producer, path) || candidate.RequiredWeaponsDefinitionId != 0 &&
                    !Reachable(definitions.Products.GetValueOrDefault(candidate.RequiredWeaponsDefinitionId), path))
                {
                    return false;
                }
                int currentLevel = producer is null ? 0 : HighestBuilding(observation, producer.Id)?.Level ?? 0;
                bool needsUpgrade = currentLevel < candidate.RequiredLevel || candidate.RequiredWeaponsLevel > 0;
                return !needsUpgrade || producer is { Upgradeable: true } &&
                    Reachable(definitions.Resolve(BuildOrderRoles.ResearchBuilding), path);
            }
            finally
            {
                path.Remove(candidate.Id);
            }
        }
    }

    /// <summary>Selects a deterministic observed building instance for technology requests.</summary>
    private static EconomyBuilding? HighestBuilding(StrategyObservation observation, int productId) =>
        observation.Economy.Buildings.Where(building => building.DefinitionId == productId)
            .OrderByDescending(building => building.Level).ThenBy(building => building.Id).FirstOrDefault();

    /// <summary>Keeps identities stable across strategy and amount changes; upgrades bind to a particular instance.</summary>
    internal static Guid GoalId(int productId, short kind, int instance = 0) =>
        new(productId, kind, 0, (byte)(instance >> 24), (byte)(instance >> 16), (byte)(instance >> 8), (byte)instance, 0, 0, 0, 3);
}
