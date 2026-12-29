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

using GameAi.AiBotArgon.Perception;
using GameCoreLib.Ai;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Enums;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;

namespace GameAi.AiBotArgon.Managers.Units;

/// <summary>One kind of enemy and how strongly it is represented.</summary>
/// <param name="Combat">The enemy's combat values.</param>
/// <param name="IsAirborne">Whether the enemy flies.</param>
/// <param name="Weight">How many enemies of this kind are expected.</param>
internal readonly record struct EnemyKind(CombatDefinition Combat, bool IsAirborne, int Weight);

/// <summary>Ranks producible fighters by their strength per cost against the expected enemies.</summary>
/// <remarks>
/// <para>
/// The army rates a squad of every candidate bought with the same budget in the fight <see cref="CombatForce"/>
/// estimates (<see cref="Rank"/>). The camp defense rates one unit's strength per price (<see cref="RankPerCost"/>):
/// its demand counts defenders, one per post, so the squad rating's heavy units made the camp's minimum cost ten
/// times as much and kept the army from its turn for many minutes.
/// </para>
/// <para>
/// Units that destroy themselves when they attack are never chosen: the strength formula counts their single blast
/// as a lasting damage rate. Prototype designs compete under the same formula. Against ground units they cost far
/// too much to win, but no regular vehicle of any faction hits aircraft, so the anti-air design is what keeps the
/// vehicle factory working while the air defense is short.
/// </para>
/// </remarks>
internal static class UnitChoice
{
    /// <summary>The strength per cost, in percent of the best, from which a second producer builds as well.</summary>
    private const int SecondProducerValuePercent = 33;

    /// <summary>The resources a squad of every candidate is bought with to rate it, about two army batches.</summary>
    private const int RatingBudget = 5000;

    /// <summary>The most shots of a strong enemy a fighter counts with, so that one it cannot damage is not infinite.</summary>
    private const int MaximumShotsToDestroy = 10;

    /// <summary>Ranks the producible fighters for the army by the strength of a squad, at most one per producer.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="enemies">The expected enemies; without any the fighters are rated against vehicles.</param>
    /// <param name="needsGround">Whether ground fighters are useful when air defense is lacking.</param>
    /// <param name="fighters">The fighters the producing manager owns, used to judge the share of air defense.</param>
    /// <param name="amphibiousOnly">Whether only units that cross deep water are useful, as for a goal across water.</param>
    /// <param name="slots">The most units the producing manager may still own, which limits a squad of cheap units.</param>
    /// <returns>
    /// Producible units and designs ordered by strength per cost, at most one per kind of producer, or an empty list
    /// when no useful unit is unlocked.
    /// </returns>
    internal static IReadOnlyList<UnitCandidate> Rank(AiWorldView world, IReadOnlyList<EnemyKind> enemies,
        bool needsGround, IReadOnlyList<AiMobileObservation> fighters, bool amphibiousOnly = false,
        int slots = int.MaxValue)
    {
        CombatDefinition[] towers = [.. enemies.Select(enemy => enemy.Combat)
            .Where(combat => combat.TargetClass == DamageClass.Building &&
                CombatPower.FiringRate(combat, DamageClass.Vehicle, false) > 0)];

        return Rank(world, enemies, needsGround, fighters, amphibiousOnly,
            candidate => Value(candidate, enemies, slots, towers));
    }

    /// <summary>Ranks the producible fighters for the camp by one unit's strength per price.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="enemies">The expected enemies; without any the fighters are rated against vehicles.</param>
    /// <param name="needsGround">Whether ground fighters are useful when air defense is lacking.</param>
    /// <param name="fighters">The fighters the producing manager owns, used to judge the share of air defense.</param>
    /// <returns>
    /// Producible units and designs ordered by strength per cost, at most one per kind of producer, or an empty list
    /// when no useful unit is unlocked.
    /// </returns>
    internal static IReadOnlyList<UnitCandidate> RankPerCost(AiWorldView world, IReadOnlyList<EnemyKind> enemies,
        bool needsGround, IReadOnlyList<AiMobileObservation> fighters) =>
        Rank(world, enemies, needsGround, fighters, amphibiousOnly: false,
            candidate => ValuePerCost(candidate, enemies));

