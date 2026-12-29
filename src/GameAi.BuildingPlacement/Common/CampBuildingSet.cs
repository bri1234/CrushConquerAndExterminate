/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;

namespace GameAi.BuildingPlacement.Common;

/// <summary>Resolves the faction-specific definitions that make up a first camp.</summary>
/// <remarks>
/// The roles are derived from the game catalogs instead of fixed identifiers, so the planner
/// follows the catalogs when they change.
/// </remarks>
public sealed class CampBuildingSet
{
    /// <summary>Gets the vehicle that deploys into the headquarters.</summary>
    public int MobileHeadquartersDefinitionId
    {
        get;
    }

    /// <summary>Gets the deployed headquarters definition.</summary>
    public int HeadquartersDefinitionId
    {
        get;
    }

    /// <summary>Gets the power station that accepts oil deliveries.</summary>
    public int PowerStationDefinitionId
    {
        get;
    }

    /// <summary>Gets the oil extractor deployed onto an oil source.</summary>
    public int OilExtractorDefinitionId
    {
        get;
    }

    /// <summary>Gets the vehicle that deploys into an oil extractor.</summary>
    public int MobileOilExtractorDefinitionId { get; }

    /// <summary>Gets the tanker shuttling between extractor and power station.</summary>
    public int TankerDefinitionId
    {
        get;
    }

    /// <summary>Gets the scout vehicle for this faction.</summary>
    public int ScoutVehicleDefinitionId { get; }

    /// <summary>Gets the light assault vehicle for this faction.</summary>
    public int LightAssaultVehicleDefinitionId { get; }

    /// <summary>Gets the specialist vehicle for this faction.</summary>
    public int SpecialistVehicleDefinitionId { get; }

    /// <summary>Gets the tank-class vehicle for this faction.</summary>
    public int TankVehicleDefinitionId { get; }

    /// <summary>Gets the heavy support vehicle for this faction.</summary>
    public int HeavySupportVehicleDefinitionId { get; }

    /// <summary>Gets the heavy assault vehicle for this faction.</summary>
    public int HeavyAssaultVehicleDefinitionId { get; }

    /// <summary>Gets the highest-tier vehicle for this faction.</summary>
    public int UltimateVehicleDefinitionId { get; }

    /// <summary>Gets the faction's Technician, Tinkerer, or Repair Drone that repairs buildings.</summary>
    public int TechnicianDefinitionId
    {
        get;
    }

    /// <summary>Gets the factory that produces vehicles.</summary>
    public int VehicleFactoryDefinitionId
    {
        get;
    }

    /// <summary>Gets the building that upgrades the faction's weapons.</summary>
    public int WeaponsBuildingDefinitionId
    {
        get;
    }

    /// <summary>Gets the factory that produces infantry.</summary>
    public int InfantryFactoryDefinitionId
    {
        get;
    }

    /// <summary>Gets the building that researches upgrades.</summary>
    public int ResearchBuildingDefinitionId
    {
        get;
    }

    /// <summary>Gets the building that repairs vehicles.</summary>
    public int RepairBayDefinitionId
    {
        get;
    }

    /// <summary>Gets the faction's basic guard tower.</summary>
    public int GuardTowerDefinitionId
    {
        get;
    }

    /// <summary>Gets the faction's longer-range tower.</summary>
    public int LongRangeTowerDefinitionId
    {
        get;
    }

    /// <summary>Gets the faction's anti-air tower.</summary>
    public int AntiAirTowerDefinitionId
    {
        get;
    }

    /// <summary>Gets the faction's heavy tower.</summary>
    public int HeavyTowerDefinitionId
    {
        get;
    }

