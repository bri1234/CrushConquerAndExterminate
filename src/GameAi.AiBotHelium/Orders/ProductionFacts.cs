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

using GameAi.AiBotHelium.Knowledge;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Enums;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;

namespace GameAi.AiBotHelium.Orders;

/// <summary>Captures the information used for choosing units and requesting transport.</summary>
internal sealed record ProductionFacts
{
    /// <summary>Gets the enemy totals with damage and hit points each scaled to 1 to 257.</summary>
    public required CombatProfile EnemyForces
    {
        get;
        init;
    }

    /// <summary>Gets the number of armed enemy objects.</summary>
    public int EnemyCombatantCount
    {
        get;
        init;
    }

    /// <summary>Gets the number of enemy anti-air towers and anti-air modular vehicles.</summary>
    public int EnemyAntiAirCount
    {
        get;
        init;
    }

    /// <summary>Gets the number of enemy aircraft.</summary>
    public int EnemyAircraftCount
    {
        get;
        init;
    }

    /// <summary>Gets whether an enemy owns at least one structure that is not a fence.</summary>
    public bool HasEnemyBuildings
    {
        get;
        init;
    }

    /// <summary>Gets the movement bits with which enemy buildings can be reached from home.</summary>
    public int EnemyReachMask
    {
        get;
        init;
    }

    /// <summary>Gets the units of Helium's faction whose producer stands with the required level.</summary>
    public required IReadOnlySet<int> UnlockedDefinitionIds
    {
        get;
        init;
    }

    /// <summary>Gets legal chassis and weapon combinations without support modules.</summary>
    public IReadOnlyList<PrototypeConfiguration> PrototypeCandidates
    {
        get;
        init;
    } = [];

    /// <summary>Gets the number of own modular vehicles carrying the faction's anti-air module.</summary>
    public int OwnAntiAirVehicleCount
    {
        get;
        init;
    }

    /// <summary>Gets the number of own vehicle factories.</summary>
    public int VehicleFactoryCount
    {
        get;
        init;
    }

    /// <summary>Gets the number of own barracks.</summary>
    public int BarracksCount
    {
        get;
        init;
    }

    /// <summary>Gets the number of own transporters.</summary>
    public int TransporterCount
    {
        get;
        init;
    }

    /// <summary>Gets the number of own armed infantry.</summary>
    public int OwnInfantryCount
    {
        get;
        init;
    }

    /// <summary>Gets the number of own combat vehicles, including neutral modular designs and excluding aircraft.</summary>
    public int OwnVehicleCount
    {
        get;
        init;
    }

    /// <summary>Gets the number of own armed aircraft.</summary>
    public int OwnAircraftCount
    {
        get;
        init;
    }

    /// <summary>Gets the number of own anti-air infantry.</summary>
    public int OwnAntiAirInfantryCount
    {
        get;
        init;
    }

    /// <summary>Gets whether an own building, an extractor or one of its tankers, or the reserve was hit recently.</summary>
    public bool IsHomeThreatened
    {
        get;
        init;
    }

    /// <summary>Gets the income value of the decision.</summary>
    public int IncomeValue
    {
        get;
        init;
    }

    /// <summary>Gets the resources Helium owns.</summary>
    public int Resources
    {
        get;
        init;
    }

    /// <summary>Gathers the facts of one decision.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="home">The threat at home of the decision.</param>
    /// <param name="incomeValue">The income value of the decision.</param>
    /// <param name="isHomeThreatened">Whether an own building, an extractor or one of its tankers, or the reserve was hit recently.</param>
    /// <returns>The facts.</returns>
    public static ProductionFacts Collect(AiWorldView world, Situation situation, HeliumRoles roles, HomeDefense home,
        int incomeValue, bool isHomeThreatened)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(situation);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(home);

        HashSet<int> unlocked = ProductionDefinitionCatalog.All
            .Where(product => product.Faction == world.Faction && IsUnit(product) &&
                world.Evaluate(product.DefinitionId).IsVisible)
            .Select(product => product.DefinitionId)
            .ToHashSet();