    /// <summary>Ranks the producible fighters with a rating, at most one per kind of producer.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="enemies">The expected enemies.</param>
    /// <param name="needsGround">Whether ground fighters are useful when air defense is lacking.</param>
    /// <param name="fighters">The fighters the producing manager owns, used to judge the share of air defense.</param>
    /// <param name="amphibiousOnly">Whether only units that cross deep water are useful.</param>
    /// <param name="value">The rating of a candidate; zero or less leaves it out.</param>
    /// <returns>The rated candidates, best first, or an empty list when no useful unit is unlocked.</returns>
    /// <remarks>
    /// Air defense is preferred while a smaller share of the fighters can hit aircraft than the share of aircraft
    /// among the enemies. A second producer builds when its best unit reaches a third of the strength per cost of
    /// the overall best: both factories work at the same time, and the build time rather than the resources limits
    /// the output, but a unit that barely hurts the enemy would still waste resources.
    /// </remarks>
    private static IReadOnlyList<UnitCandidate> Rank(AiWorldView world, IReadOnlyList<EnemyKind> enemies,
        bool needsGround, IReadOnlyList<AiMobileObservation> fighters, bool amphibiousOnly,
        Func<UnitCandidate, long> value)
    {
        UnitCandidate[] candidates = [.. Fighters(world.Faction)
            .Where(product => world.CanStart(product.DefinitionId) &&
                (!amphibiousOnly || UnitMovement.IsAmphibious(product.DefinitionId)))
            .Select(product => new UnitCandidate(product)),
            .. amphibiousOnly ? [] : AvailableDesigns(world)];
        bool needsAir = LacksAirDefense(enemies, fighters);
        UnitCandidate[] airDefense = needsAir ? [.. candidates.Where(CanDamageAir)] : [];
        if (needsAir && airDefense.Length == 0 && !needsGround)
        {
            return [];
        }

        IReadOnlyList<UnitCandidate> choices = airDefense.Length > 0 ? airDefense : candidates;
        (UnitCandidate Candidate, long Value)[] ranked = [.. choices
            .Select(candidate => (Candidate: candidate, Value: value(candidate)))
            .Where(rated => rated.Value > 0)
            .OrderByDescending(rated => rated.Value)
            .ThenBy(rated => rated.Candidate.ProductionTimeSeconds)];
        if (ranked.Length == 0)
        {
            return [];
        }

        long best = ranked[0].Value;
        return [.. ranked
            .Where(rated => rated.Value * 100 >= best * SecondProducerValuePercent)
            .DistinctBy(rated => rated.Candidate.ProducerDefinitionId)
            .Select(rated => rated.Candidate)];
    }

    /// <summary>Gets the armed prototype designs an own factory could save and build now.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <returns>Every fighting chassis and weapon combination, without support modules.</returns>
    private static IEnumerable<UnitCandidate> AvailableDesigns(AiWorldView world)
    {
        int weaponsLevel = WeaponsBuildingLevel.Get(world.OwnStructureObservations, world.PlayerId);
        IReadOnlyList<int> weapons = PrototypeUnlockService.GetWeaponModules(weaponsLevel, world.Faction);
        foreach (PrototypeChassisSize size in Enum.GetValues<PrototypeChassisSize>())
        {
            ProductionDefinition chassis =
                ProductionDefinitionCatalog.Get(PrototypeChassisResolver.GetDefinitionId(world.Faction, size));
            IReadOnlyList<AiStructureObservation> factories = world.FindProducers(chassis.DefinitionId);
            foreach (int weapon in weapons)
            {
                var design = new PrototypeConfiguration(size, weapon);
                if (design.IsWithinLoadCapacity &&
                    IsFighter(chassis.DefinitionId, design.ToConfigurationWord()) &&
                    factories.Any(factory => world.CanStart(chassis.DefinitionId, factory.Id) &&
                        world.CanSavePrototypeDesign(factory.Id, 0, design)))
                {
                    yield return new UnitCandidate(chassis, design);
                }
            }
        }
    }