    /// <summary>Creates one resolved role set.</summary>
    /// <param name="mobileHeadquartersDefinitionId">The mobile headquarters vehicle.</param>
    /// <param name="headquartersDefinitionId">The deployed headquarters.</param>
    /// <param name="powerStationDefinitionId">The power station.</param>
    /// <param name="oilExtractorDefinitionId">The oil extractor.</param>
    /// <param name="mobileOilExtractorDefinitionId">The vehicle that deploys into an oil extractor.</param>
    /// <param name="tankerDefinitionId">The tanker.</param>
    /// <param name="standardVehicles">The seven standard vehicles in sidebar order.</param>
    /// <param name="technicianDefinitionId">The infantry unit that repairs buildings.</param>
    /// <param name="vehicleFactoryDefinitionId">The factory that produces vehicles.</param>
    /// <param name="weaponsBuildingDefinitionId">The building that upgrades weapons.</param>
    /// <param name="infantryFactoryDefinitionId">The factory that produces infantry.</param>
    /// <param name="researchBuildingDefinitionId">The building that researches upgrades.</param>
    /// <param name="repairBayDefinitionId">The building that repairs vehicles.</param>
    /// <param name="guardTowerDefinitionId">The basic guard tower.</param>
    /// <param name="longRangeTowerDefinitionId">The longer-range tower.</param>
    /// <param name="antiAirTowerDefinitionId">The anti-air tower.</param>
    /// <param name="heavyTowerDefinitionId">The heavy tower.</param>
    private CampBuildingSet(
        int mobileHeadquartersDefinitionId,
        int headquartersDefinitionId,
        int powerStationDefinitionId,
        int oilExtractorDefinitionId,
        int mobileOilExtractorDefinitionId,
        int tankerDefinitionId,
        IReadOnlyList<int> standardVehicles,
        int technicianDefinitionId,
        int vehicleFactoryDefinitionId,
        int weaponsBuildingDefinitionId,
        int infantryFactoryDefinitionId,
        int researchBuildingDefinitionId,
        int repairBayDefinitionId,
        int guardTowerDefinitionId,
        int longRangeTowerDefinitionId,
        int antiAirTowerDefinitionId,
        int heavyTowerDefinitionId)
    {
        MobileHeadquartersDefinitionId = mobileHeadquartersDefinitionId;
        HeadquartersDefinitionId = headquartersDefinitionId;
        PowerStationDefinitionId = powerStationDefinitionId;
        OilExtractorDefinitionId = oilExtractorDefinitionId;
        MobileOilExtractorDefinitionId = mobileOilExtractorDefinitionId;
        TankerDefinitionId = tankerDefinitionId;
        ScoutVehicleDefinitionId = standardVehicles[0];
        LightAssaultVehicleDefinitionId = standardVehicles[1];
        SpecialistVehicleDefinitionId = standardVehicles[2];
        TankVehicleDefinitionId = standardVehicles[3];
        HeavySupportVehicleDefinitionId = standardVehicles[4];
        HeavyAssaultVehicleDefinitionId = standardVehicles[5];
        UltimateVehicleDefinitionId = standardVehicles[6];
        TechnicianDefinitionId = technicianDefinitionId;
        VehicleFactoryDefinitionId = vehicleFactoryDefinitionId;
        WeaponsBuildingDefinitionId = weaponsBuildingDefinitionId;
        InfantryFactoryDefinitionId = infantryFactoryDefinitionId;
        ResearchBuildingDefinitionId = researchBuildingDefinitionId;
        RepairBayDefinitionId = repairBayDefinitionId;
        GuardTowerDefinitionId = guardTowerDefinitionId;
        LongRangeTowerDefinitionId = longRangeTowerDefinitionId;
        AntiAirTowerDefinitionId = antiAirTowerDefinitionId;
        HeavyTowerDefinitionId = heavyTowerDefinitionId;
    }

    /// <summary>Resolves every camp role of one playable faction from the catalogs.</summary>
    /// <param name="faction">The faction whose buildings are required.</param>
    /// <returns>The complete role set.</returns>
    public static CampBuildingSet Resolve(GameSpriteFaction faction)
    {
        ProductionDefinition[] products = ProductionDefinitionCatalog.All
            .Where(product => product.Faction == faction)
            .ToArray();
        if (products.Length == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(faction), faction, "The faction has no products.");
        }

        int[] vehicles = products
            .Where(product => product.Kind == ProductionProductKind.Vehicle)
            .Select(product => product.DefinitionId)
            .ToArray();
        int[] buildings = products
            .Where(product => product.Kind == ProductionProductKind.Building)
            .Select(product => product.DefinitionId)
            .ToArray();