        int infantry = 0;
        int vehicles = 0;
        int aircraft = 0;
        foreach (AiMobileObservation unit in situation.OwnUnits)
        {
            if (!DefinitionTraits.CountsAsCombatUnit(unit))
            {
                continue;
            }

            switch (DefinitionTraits.GetTargetClass(unit.DefinitionId, DamageClass.Vehicle))
            {
                case DamageClass.Infantry:
                    infantry++;
                    break;
                case DamageClass.Vehicle:
                    vehicles++;
                    break;
                case DamageClass.Aircraft:
                    aircraft++;
                    break;
            }
        }

        CampBuildingSet camp = roles.Camp;
        return new ProductionFacts
        {
            EnemyForces = situation.NormalizedEnemyForces,
            EnemyCombatantCount = situation.EnemyCombatantCount,
            EnemyAntiAirCount = situation.EnemyAntiAirCount,
            EnemyAircraftCount = situation.EnemyAircraftCount,
            HasEnemyBuildings = situation.HasEnemyBuildings,
            EnemyReachMask = home.EnemyReachMask,
            UnlockedDefinitionIds = unlocked,
            VehicleFactoryCount = situation.CountOwn(camp.VehicleFactoryDefinitionId),
            BarracksCount = situation.CountOwn(camp.InfantryFactoryDefinitionId),
            TransporterCount = situation.CountOwn(roles.TransporterDefinitionId),
            OwnInfantryCount = infantry,
            OwnVehicleCount = vehicles,
            OwnAircraftCount = aircraft,
            OwnAntiAirInfantryCount = situation.CountOwn(roles.AntiAirInfantryDefinitionId),
            OwnAntiAirVehicleCount = situation.OwnUnits.Count(unit =>
                PrototypeRuntimeResolver.TryResolve(unit.DefinitionId, unit.PrototypeConfigurationWord,
                    out PrototypeConfiguration configuration, out _) &&
                configuration.WeaponIndex == roles.AntiAirPrototypeConfiguration.WeaponIndex),
            PrototypeCandidates = FindPrototypeCandidates(world, roles, unlocked),
            IsHomeThreatened = isHomeThreatened,
            IncomeValue = incomeValue,
            Resources = situation.Resources,
        };
    }

    /// <summary>Finds chassis and weapon pairs that the existing CCE configurator can save.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="roles">The role definitions of the player's faction.</param>
    /// <param name="unlocked">The unlocked unit and chassis definitions.</param>
    /// <returns>The legal combinations in chassis and module order.</returns>
    private static IReadOnlyList<PrototypeConfiguration> FindPrototypeCandidates(AiWorldView world,
        HeliumRoles roles, IReadOnlySet<int> unlocked)
    {
        AiStructureObservation[] factories = world.OwnStructureObservations
            .Where(structure => structure.DefinitionId == roles.Camp.VehicleFactoryDefinitionId &&
                structure.State == StructureState.Operational)
            .ToArray();
        int weaponsLevel = WeaponsBuildingLevel.Get(world.OwnStructureObservations, world.PlayerId);
        IReadOnlyList<int> weapons = PrototypeUnlockService.GetWeaponModules(weaponsLevel, world.Faction);
        var candidates = new List<PrototypeConfiguration>();
        foreach (int definitionId in unlocked.Order())
        {
            if (!PrototypeChassisResolver.IsChassisDefinition(definitionId))
            {
                continue;
            }

            foreach (int weapon in weapons.Order())
            {
                var configuration = new PrototypeConfiguration(PrototypeChassisResolver.GetChassisSize(definitionId), weapon);
                if (configuration.IsWithinLoadCapacity &&
                    factories.Any(factory => world.CanSavePrototypeDesign(factory.Id, 0, configuration)))
                {
                    candidates.Add(configuration);
                }
            }
        }

        return candidates;
    }

    /// <summary>Gets whether a product is a mobile unit, including a modular chassis.</summary>
    /// <param name="product">The product.</param>
    /// <returns>Whether the product is infantry, a vehicle, an aircraft, or a prototype chassis.</returns>
    public static bool IsUnit(ProductionDefinition product) =>
        product.Kind is ProductionProductKind.Infantry or ProductionProductKind.Vehicle or ProductionProductKind.Aircraft or
            ProductionProductKind.Prototype;
}