    /// <summary>Ranks the producible fighters by the damage they bring to a strong enemy per price.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="enemies">The strong enemies to destroy, such as a bunker reward.</param>
    /// <returns>
    /// Producible units ordered by damage per cost, at most one per kind of producer, or an empty list when no
    /// unlocked unit damages the enemies.
    /// </returns>
    /// <remarks>
    /// A strong enemy destroys a fighter with one or a few shots, so a fighter's worth is its damage rate after the
    /// enemy's armor times the shots the enemy needs for it, as <see cref="StrongEnemyDuel"/> counts them. Against a
    /// Guard Droid this ranks the Remnants' Grenadier (8 per resource) far above the Machine Gunner (1.2), which the
    /// strength per cost of <see cref="Rank"/> preferred, because the reward deals a quarter of its damage to infantry.
    /// </remarks>
    internal static IReadOnlyList<ProductionDefinition> RankAgainstStrong(AiWorldView world,
        IReadOnlyList<EnemyKind> enemies)
    {
        (ProductionDefinition Product, long Value)[] ranked = [.. Fighters(world.Faction)
            .Where(product => world.CanStart(product.DefinitionId))
            .Select(product => (Product: product, Value: DuelValuePerCost(product, enemies)))
            .Where(candidate => candidate.Value > 0)
            .OrderByDescending(candidate => candidate.Value)
            .ThenBy(candidate => candidate.Product.ProductionTimeSeconds)];
        if (ranked.Length == 0)
        {
            return [];
        }

        long best = ranked[0].Value;
        return [.. ranked
            .Where(candidate => candidate.Value * 100 >= best * SecondProducerValuePercent)
            .DistinctBy(candidate => candidate.Product.ProducerDefinitionId)
            .Select(candidate => candidate.Product)];
    }

    /// <summary>Gets a candidate's damage after the enemies' armor times the shots they need for it, per price.</summary>
    /// <param name="product">The candidate.</param>
    /// <param name="enemies">The strong enemies.</param>
    /// <returns>The value per cost, scaled by 1000.</returns>
    internal static long DuelValuePerCost(ProductionDefinition product, IReadOnlyList<EnemyKind> enemies)
    {
        if (!CombatLoadoutResolver.TryResolve(product.DefinitionId, 0, out CombatDefinition? combat) ||
            !UnitDefinitionCatalog.TryGet(product.DefinitionId, out UnitDefinition? unit))
        {
            return 0;
        }

        long value = 0;
        foreach (EnemyKind enemy in enemies)
        {
            int rate = DamageResolver.GetEffectiveDamage(
                CombatPower.DamageRate(combat, enemy.Combat.TargetClass, enemy.IsAirborne),
                AiCombatBalance.Current.GetArmorPercent(enemy.Combat.DefinitionId));
            int shotDamage = DamageResolver.GetEffectiveDamage(
                CombatPower.ShotDamage(enemy.Combat, combat.TargetClass, isAirborneTarget: false),
                AiCombatBalance.Current.GetArmorPercent(combat.DefinitionId));
            int shots = shotDamage == 0
                ? MaximumShotsToDestroy
                : Math.Min(MaximumShotsToDestroy, (unit.MaximumHitPoints + shotDamage - 1) / shotDamage);
            value += (long)enemy.Weight * rate * shots;
        }

        return value * 1000 / Math.Max(1, product.Cost);
    }

    /// <summary>Gets the armed units of a faction that can fight, without self-destructing ones.</summary>
    /// <param name="faction">The faction.</param>
    /// <returns>The vehicles and infantry with a usable weapon.</returns>
    internal static IEnumerable<ProductionDefinition> Fighters(GameSpriteFaction faction) =>
        ProductionDefinitionCatalog.All.Where(product => product.Faction == faction &&
            product.Kind is (ProductionProductKind.Vehicle or ProductionProductKind.Infantry) &&
            IsFighter(product.DefinitionId, 0));

    /// <summary>Checks whether a unit carries a usable weapon that does not destroy the unit itself.</summary>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="configurationWord">The prototype configuration, or zero.</param>
    /// <returns>Whether the unit can fight.</returns>
    private static bool IsFighter(int definitionId, int configurationWord) =>
        CombatLoadoutResolver.TryResolve(definitionId, configurationWord, out CombatDefinition? combat) &&
        combat.IsArmed && combat.HasUsableRange &&
        !combat.WeaponIds.Any(weaponId => WeaponCatalog.Get(weaponId).Kind == ProjectileKind.SelfDestruct);

