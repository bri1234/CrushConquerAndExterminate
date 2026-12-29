using System.Security.Cryptography;
using System.Text.Json;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Economy;
using GameCoreLib.Navigation;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.Game;

/// <summary>Captures authoritative game data at run start, including optional saved designs.</summary>
public static class GameEconomyDefinitions
{
    /// <summary>Reads current game catalogs; no copied cost or duration tables are maintained.</summary>
    /// <param name="faction">The faction whose products and roles are captured.</param>
    /// <param name="designs">Optional saved prototype designs.</param>
    public static EconomyDefinitions Capture(GameSpriteFaction faction = GameSpriteFaction.Remnants,
        IReadOnlyDictionary<int, PrototypeConfiguration>? designs = null) =>
        Capture(faction, designs, cost => cost, seconds => seconds);

    /// <summary>Reads current game catalogs at the prices and durations one player really has.</summary>
    /// <remarks>
    /// A computer player's skill level scales its production. Plans and forecasts in catalog values would misjudge what
    /// it can afford and how long it waits. At normal production both overloads describe the same values.
    /// </remarks>
    /// <param name="world">The world view of the player.</param>
    public static EconomyDefinitions Capture(AiWorldView world) =>
        Capture(world.Faction, null, world.GetProductionCost, world.GetProductionTimeSeconds);

