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
using GameCoreLib.Combat;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;

namespace GameAi.AiBotHelium.Orders;

/// <summary>Chooses combat units for factories and barracks based on enemy composition.</summary>
internal sealed class UnitChoice
{
    /// <summary>The number of rotating priorities, 0 to 2.</summary>
    public const int PriorityCount = 3;

    /// <summary>The number of factories of one kind above which the second candidate is ordered twice.</summary>
    public const int ManyFactories = 3;

    /// <summary>The number of infantry per vehicle from which the barracks pause.</summary>
    public const int InfantryPerVehiclePause = 4;

    /// <summary>The number of enemy aircraft per own anti-air infantry above which anti-air infantry is ordered.</summary>
    public const int AircraftPerAntiAirInfantry = 4;

    /// <summary>The divisor limiting anti-air modular vehicles to a quarter of the own vehicles.</summary>
    public const int AntiAirVehicleShareDivisor = 4;

    /// <summary>The divisor of the enemy combatants that anti-air must exceed to stop aircraft: a quarter.</summary>
    public const int AntiAirShareDivisor = 4;

    /// <summary>The scale of the utility.</summary>
    private const long UtilityScale = 100000;

    /// <summary>The own combat units of the previous decision.</summary>
    private HashSet<Guid> _knownUnits = [];

    /// <summary>Gets the rotating counter, advanced once for every new own combat unit.</summary>
    public int Rotation
    {
        get;
        private set;
    }

    /// <summary>Advances the rotating counter once for every own combat unit that is new since the previous decision.</summary>
    /// <param name="situation">The facts of the decision.</param>
    public void CountNewUnits(Situation situation)
    {
        ArgumentNullException.ThrowIfNull(situation);
        CountNewUnits(situation.OwnUnits.Where(DefinitionTraits.CountsAsCombatUnit).Select(unit => unit.Id));
    }

    /// <summary>Advances the rotating counter once for every combat unit that is new since the previous call.</summary>
    /// <param name="combatUnitIds">The own armed mobile units of the decision.</param>
    public void CountNewUnits(IEnumerable<Guid> combatUnitIds)
    {
        ArgumentNullException.ThrowIfNull(combatUnitIds);

        var units = new HashSet<Guid>();
        foreach (Guid unitId in combatUnitIds)
        {
            if (units.Add(unitId) && !_knownUnits.Contains(unitId))
            {
                Rotation = (Rotation + 1) % PriorityCount;
            }
        }

        _knownUnits = units;
    }