    /// <summary>Gets the armed enemy unit types seen during the match, weighted by the most seen at once.</summary>
    /// <param name="worldModel">The world model with the enemy unit types.</param>
    /// <returns>The enemy kinds.</returns>
    internal static EnemyKind[] SeenEnemies(WorldModel worldModel) =>
    [
        .. worldModel.EnemyUnitTypes
            .Where(type => CombatDefinitionCatalog.TryGet(type.DefinitionId, out CombatDefinition? combat) &&
                combat.IsArmed && combat.HasUsableRange)
            .Select(type => new EnemyKind(CombatDefinitionCatalog.Get(type.DefinitionId),
                type.Kind == ProductionProductKind.Aircraft, type.MaximumCountSeen)),
    ];

    /// <summary>Gets one unit's strength against the enemies per resource of its price, as the camp rates it.</summary>
    /// <param name="product">The candidate.</param>
    /// <param name="enemies">The expected enemies.</param>
    /// <returns>The strength per cost, scaled by 1000.</returns>
    internal static long ValuePerCost(ProductionDefinition product, IReadOnlyList<EnemyKind> enemies) =>
        ValuePerCost(new UnitCandidate(product), enemies);

    /// <summary>Gets one unit's strength against the enemies per resource of its price.</summary>
    /// <param name="candidate">The regular product or prototype design.</param>
    /// <param name="enemies">The expected enemies.</param>
    /// <returns>The strength per cost, scaled by 1000.</returns>
    private static long ValuePerCost(UnitCandidate candidate, IReadOnlyList<EnemyKind> enemies) =>
        (long)UnitValue(candidate, enemies) * 1000 / Math.Max(1, candidate.Cost);

    /// <summary>Estimates one unit's strength against the enemies, or against vehicles when none are known.</summary>
    /// <remarks>
    /// Against each enemy kind, the candidate's hit points and damage rate count in its favor and the
    /// enemy's damage rate against the candidate counts against it.
    /// </remarks>
    private static int UnitValue(UnitCandidate candidate, IReadOnlyList<EnemyKind> enemies)
    {
        if (!CombatLoadoutResolver.TryResolve(candidate.DefinitionId, candidate.ConfigurationWord,
                out CombatDefinition? combat) ||
            !UnitDefinitionCatalog.TryGet(candidate.DefinitionId, out UnitDefinition? unit))
        {
            return 0;
        }

        if (enemies.Count == 0)
        {
            return CombatPower.Of(combat, unit.MaximumHitPoints, againstAir: false);
        }

        long value = 0;
        foreach (EnemyKind enemy in enemies)
        {
            int rate = CombatPower.DamageRate(combat, enemy.Combat.TargetClass, enemy.IsAirborne);
            int enemyRate = Math.Max(1, CombatPower.DamageRate(enemy.Combat, combat.TargetClass, false));
            value += enemy.Weight * (long)Math.Sqrt((double)unit.MaximumHitPoints * rate * 100 / enemyRate);
        }

        return (int)Math.Min(int.MaxValue, value);
    }

    /// <summary>Checks whether fewer fighters can fight aircraft than the enemy's share of aircraft calls for.</summary>
    private static bool LacksAirDefense(IReadOnlyList<EnemyKind> enemies, IReadOnlyList<AiMobileObservation> fighters)
    {
        int air = enemies.Where(enemy => enemy.IsAirborne).Sum(enemy => enemy.Weight);
        if (air == 0)
        {
            return false;
        }

        int total = enemies.Sum(enemy => enemy.Weight);
        int airDefenders = fighters.Count(unit =>
            CombatLoadoutResolver.TryResolve(unit.DefinitionId, unit.PrototypeConfigurationWord,
                out CombatDefinition? combat) && CombatPower.CanDamageAir(combat));
        return fighters.Count == 0 || (long)airDefenders * total < (long)air * fighters.Count;
    }

