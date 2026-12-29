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

using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Combat;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Perception;

/// <summary>The estimated end of a fight against one strong enemy.</summary>
/// <param name="IsWon">Whether the enemy is destroyed before it destroys the fighters.</param>
/// <param name="LostValue">The price of the fighters the enemy destroys until then.</param>
internal readonly record struct DuelOutcome(bool IsWon, int LostValue);

/// <summary>Estimates a fight of own units and towers against one strong enemy unit, such as a bunker reward.</summary>
/// <remarks>
/// <para>
/// The square law of <see cref="CombatPower"/> spreads the enemy's damage over the hit points of all fighters. A bunker
/// reward instead destroys a fighter with one or two shots and fires ten of them per volley: twenty of Argon's
/// Dire Wolves, together as strong as a Guard Droid by the square law, lose most of their number before they bring it
/// down. The duel therefore follows the enemy shot by shot.
/// </para>
/// <para>
/// Every fighter starts firing once it has driven from its tile into its weapon range of the enemy, after the
/// enemy's armor. The enemy fires its shots at the pace of its firing cycle (<see cref="CombatPower.CycleTicks"/>) at
/// the fighters inside its own range, each shot at the one it destroys with the fewest shots, among those the one
/// that fires first and then the one with the most damage, so that the order of the fighters does not change the
/// outcome. It destroys a fighter once it has hit it often enough after the fighter's armor. A tower counts only when
/// the enemy stands within its range, because a reward outranges the camp's towers. The fight is lost when every
/// fighter is destroyed or the enemy still stands after <see cref="MaximumTicks"/>.
/// </para>
/// </remarks>
internal static class StrongEnemyDuel
{
    /// <summary>The longest fight that counts as won: two minutes.</summary>
    private const int MaximumTicks = 120 * GameRules.TicksPerSecond;

    /// <summary>The ticks over which <see cref="CombatPower.FiringRate"/> measures a damage rate.</summary>
    private const int RateIntervalTicks = 10 * GameRules.TicksPerSecond;

    /// <summary>One fighter of the duel.</summary>
    /// <param name="rate">Its damage against the enemy after the enemy's armor, per <see cref="RateIntervalTicks"/>.</param>
    /// <param name="firesFromTick">The tick from which it reaches the enemy with its weapon.</param>
    /// <param name="shotTick">The tick from which the enemy reaches it.</param>
    /// <param name="shotsToDestroy">The enemy's shots that destroy it.</param>
    /// <param name="value">Its price.</param>
    private sealed class Fighter(int rate, int firesFromTick, int shotTick, int shotsToDestroy, int value)
    {
        /// <summary>Gets its damage against the enemy after the enemy's armor, per <see cref="RateIntervalTicks"/>.</summary>
        internal int Rate => rate;

        /// <summary>Gets the tick from which it reaches the enemy with its weapon.</summary>
        internal int FiresFromTick => firesFromTick;

        /// <summary>Gets the tick from which the enemy reaches it.</summary>
        internal int ShotTick => shotTick;

        /// <summary>Gets its price.</summary>
        internal int Value => value;

        /// <summary>Gets or sets the enemy's shots that still destroy it.</summary>
        internal int RemainingShots { get; set; } = shotsToDestroy;
    }

    /// <summary>Estimates whether the units and towers destroy the enemy and what it costs them.</summary>
    /// <param name="enemy">The strong enemy.</param>
    /// <param name="units">The own units that would fight it.</param>
    /// <param name="towers">The own operational towers.</param>
    /// <param name="hitPointsPercent">The share of the enemy's hit points the fighters have to deal, for a margin.</param>
    /// <returns>The estimated outcome; a lost fight when the enemy has no known weapons.</returns>
    internal static DuelOutcome Estimate(AiMobileObservation enemy, IReadOnlyList<AiMobileObservation> units,
        IReadOnlyList<AiStructureObservation> towers, int hitPointsPercent = 100)
    {
        if (!CombatLoadoutResolver.TryResolve(enemy.DefinitionId, enemy.PrototypeConfigurationWord,
                out CombatDefinition? attack) || !attack.IsArmed)
        {
            return new DuelOutcome(IsWon: false, LostValue: 0);
        }

        Point enemyTile = AiGeometry.GetCell(enemy.Position);
        List<Fighter> fighters = [];
        foreach (AiMobileObservation unit in units)
        {
            if (CreateFighter(attack, enemy, enemyTile, unit) is { } fighter)
            {
                fighters.Add(fighter);
            }
        }

        foreach (AiStructureObservation tower in towers)
        {
            if (CreateFighter(attack, enemy, enemyTile, tower) is { } fighter)
            {
                fighters.Add(fighter);
            }
        }

        return Fight(attack, (int)((long)enemy.HitPoints * hitPointsPercent / 100), fighters);
    }