    /// <summary>Adds the unit orders of one decision.</summary>
    /// <param name="orders">The order list of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="facts">The facts of the decision.</param>
    public void AddOrders(OrderList orders, HeliumRoles roles, ProductionFacts facts)
    {
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(facts);

        var vehicles = new CandidateRanking(null);
        var infantry = new CandidateRanking(new UnitCandidate(roles.BasicInfantryDefinitionId));
        bool allowsAircraft = !AreAircraftBanned(facts);
        foreach (int definitionId in facts.UnlockedDefinitionIds.Order())
        {
            ProductionDefinition product = ProductionDefinitionCatalog.Get(definitionId);
            if (!IsCandidate(product, facts, allowsAircraft))
            {
                continue;
            }

            if (product.Kind == ProductionProductKind.Prototype)
            {
                foreach (PrototypeConfiguration configuration in facts.PrototypeCandidates
                    .Where(configuration => configuration.ChassisSize == PrototypeChassisResolver.GetChassisSize(definitionId)))
                {
                    vehicles.Offer(new UnitCandidate(definitionId, configuration),
                        GetUtility(definitionId, facts.EnemyForces, configuration));
                }

                continue;
            }

            long utility = GetUtility(definitionId, facts.EnemyForces);
            if (product.ProducerDefinitionId == roles.Camp.VehicleFactoryDefinitionId)
            {
                vehicles.Offer(new UnitCandidate(definitionId), utility);
            }
            else if (product.ProducerDefinitionId == roles.Camp.InfantryFactoryDefinitionId)
            {
                infantry.Offer(new UnitCandidate(definitionId), utility);
            }
        }

        if (facts.VehicleFactoryCount > 0)
        {
            UnitCandidate? second = vehicles.Second;
            PrototypeConfiguration antiAir = roles.AntiAirPrototypeConfiguration;
            if (facts.OwnAntiAirVehicleCount < facts.EnemyAircraftCount &&
                facts.OwnAntiAirVehicleCount * AntiAirVehicleShareDivisor <= facts.OwnVehicleCount &&
                facts.PrototypeCandidates.Contains(antiAir))
            {
                int definitionId = PrototypeChassisResolver.GetDefinitionId(antiAir,
                    ProductionDefinitionCatalog.Get(roles.Camp.VehicleFactoryDefinitionId).Faction);
                second = new UnitCandidate(definitionId, antiAir);
            }

            AddList(orders, vehicles.Best, second, facts.VehicleFactoryCount);
        }

        bool infantryReaches = (facts.EnemyReachMask & RegionGraph.InfantryEdgeMask) != 0 || facts.TransporterCount > 0;
        if (facts.BarracksCount > 0 && infantryReaches && !IsInfantryPaused(facts))
        {
            UnitCandidate? second = infantry.Second;
            if (facts.OwnAntiAirInfantryCount * AircraftPerAntiAirInfantry < facts.EnemyAircraftCount &&
                facts.UnlockedDefinitionIds.Contains(roles.AntiAirInfantryDefinitionId))
            {
                second = new UnitCandidate(roles.AntiAirInfantryDefinitionId);
            }

            AddList(orders, infantry.Best, second, facts.BarracksCount);
        }
    }

    /// <summary>Rates a unit against the combined enemy forces.</summary>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="enemyForces">The enemy totals with damage and hit points each scaled to 1 to 257.</param>
    /// <param name="configuration">The mounted weapon of a modular chassis, or null for a regular unit.</param>
    /// <returns>The utility; larger is better.</returns>
    public static long GetUtility(int definitionId, CombatProfile enemyForces, PrototypeConfiguration? configuration = null)
    {
        ArgumentNullException.ThrowIfNull(enemyForces);

        Effectiveness ability = Effectiveness.ForUnit(definitionId, configuration?.ToConfigurationWord() ?? 0);
        long coverage = 0;
        for (int index = 0; index < Effectiveness.ClassCount; index++)
        {
            coverage += (long)enemyForces.GetHitPoints((DamageClass)index) * ability[(DamageClass)index];
        }

        long need = Math.Max(enemyForces.HitPointSum, 1);
        long threat = Math.Max(enemyForces.GetDamage(DefinitionTraits.GetTargetClass(definitionId, DamageClass.Vehicle)), 1);
        long hitPoints = UnitDefinitionCatalog.Get(definitionId).MaximumHitPoints;
        ProductionDefinition product = ProductionDefinitionCatalog.Get(definitionId);
        PrototypeModule? weapon = configuration is PrototypeConfiguration design
            ? PrototypeModuleCatalog.Get(design.WeaponIndex)
            : null;
        int cost = product.Cost + (weapon?.Cost ?? 0);
        int time = product.ProductionTimeSeconds + (weapon?.ProductionTimeSeconds ?? 0);
        return coverage / need * hitPoints / threat * UtilityScale / (cost + time);
    }

    /// <summary>Determines whether to exclude aircraft based on enemy air defenses and fleet size.</summary>
    /// <param name="facts">The facts of the decision.</param>
    /// <returns>Whether no aircraft may be chosen.</returns>
    public static bool AreAircraftBanned(ProductionFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);