    /// <summary>Reads current game catalogs and converts their prices and durations.</summary>
    /// <param name="faction">The faction whose products and roles are captured.</param>
    /// <param name="designs">Optional saved prototype designs.</param>
    /// <param name="toCost">Converts a catalog price to the price paid.</param>
    /// <param name="toSeconds">Converts a catalog duration to the duration applied.</param>
    private static EconomyDefinitions Capture(GameSpriteFaction faction,
        IReadOnlyDictionary<int, PrototypeConfiguration>? designs, Func<int, int> toCost, Func<int, int> toSeconds)
    {
        if (designs?.Count > PrototypeDesignStore.SlotCount)
        {
            throw new ArgumentException("A scenario cannot require more designs per factory than the game supports.");
        }

        var products = ProductionDefinitionCatalog.All.Where(p => p.Faction == faction && p.Kind != ProductionProductKind.Prototype)
            .Select(p => Describe(p, toCost, toSeconds)).ToList();
        foreach (int id in products.Where(p => p.DeploymentTarget != 0).Select(p => p.DeploymentTarget).ToArray())
        {
            if (products.All(p => p.Id != id))
            {
                var building = BuildingDefinitionCatalog.Get(id);
                products.Add(new(id, building.Id.ToString(), 1, 1, 0, 0, true, BuildingCountLimitPolicy.GetMaximumCount(id) ?? int.MaxValue,
                    Upgradeable: UpgradeEffectResolver.IsUpgradeableBuilding(id), IsExtractor: building.RequiresOilPatch,
                    DurationTicks: building.ConstructionDurationTicks));
            }
        }

        if (designs is not null)
        {
            foreach (var pair in designs.OrderBy(p => p.Key))
            {
                var design = pair.Value;
                if (!design.IsWithinLoadCapacity || products.Any(p => p.Id == pair.Key))
                {
                    throw new ArgumentException("Invalid design or duplicate product identifier.");
                }

                var chassis = ProductionDefinitionCatalog.Get(PrototypeChassisResolver.GetDefinitionId(design, faction));
                int[] modules = [PrototypeModuleCatalog.GetChassisIndex(design.ChassisSize), .. design.GetSupportModules().Select(m => m.Index)];
                int factoryLevel = Enumerable.Range(0, UpgradeEffectResolver.MaximumUpgradeLevel + 1)
                    .First(level => modules.All(m => PrototypeUnlockService.GetChassisAndSupportModules(level).Contains(m)));
                int weaponsLevel = Enumerable.Range(0, UpgradeEffectResolver.MaximumUpgradeLevel + 1)
                    .First(level => PrototypeUnlockService.GetWeaponModules(level, faction).Contains(design.WeaponIndex));
                products.Add(Describe(chassis, toCost, toSeconds) with
                {
                    Id = pair.Key,
                    Name = PrototypeNameBuilder.Build(design),
                    Cost = toCost(design.TotalCost),
                    BaseRate = ProductionTiming.BaseRate(toCost(design.TotalCost), toSeconds(design.TotalProductionTimeSeconds)),
                    DesignWord = design.ToConfigurationWord(),
                    RequiredLevel = factoryLevel,
                    RequiredWeaponsDefinitionId = products.Single(p => p.FactionWideLevel).Id,
                    RequiredWeaponsLevel = weaponsLevel
                });
            }
        }

        var upgrades = Enumerable.Range(0, UpgradeEffectResolver.MaximumUpgradeLevel + 1)
            .Select(level => new EconomyUpgrade(toCost(UpgradeEffectResolver.GetUpgradeCost(level)),
                ProductionTiming.BaseRate(toCost(UpgradeEffectResolver.GetUpgradeCost(level)), toSeconds(UpgradeEffectResolver.GetUpgradeTimeSeconds(level))),
                UpgradeEffectResolver.GetOilConversionFactor(level))).ToArray();
        string identity = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            Products = products.OrderBy(p => p.Id),
            Upgrades = upgrades,
            GameRules.TicksPerSecond,
            ProductionTiming.StepsPerSecond,
            ProductionTiming.ResourceScale,
            AiEconomy.MaximumTankerLoad,
            TransferStepsPerSecond = TankerTiming.StepsPerSecond,
            TankerTiming.LoadingDelaySteps,
            TankerTiming.PaymentIntervalSteps,
            TankerTiming.ResourcesPerPayment,
            ProductionSystem.MaximumProductQueueCount,
        })));
        return new(products, upgrades, GameRules.TicksPerSecond, ProductionTiming.StepsPerSecond, ProductionTiming.ResourceScale,
            AiEconomy.MaximumTankerLoad, ProductionSystem.MaximumProductQueueCount, identity, new GameRulesAdapter(), Roles(faction, products));
    }

    /// <summary>Resolves the build-order roles from the faction's camp and product definitions.</summary>
    private static Dictionary<string, int> Roles(GameSpriteFaction faction, List<EconomyProduct> products)
    {
        var camp = CampBuildingSet.Resolve(faction);
        var passive = products.Where(p => p.PassiveIncome is not null)
            .OrderByDescending(p => p.PassiveIncome!.Amount).ToArray();
        if (passive.Length != 2 || passive[0].PassiveIncome!.Amount <= passive[1].PassiveIncome!.Amount)
        {
            throw new InvalidDataException($"Faction {faction} must have distinct high- and low-yield buildings.");
        }

        var towers = ProductionDefinitionCatalog.All.Where(p => p.Faction == faction && p.Kind == ProductionProductKind.Tower)
            .ToDictionary(p => p.RequiredUpgradeLevel, p => p.DefinitionId);
        if (towers.Count != 4)
        {
            throw new InvalidDataException($"Faction {faction} must have four tower levels.");
        }

        var roles = new Dictionary<string, int>
        {
            [BuildOrderRoles.Headquarters] = camp.HeadquartersDefinitionId,
            [BuildOrderRoles.PowerStation] = camp.PowerStationDefinitionId,
            [BuildOrderRoles.OilExtractor] = camp.OilExtractorDefinitionId,
            [BuildOrderRoles.VehicleFactory] = camp.VehicleFactoryDefinitionId,
            [BuildOrderRoles.InfantryFactory] = camp.InfantryFactoryDefinitionId,
            [BuildOrderRoles.WeaponsBuilding] = camp.WeaponsBuildingDefinitionId,
            [BuildOrderRoles.RepairBuilding] = products.Single(p => p.IsBuilding && BuildingDefinitionCatalog.Get(p.Id).IsRepairBay).Id,
            [BuildOrderRoles.ResearchBuilding] = camp.ResearchBuildingDefinitionId,
            [BuildOrderRoles.Tanker] = camp.TankerDefinitionId,
            [BuildOrderRoles.HighYieldBuilding] = passive[0].Id,
            [BuildOrderRoles.LowYieldBuilding] = passive[1].Id,
            [BuildOrderRoles.TowerLevel1] = towers[1],
            [BuildOrderRoles.TowerLevel2] = towers[2],
            [BuildOrderRoles.TowerLevel3] = towers[3],
            [BuildOrderRoles.TowerLevel4] = towers[4],
        };

        // Each faction uses the same sidebar icon slots for corresponding infantry, vehicles, and aircraft.
        var unitsByIcon = ProductionDefinitionCatalog.All.Where(p => p.Faction == faction &&
                p.Kind is ProductionProductKind.Infantry or ProductionProductKind.Vehicle or ProductionProductKind.Aircraft)
            .ToDictionary(p => p.SidebarIconIndex, p => p.DefinitionId);

        foreach (var (firstIcon, names) in new (int, string[])[]
        {
            (12, [BuildOrderRoles.InfantryType1, BuildOrderRoles.InfantryType2, BuildOrderRoles.InfantryType3,
                BuildOrderRoles.InfantryType4, BuildOrderRoles.InfantryType5, BuildOrderRoles.InfantryType6,
                BuildOrderRoles.InfantryType7]),
            (19, [BuildOrderRoles.VehicleType1, BuildOrderRoles.VehicleType2, BuildOrderRoles.VehicleType3,
                BuildOrderRoles.VehicleType4, BuildOrderRoles.VehicleType5, BuildOrderRoles.VehicleType6,
                BuildOrderRoles.VehicleType7]),
            (107, [BuildOrderRoles.AircraftType1, BuildOrderRoles.AircraftType2, BuildOrderRoles.AircraftType3]),
        })
        {
            for (int i = 0; i < names.Length; i++)
            {
                roles[names[i]] = unitsByIcon[firstIcon + i];
            }
        }

        if (products.FirstOrDefault(p => p.DeploymentTarget == camp.OilExtractorDefinitionId) is { } vehicle)
        {
            roles[BuildOrderRoles.ExtractorVehicle] = vehicle.Id;
        }

        return roles;
    }

    /// <summary>Translates a regular game product into an immutable model description.</summary>
    /// <param name="p">The game product.</param>
    /// <param name="toCost">Converts a catalog price to the price paid.</param>
    /// <param name="toSeconds">Converts a catalog duration to the duration applied.</param>
    private static EconomyProduct Describe(ProductionDefinition p, Func<int, int> toCost, Func<int, int> toSeconds) => new(p.DefinitionId, p.DisplayName,
        toCost(p.Cost), ProductionTiming.BaseRate(toCost(p.Cost), toSeconds(p.ProductionTimeSeconds)), p.ProducerDefinitionId, p.RequiredUpgradeLevel,
        p.RequiresPlacement, p.RequiresPlacement ? BuildingCountLimitPolicy.GetMaximumCount(p.DefinitionId) ?? int.MaxValue : int.MaxValue,
        PowerStationEconomy.GetFreeTankerDefinitionId(p.DefinitionId), UpgradeEffectResolver.IsUpgradeableBuilding(p.DefinitionId),
        UpgradeEffectResolver.IsResearchBuilding(p.DefinitionId), UpgradeEffectResolver.IsFactionWideWeaponsBuilding(p.DefinitionId),
        AiEconomy.IsTanker(p.DefinitionId), p.RequiresPlacement ? 0 :
            UnitMovementTiming.GetPixelsPerSecond(UnitDefinitionCatalog.Get(p.DefinitionId).MovementSpeed).ToSingle(), p.DefinitionId,
        PassiveIncome: GameCoreLib.Economy.PassiveResourceIncome.ForBuilding(p.DefinitionId) is { } income
            ? new EconomyIncome(income.Amount, income.IntervalTicks) : null,
        DeploymentTarget: BuildingDefinitionCatalog.TryGetByDeploymentVehicleId(p.DefinitionId, out var deployed) ? deployed.Id : 0,
        DeploymentTicks: deployed?.TransformationAnimation?.DurationTicks ?? 0,
        DurationTicks: toSeconds(p.ProductionTimeSeconds) * GameRules.TicksPerSecond);

    /// <summary>Delegates formulas to the same implementation used by the game scheduler.</summary>
    private sealed class GameRulesAdapter : IEconomyRules
    {
        /// <inheritdoc/>
        public int LoadingCompletionTick(int startTick, int oilAmount) => TankerTiming.GetLoadingCompletionTick(startTick, oilAmount);
        /// <inheritdoc/>
        public int NextPaymentTick(int tick) => TankerTiming.GetNextPaymentTick(tick);
        /// <inheritdoc/>
        public int UnloadingCompletionTick(int startTick, int resources) => TankerTiming.GetUnloadingCompletionTick(startTick, resources);
        /// <inheritdoc/>
        public int ResourcesPerPayment => TankerTiming.ResourcesPerPayment;
        /// <inheritdoc/>
        public int ExtractorDockTicks => TankerDocking.ExtractorDockTicks;
        /// <inheritdoc/>
        public int StationDockTicks => TankerDocking.StationDockTicks;
        /// <inheritdoc/>
        public int EffectiveRate(int baseRate, int sharedProducts, bool construction, int buildingSpeed) =>
            ProductionTiming.EffectiveRate(baseRate, sharedProducts, construction, buildingSpeed);
        /// <inheritdoc/>
        public (int Resources, int Remainder) ConvertOil(int amount, int factor, int remainder) =>
            GameCoreLib.Economy.OilConversion.Convert(amount, factor, remainder);
    }
}