    /// <summary>Follows the enemy's shots until it or every fighter is destroyed.</summary>
    private static DuelOutcome Fight(CombatDefinition attack, int hitPoints, List<Fighter> fighters)
    {
        int shots = CombatPower.ShotsPerCycle(attack);
        int cycleTicks = CombatPower.CycleTicks(attack);
        long damage = 0;
        long needed = (long)hitPoints * RateIntervalTicks;
        int lostValue = 0;
        int tick = 0;
        for (int shot = 0; tick <= MaximumTicks; shot++)
        {
            int nextTick = (int)((long)(shot + 1) * cycleTicks / shots);
            foreach (Fighter fighter in fighters)
            {
                int from = Math.Max(tick, fighter.FiresFromTick);
                damage += (long)fighter.Rate * Math.Max(0, nextTick - from);
            }

            if (damage >= needed)
            {
                return new DuelOutcome(IsWon: true, lostValue);
            }

            Fighter? target = fighters
                .Where(fighter => fighter.ShotTick <= nextTick)
                .OrderBy(fighter => fighter.RemainingShots)
                .ThenBy(fighter => fighter.FiresFromTick)
                .ThenByDescending(fighter => fighter.Rate)
                .ThenBy(fighter => fighter.ShotTick)
                .FirstOrDefault();
            if (target is not null && --target.RemainingShots == 0)
            {
                fighters.Remove(target);
                lostValue += target.Value;
            }

            if (fighters.Count == 0)
            {
                return new DuelOutcome(IsWon: false, lostValue);
            }

            tick = nextTick;
        }

        return new DuelOutcome(IsWon: false, lostValue);
    }

    /// <summary>Describes an own unit as a fighter, or null when it cannot damage the enemy.</summary>
    private static Fighter? CreateFighter(CombatDefinition attack, AiMobileObservation enemy, Point enemyTile,
        AiMobileObservation unit)
    {
        if (!CombatLoadoutResolver.TryResolve(unit.DefinitionId, unit.PrototypeConfigurationWord,
                out CombatDefinition? own) ||
            !UnitDefinitionCatalog.TryGet(unit.DefinitionId, out UnitDefinition? definition))
        {
            return null;
        }

        int rate = RateAgainst(own, attack, enemy);
        if (rate == 0)
        {
            return null;
        }

        int distance = Distance(AiGeometry.GetCell(unit.Position), enemyTile);
        int speedInPixelsPerSecond = Math.Max(1, definition.MovementSpeed * 30 / 32);
        int firesFrom = ApproachTicks(distance - RangeInTiles(own), speedInPixelsPerSecond);
        int shotFrom = ApproachTicks(distance - RangeInTiles(attack), speedInPixelsPerSecond);
        int value = ProductionDefinitionCatalog.TryGet(unit.DefinitionId, out ProductionDefinition? product)
            ? product.Cost : 0;
        return new Fighter(rate, firesFrom, shotFrom,
            ShotsToDestroy(attack, own.TargetClass, unit.ArmorPercent, unit.HitPoints, unit.IsAirborne), value);
    }

    /// <summary>Describes an own tower as a fighter, or null when the enemy stands outside its range.</summary>
    private static Fighter? CreateFighter(CombatDefinition attack, AiMobileObservation enemy, Point enemyTile,
        AiStructureObservation tower)
    {
        if (!CombatDefinitionCatalog.TryGet(tower.DefinitionId, out CombatDefinition? own) ||
            Distance(AiGeometry.GetTile(tower.Position), enemyTile) > RangeInTiles(own))
        {
            return null;
        }

        int rate = RateAgainst(own, attack, enemy);
        return rate == 0
            ? null
            : new Fighter(rate, firesFromTick: 0, shotTick: 0,
                ShotsToDestroy(attack, own.TargetClass, AiCombatBalance.Current.GetArmorPercent(own.DefinitionId),
                    tower.HitPoints, isAirborne: false),
                value: 0);
    }

    /// <summary>Gets a fighter's damage rate against the enemy after the enemy's armor.</summary>
    private static int RateAgainst(CombatDefinition own, CombatDefinition attack, AiMobileObservation enemy) =>
        DamageResolver.GetEffectiveDamage(CombatPower.FiringRate(own, attack.TargetClass, enemy.IsAirborne),
            enemy.ArmorPercent);

    /// <summary>Gets how many of the enemy's shots destroy a fighter after the fighter's armor.</summary>
    private static int ShotsToDestroy(CombatDefinition attack, DamageClass targetClass, int armorPercent,
        int hitPoints, bool isAirborne)
    {
        int damage = DamageResolver.GetEffectiveDamage(
            CombatPower.ShotDamage(attack, targetClass, isAirborne), armorPercent);
        return damage == 0 ? int.MaxValue : Math.Max(1, (hitPoints + damage - 1) / damage);
    }

    /// <summary>Gets the ticks a unit needs to drive a distance, or zero when it is within reach already.</summary>
    private static int ApproachTicks(int distanceInTiles, int speedInPixelsPerSecond) =>
        distanceInTiles <= 0
            ? 0
            : distanceInTiles * CombatDefinition.PixelsPerTile * GameRules.TicksPerSecond / speedInPixelsPerSecond;

    /// <summary>Gets the weapon range of a fighter in whole tiles.</summary>
    private static int RangeInTiles(CombatDefinition combat) =>
        combat.MaximumRangeInPixels / CombatDefinition.PixelsPerTile;

    /// <summary>Gets the Chebyshev distance between two tiles.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));
}
