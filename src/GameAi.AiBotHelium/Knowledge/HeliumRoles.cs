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

using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;

namespace GameAi.AiBotHelium.Knowledge;

/// <summary>Maps faction-specific definitions to the roles used by Helium.</summary>
internal sealed class HeliumRoles
{
    /// <summary>The anti-air weapon group in the module catalog.</summary>
    private const int AntiAirWeaponGroup = 5;

    /// <summary>Gets the medium anti-air design for the current faction.</summary>
    public PrototypeConfiguration AntiAirPrototypeConfiguration => new(PrototypeChassisSize.Medium,
        PrototypeModuleCatalog.GetWeaponIndex(AntiAirWeaponGroup,
            ProductionDefinitionCatalog.Get(Camp.VehicleFactoryDefinitionId).Faction));

    /// <summary>Creates one resolved role set.</summary>
    /// <param name="camp">The camp buildings and economy units.</param>
    /// <param name="mobileOilExtractorDefinitionId">The vehicle that deploys into an oil extractor.</param>
    /// <param name="transporterDefinitionId">The transport aircraft.</param>
    /// <param name="fighterDefinitionId">The aircraft that can attack aircraft.</param>
    /// <param name="bomberDefinitionId">The aircraft that attacks ground targets only.</param>
    /// <param name="basicInfantryDefinitionId">The armed infantry available without upgrades.</param>
    /// <param name="antiAirInfantryDefinitionId">The infantry that can attack aircraft.</param>
    /// <param name="simplePassiveIncomeDefinitionId">The cheaper passive income building, if any.</param>
    /// <param name="advancedPassiveIncomeDefinitionId">The more expensive passive income building, if any.</param>
    private HeliumRoles(
        CampBuildingSet camp,
        int mobileOilExtractorDefinitionId,
        int transporterDefinitionId,
        int fighterDefinitionId,
        int bomberDefinitionId,
        int basicInfantryDefinitionId,
        int antiAirInfantryDefinitionId,
        int? simplePassiveIncomeDefinitionId,
        int? advancedPassiveIncomeDefinitionId)
    {
        Camp = camp;
        MobileOilExtractorDefinitionId = mobileOilExtractorDefinitionId;
        TransporterDefinitionId = transporterDefinitionId;
        FighterDefinitionId = fighterDefinitionId;
        BomberDefinitionId = bomberDefinitionId;
        BasicInfantryDefinitionId = basicInfantryDefinitionId;
        AntiAirInfantryDefinitionId = antiAirInfantryDefinitionId;
        SimplePassiveIncomeDefinitionId = simplePassiveIncomeDefinitionId;
        AdvancedPassiveIncomeDefinitionId = advancedPassiveIncomeDefinitionId;
    }

    /// <summary>Gets the camp buildings, towers and economy units.</summary>
    public CampBuildingSet Camp
    {
        get;
    }

    /// <summary>Gets the vehicle that deploys into an oil extractor.</summary>
    public int MobileOilExtractorDefinitionId
    {
        get;
    }

    /// <summary>Gets the transport aircraft.</summary>
    public int TransporterDefinitionId
    {
        get;
    }

    /// <summary>Gets the aircraft that can attack aircraft.</summary>
    public int FighterDefinitionId
    {
        get;
    }

    /// <summary>Gets the aircraft that attacks ground targets only.</summary>
    public int BomberDefinitionId
    {
        get;
    }

    /// <summary>Gets the armed infantry without upgrade requirement; its effectiveness scales the attack threshold.</summary>
    public int BasicInfantryDefinitionId
    {
        get;
    }

    /// <summary>Gets the infantry that can attack aircraft.</summary>
    public int AntiAirInfantryDefinitionId
    {
        get;
    }

    /// <summary>Gets the cheaper passive income building, or null for a faction without one.</summary>
    public int? SimplePassiveIncomeDefinitionId
    {
        get;
    }