    /// <summary>Checks whether a candidate carries a weapon that can damage aircraft.</summary>
    private static bool CanDamageAir(UnitCandidate candidate) =>
        CombatLoadoutResolver.TryResolve(candidate.DefinitionId, candidate.ConfigurationWord,
            out CombatDefinition? combat) &&
        CombatPower.CanDamageAir(combat);

    /// <summary>Rates a squad of a candidate bought with <see cref="RatingBudget"/> against the expected enemies.</summary>
    /// <param name="candidate">The regular product or prototype design.</param>
    /// <param name="enemies">The expected enemies; without any the squad is rated against unarmored vehicles.</param>
    /// <param name="slots">The most units the squad may have, the free places of the army.</param>
    /// <param name="towers">Known ground defenses at the army's goal.</param>
    /// <returns>The squad's strength per strength of the enemies, scaled by 1000, or zero when it hurts none of them.</returns>
    /// <remarks>
    /// The fight is the one <see cref="CombatForce"/> estimates for attacks and retreats: firing rates against each
    /// enemy's damage class after its armor, area weapons against crowds, and the square law for mixed forces. Rating
    /// every candidate with the same budget makes the value one per price. A squad of cheap units is limited by the
    /// army's free places, so near the army limit the strength per unit counts rather than the strength per price.
    /// </remarks>
    private static long Value(UnitCandidate candidate, IReadOnlyList<EnemyKind> enemies, int slots,
        IReadOnlyList<CombatDefinition> towers)
    {
        if (!CombatLoadoutResolver.TryResolve(candidate.DefinitionId, candidate.ConfigurationWord,
                out CombatDefinition? combat) ||
            !UnitDefinitionCatalog.TryGet(candidate.DefinitionId, out UnitDefinition? unit) ||
            enemies.Count > 0 && enemies.All(enemy =>
                CombatPower.DamageRate(combat, enemy.Combat.TargetClass, enemy.IsAirborne) == 0))
        {
            return 0;
        }

        int count = Math.Clamp(RatingBudget / Math.Max(1, candidate.Cost), 1, Math.Max(1, slots));
        int armor = AiCombatBalance.Current.GetArmorPercent(combat.DefinitionId);
        bool isAirborne = unit.Kind == ProductionProductKind.Aircraft;
        var own = new CombatForce();
        for (int index = 0; index < count; index++)
        {
            own.Add(combat, unit.MaximumHitPoints, armor, isAirborne, isStructure: false);
        }

        BattleBalance balance = CombatForce.CompareWithApproach(own, EnemyForce(enemies));
        long value = balance.Enemy == 0 ? balance.Own : (long)balance.Own * 1000 / balance.Enemy;
        if (towers.Count == 0 || CombatPower.FiringRate(combat, DamageClass.Building, false) == 0)
        {
            return value;
        }

        // Historical infantry counts dilute the average reach. Reward matching the actual defenses
        // at the goal separately, up to twice the ordinary rating against a fortified base.
        int covered = towers.Count(tower => combat.MaximumRangeInPixels >= tower.MaximumRangeInPixels);
        return value + value * covered / Math.Max(2, towers.Count);
    }

    /// <summary>Builds the force of the expected enemies, each kind as often as it is expected.</summary>
    private static CombatForce EnemyForce(IReadOnlyList<EnemyKind> enemies)
    {
        var force = new CombatForce();
        foreach (EnemyKind enemy in enemies)
        {
            int hitPoints = UnitDefinitionCatalog.TryGet(enemy.Combat.DefinitionId, out UnitDefinition? unit)
                ? unit.MaximumHitPoints
                : BuildingDefinitionCatalog.TryGet(enemy.Combat.DefinitionId, out BuildingDefinition? building)
                    ? building.MaximumHitPoints
                    : 1;
            bool isStructure = unit is null;
            int armor = AiCombatBalance.Current.GetArmorPercent(enemy.Combat.DefinitionId);
            for (int index = 0; index < Math.Max(1, enemy.Weight); index++)
            {
                force.Add(enemy.Combat, hitPoints, armor, enemy.IsAirborne, isStructure);
            }
        }

        return force;
    }
}