        int mobileHeadquarters = ResolveOnly(
            vehicles.Where(AiDeployableVehicles.IsMobileHeadquarters),
            "mobile headquarters",
            faction);
        int mobileExtractor = ResolveOnly(
            vehicles.Where(AiDeployableVehicles.IsMobileOilExtractor),
            "mobile oil extractor",
            faction);
        int powerStation = ResolveOnly(
            buildings.Where(id => BuildingDefinitionCatalog.Get(id).AcceptsOilDeliveries),
            "power station",
            faction);
        int tanker = ResolveOnly(
            vehicles.Where(id => AiEconomy.IsTanker(id) && AiEconomy.IsTankerTarget(id, powerStation)),
            "tanker",
            faction);
        int[] standardVehicles = Enumerable.Range(19, 7)
            .Select(icon => ResolveOnly(
                products.Where(product => product.Kind == ProductionProductKind.Vehicle &&
                        product.SidebarIconIndex == icon)
                    .Select(product => product.DefinitionId),
                $"standard vehicle at sidebar icon {icon}",
                faction))
            .ToArray();
        int technician = ResolveOnly(
            products.Where(product => product.Kind == ProductionProductKind.Infantry &&
                    UnitDefinitionCatalog.Get(product.DefinitionId).CanRepair)
                .Select(product => product.DefinitionId),
            "technician",
            faction);
        int vehicleFactory = ResolveProducer(products, buildings, ProductionProductKind.Vehicle, faction);
        int weapons = ResolveOnly(
            buildings.Where(UpgradeEffectResolver.IsFactionWideWeaponsBuilding),
            "weapons building",
            faction);
        int infantryFactory = ResolveProducer(products, buildings, ProductionProductKind.Infantry, faction);
        int research = ResolveOnly(
            buildings.Where(UpgradeEffectResolver.IsResearchBuilding),
            "research building",
            faction);
        int repairBay = ResolveOnly(
            buildings.Where(id => BuildingDefinitionCatalog.Get(id).IsRepairBay),
            "repair bay",
            faction);
        int guardTower = ResolveTower(products, 1, "guard tower", faction);
        int longRangeTower = ResolveTower(products, 2, "long-range tower", faction);
        int antiAirTower = ResolveTower(products, 3, "anti-air tower", faction);
        int heavyTower = ResolveTower(products, 4, "heavy tower", faction);

        return new CampBuildingSet(
            mobileHeadquarters,
            BuildingDefinitionCatalog.GetByDeploymentVehicleId(mobileHeadquarters).Id,
            powerStation,
            BuildingDefinitionCatalog.GetByDeploymentVehicleId(mobileExtractor).Id,
            mobileExtractor,
            tanker,
            standardVehicles,
            technician,
            vehicleFactory,
            weapons,
            infantryFactory,
            research,
            repairBay,
            guardTower,
            longRangeTower,
            antiAirTower,
            heavyTower);
    }

    /// <summary>Resolves a faction tower by its technology requirement.</summary>
    /// <param name="products">The faction's products.</param>
    /// <param name="requiredUpgradeLevel">The level that unlocks the tower.</param>
    /// <param name="role">The tower role, for the error message.</param>
    /// <param name="faction">The faction, for the error message.</param>
    /// <returns>The tower definition.</returns>
    private static int ResolveTower(
        IEnumerable<ProductionDefinition> products,
        int requiredUpgradeLevel,
        string role,
        GameSpriteFaction faction) =>
        ResolveOnly(products.Where(product => product.Kind == ProductionProductKind.Tower &&
                product.RequiredUpgradeLevel == requiredUpgradeLevel)
            .Select(product => product.DefinitionId), role, faction);

    /// <summary>Resolves the unique faction building that produces one mobile product kind.</summary>
    /// <param name="products">The faction's products.</param>
    /// <param name="buildings">The faction's building definitions.</param>
    /// <param name="productKind">The produced kind.</param>
    /// <param name="faction">The faction, for the error message.</param>
    /// <returns>The producing building definition.</returns>
    private static int ResolveProducer(
        IEnumerable<ProductionDefinition> products,
        IEnumerable<int> buildings,
        ProductionProductKind productKind,
        GameSpriteFaction faction)
    {
        HashSet<int> producerIds = products
            .Where(product => product.Kind == productKind)
            .Select(product => product.ProducerDefinitionId)
            .ToHashSet();
        return ResolveOnly(buildings.Where(producerIds.Contains), $"{productKind} factory", faction);
    }

    /// <summary>Returns the only candidate or reports an incomplete or ambiguous catalog.</summary>
    /// <param name="candidates">The matching definitions.</param>
    /// <param name="role">The role name, for the error message.</param>
    /// <param name="faction">The faction, for the error message.</param>
    /// <returns>The single matching definition.</returns>
    private static int ResolveOnly(IEnumerable<int> candidates, string role, GameSpriteFaction faction)
    {
        int[] result = candidates.Distinct().Order().ToArray();
        if (result.Length != 1)
        {
            throw new InvalidOperationException(
                $"Faction {faction} must resolve exactly one {role}, but resolved {result.Length}.");
        }

        return result[0];
    }
}