    /// <summary>Gets the more expensive passive income building, or null for a faction without one.</summary>
    public int? AdvancedPassiveIncomeDefinitionId
    {
        get;
    }

    /// <summary>Gets whether a definition is one of the faction's passive income buildings.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <returns>Whether the building yields resources without oil.</returns>
    public bool IsPassiveIncomeBuilding(int definitionId) =>
        definitionId == SimplePassiveIncomeDefinitionId || definitionId == AdvancedPassiveIncomeDefinitionId;

    /// <summary>Resolves every role of one playable faction from the catalogs.</summary>
    /// <param name="faction">The faction whose definitions are required.</param>
    /// <returns>The complete role set.</returns>
    /// <exception cref="InvalidOperationException">A mandatory role is missing or ambiguous.</exception>
    public static HeliumRoles Resolve(GameSpriteFaction faction)
    {
        CampBuildingSet camp = CampBuildingSet.Resolve(faction);
        ProductionDefinition[] products = ProductionDefinitionCatalog.All
            .Where(product => product.Faction == faction)
            .ToArray();
        int[] vehicles = products
            .Where(product => product.Kind == ProductionProductKind.Vehicle)
            .Select(product => product.DefinitionId)
            .ToArray();
        int[] aircraft = products
            .Where(product => product.Kind == ProductionProductKind.Aircraft)
            .Select(product => product.DefinitionId)
            .ToArray();
        int[] infantry = products
            .Where(product => product.Kind == ProductionProductKind.Infantry && DefinitionTraits.IsArmed(product.DefinitionId))
            .Select(product => product.DefinitionId)
            .ToArray();
        int[] passiveIncome = products
            .Where(product => product.Kind == ProductionProductKind.Building &&
                BuildingDefinitionCatalog.Get(product.DefinitionId).IsRenewablePowerPlant)
            .OrderBy(product => product.Cost)
            .Select(product => product.DefinitionId)
            .ToArray();
        if (passiveIncome.Length > 2)
        {
            throw new InvalidOperationException($"Faction {faction} has more than two passive income buildings.");
        }

        return new HeliumRoles(
            camp,
            ResolveOnly(vehicles.Where(AiDeployableVehicles.IsMobileOilExtractor), "mobile oil extractor", faction),
            ResolveOnly(aircraft.Where(id => UnitDefinitionCatalog.Get(id).TransportCapacity > 0), "transporter", faction),
            ResolveOnly(aircraft.Where(id => DefinitionTraits.IsArmed(id) && DefinitionTraits.CanAttackAircraft(id)), "fighter", faction),
            ResolveOnly(aircraft.Where(id => DefinitionTraits.IsArmed(id) && !DefinitionTraits.CanAttackAircraft(id)), "bomber", faction),
            ResolveOnly(
                infantry.Where(id => ProductionDefinitionCatalog.Get(id).RequiredUpgradeLevel == 0),
                "basic infantry",
                faction),
            ResolveOnly(infantry.Where(DefinitionTraits.CanAttackAircraft), "anti-air infantry", faction),
            passiveIncome.Length > 0 ? passiveIncome[0] : null,
            passiveIncome.Length > 1 ? passiveIncome[1] : null);
    }

    /// <summary>Resolves the single definition of one role.</summary>
    /// <param name="candidates">The definitions that fit the role.</param>
    /// <param name="role">The role, for the error message.</param>
    /// <param name="faction">The faction, for the error message.</param>
    /// <returns>The only candidate.</returns>
    /// <exception cref="InvalidOperationException">There is not exactly one candidate.</exception>
    private static int ResolveOnly(IEnumerable<int> candidates, string role, GameSpriteFaction faction)
    {
        int[] matches = candidates.ToArray();
        return matches.Length == 1
            ? matches[0]
            : throw new InvalidOperationException(
                $"Faction {faction} needs exactly one {role}, but has {matches.Length}.");
    }
}