        return facts.EnemyCombatantCount / AntiAirShareDivisor < facts.EnemyAntiAirCount ||
            facts.OwnVehicleCount / 2 <= facts.OwnAircraftCount && facts.EnemyReachMask == RegionGraph.AllMovementMask;
    }

    /// <summary>
    /// Gets whether the barracks pause: nothing at home was hit, a vehicle factory and vehicles exist,
    /// and there are at least four infantry per vehicle.
    /// </summary>
    /// <param name="facts">The facts of the decision.</param>
    /// <returns>Whether the barracks get no orders.</returns>
    public static bool IsInfantryPaused(ProductionFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);

        return !facts.IsHomeThreatened && facts.VehicleFactoryCount > 0 && facts.OwnVehicleCount > 0 &&
            facts.OwnInfantryCount / facts.OwnVehicleCount >= InfantryPerVehiclePause;
    }

    /// <summary>Gets whether an unlocked product may be chosen in this decision.</summary>
    /// <param name="product">The unlocked product.</param>
    /// <param name="facts">The facts of the decision.</param>
    /// <param name="allowsAircraft">Whether aircraft may be chosen.</param>
    /// <returns>Whether the product is an armed unit that reaches the enemy buildings.</returns>
    private static bool IsCandidate(ProductionDefinition product, ProductionFacts facts, bool allowsAircraft)
    {
        if (!ProductionFacts.IsUnit(product) ||
            product.Kind != ProductionProductKind.Prototype && !DefinitionTraits.IsArmed(product.DefinitionId) ||
            !allowsAircraft && DefinitionTraits.IsAircraft(product.DefinitionId))
        {
            return false;
        }

        bool isInfantry = DefinitionTraits.GetTargetClass(product.DefinitionId, DamageClass.Vehicle) == DamageClass.Infantry;
        return (facts.EnemyReachMask & UnitDefinitionCatalog.Get(product.DefinitionId).MovementMask) != 0 ||
            isInfantry && facts.TransporterCount > 0;
    }

    /// <summary>Orders the best candidate twice and the second once, or twice with more than three factories.</summary>
    /// <param name="orders">The order list of the decision.</param>
    /// <param name="best">The best candidate, or null.</param>
    /// <param name="second">The second candidate, or null.</param>
    /// <param name="factoryCount">The number of factories of the list's kind.</param>
    private void AddList(OrderList orders, UnitCandidate? best, UnitCandidate? second, int factoryCount)
    {
        if (best is not null)
        {
            orders.AddUnit(Rotation, best.DefinitionId, best.Configuration);
            orders.AddUnit((Rotation + 1) % PriorityCount, best.DefinitionId, best.Configuration);
        }

        if (second is not null)
        {
            orders.AddUnit((Rotation + 2) % PriorityCount, second.DefinitionId, second.Configuration);
            if (factoryCount > ManyFactories)
            {
                orders.AddUnit(Rotation, second.DefinitionId, second.Configuration);
            }
        }
    }

    /// <summary>Tracks the two best candidates for one producer.</summary>
    /// <param name="start">The candidate both places start with at utility 0, or null for none.</param>
    private sealed class CandidateRanking(UnitCandidate? start)
    {
        private long _bestUtility;
        private long _secondUtility;

        /// <summary>Gets the best candidate, or null.</summary>
        public UnitCandidate? Best
        {
            get;
            private set;
        } = start;

        /// <summary>Gets the second candidate, or null.</summary>
        public UnitCandidate? Second
        {
            get;
            private set;
        } = start;

        /// <summary>Puts a candidate in its place; only a higher utility moves it ahead of an earlier one.</summary>
        /// <param name="candidate">The regular unit or chassis and weapon pair.</param>
        /// <param name="utility">Its utility.</param>
        public void Offer(UnitCandidate candidate, long utility)
        {
            if (utility > _bestUtility)
            {
                Second = Best;
                _secondUtility = _bestUtility;
                Best = candidate;
                _bestUtility = utility;
            }
            else if (utility > _secondUtility)
            {
                Second = candidate;
                _secondUtility = utility;
            }
        }
    }
}
