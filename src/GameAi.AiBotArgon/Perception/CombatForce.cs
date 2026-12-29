/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Production;

namespace GameAi.AiBotArgon.Perception;

/// <summary>The strengths of the two sides of a fight, each rated against the other.</summary>
/// <param name="Own">The own side's strength.</param>
/// <param name="Enemy">The enemy side's strength.</param>
internal readonly record struct BattleBalance(int Own, int Enemy);

/// <summary>The armed fighters of one side of a fight, grouped by what decides how they fight.</summary>
/// <remarks>
/// <para>
/// <see cref="Compare"/> rates every group of one side against every group of the other: its damage rate
/// (<see cref="CombatPower.FiringRate"/>) against the target's damage class after the target's armor, weighted by the
/// target's share of the other side's hit points, because a side spreads its fire over everything it has to destroy.
/// A side's strength is the square root of that damage rate times its hit points, Lanchester's square law for mixed
/// forces. Two identical groups compare by their numbers, as with <see cref="CombatPower"/>.
/// </para>
/// <para>
/// A structure does not reach a unit whose weapon range is at least its own: the unit fires at the structure's
/// footprint from beyond the structure's reach, as the bunker rewards of B7 fired at the long-range towers from 344 to
/// 368 px while the towers reached 320 px. Aircraft that the other side has no weapon against take no part in the
/// fight: a ground squad cannot fight them, and it does not let them hold it back, as before B8.
/// </para>
/// <para>
/// An area weapon damages every target within its radius fully, so against a group it counts once for each target
/// one impact reaches (<see cref="ImpactTargets"/>).
/// </para>
/// </remarks>
internal sealed class CombatForce
{
    /// <summary>The neighbours per tile of an infantry unit in a squad or an army at a fight.</summary>
    /// <remarks>Measured in B8 at the contacts of the Extreme matrix against Helium: 1.6 infantry per tile.</remarks>
    private const double InfantryNeighboursPerTile = 0.7;

    /// <summary>The neighbours per tile of a vehicle or an aircraft at a fight, measured as the infantry's.</summary>
    private const double OtherNeighboursPerTile = 0.39;

    /// <summary>The pixels an area weapon reaches beyond its radius into a target of each size class.</summary>
    /// <remarks>The engine's deduction for a target's own extent (<see cref="SplashDamage"/>).</remarks>
    private static readonly int[] TargetExtentBySizeClass = [1, 16, 32, 48];

    /// <summary>The most targets one impact of an area weapon damages in a group of infantry.</summary>
    /// <remarks>
    /// Measured on 2026-11-18 in the benchmark matrix against Helium Extreme: per attacker and recording interval with
    /// at least two targets, the hits on all targets per hit on the most-hit one were 2.4 to 3.1 against infantry and
    /// 1.7 to 2.4 against vehicles and structures, for blast radii from 16 to 96 px alike. These are upper bounds,
    /// because an attacker that changes its target in an interval fired more shots than its most-hit target took.
    /// The density alone counted 21 infantry for the Radiator's 96 px, which made it the army's best choice although
    /// it traded only 0.70 of its value, and 2 to 6 vehicles for the common radii of 16 to 32 px.
    /// </remarks>
    private const double MaximumInfantryImpactTargets = 2.5;

    /// <summary>The most targets one impact of an area weapon damages in a group of vehicles, aircraft or structures.</summary>
    /// <remarks>Measured as <see cref="MaximumInfantryImpactTargets"/>.</remarks>
    private const double MaximumOtherImpactTargets = 1.8;

    private readonly Dictionary<(CombatDefinition Combat, int ArmorPercent, bool IsAirborne, bool IsStructure), Group>
        _groups = [];

    /// <summary>One group of equal fighters.</summary>
    /// <param name="combat">Their combat values.</param>
    /// <param name="armorPercent">Their armor.</param>
    /// <param name="isAirborne">Whether they fly.</param>
    /// <param name="isStructure">Whether they are structures.</param>
    private sealed class Group(CombatDefinition combat, int armorPercent, bool isAirborne, bool isStructure)
    {
        /// <summary>Gets their combat values.</summary>
        internal CombatDefinition Combat => combat;

        /// <summary>Gets their armor.</summary>
        internal int ArmorPercent => armorPercent;

        /// <summary>Gets whether they fly.</summary>
        internal bool IsAirborne => isAirborne;

        /// <summary>Gets whether they are structures.</summary>
        internal bool IsStructure => isStructure;

        /// <summary>Gets or sets their number.</summary>
        internal int Count { get; set; }

        /// <summary>Gets or sets their hit points together.</summary>
        internal long HitPoints { get; set; }
    }

    /// <summary>Gets the hit points of all fighters together.</summary>
    internal long HitPoints { get; private set; }

    /// <summary>Creates the force of observed units.</summary>
    /// <param name="units">The units; unarmed ones are left out.</param>
    /// <returns>The force.</returns>
    internal static CombatForce Of(IEnumerable<AiMobileObservation> units)
    {
        var force = new CombatForce();
        foreach (AiMobileObservation unit in units)
        {
            force.Add(unit);
        }

        return force;
    }

    /// <summary>Adds an observed unit, when it is armed.</summary>
    /// <param name="unit">The unit.</param>
    internal void Add(AiMobileObservation unit)
    {
        if (CombatLoadoutResolver.TryResolve(unit.DefinitionId, unit.PrototypeConfigurationWord,
                out CombatDefinition? combat))
        {
            Add(combat, unit.HitPoints, unit.ArmorPercent, unit.IsAirborne, isStructure: false);
        }
    }

    /// <summary>Adds a remembered unit with the hit points it had when last seen, when it is armed.</summary>
    /// <param name="unit">The unit.</param>
    internal void Add(RememberedUnit unit)
    {
        if (CombatLoadoutResolver.TryResolve(unit.DefinitionId, unit.PrototypeConfigurationWord,
                out CombatDefinition? combat))
        {
            Add(combat, unit.HitPoints, unit.ArmorPercent, unit.IsAirborne, isStructure: false);
        }
    }

    /// <summary>Adds a remembered structure with the hit points it had when last seen, when it is armed.</summary>
    /// <param name="structure">The structure.</param>
    internal void Add(RememberedStructure structure)
    {
        if (CombatDefinitionCatalog.TryGet(structure.DefinitionId, out CombatDefinition? combat))
        {
            Add(combat, structure.HitPoints, AiCombatBalance.Current.GetArmorPercent(combat.DefinitionId),
                isAirborne: false, isStructure: true);
        }
    }

    /// <summary>Rates two forces against each other.</summary>
    /// <param name="own">The own force.</param>
    /// <param name="enemy">The enemy force.</param>
    /// <returns>
    /// Both strengths. Against an empty enemy the own force is rated against unarmored vehicles, so that an army
    /// without a known enemy keeps a strength; an empty force has none.
    /// </returns>
    internal static BattleBalance Compare(CombatForce own, CombatForce enemy)
    {
        Group[] ownPart = [.. own.TakingPart(enemy)];
        Group[] enemyPart = [.. enemy.TakingPart(own)];
        if (ownPart.Length == 0 || enemyPart.Length == 0)
        {
            return new BattleBalance(AloneStrength(ownPart), AloneStrength(enemyPart));
        }

        return new BattleBalance(Strength(DamageAgainst(ownPart, enemyPart), HitPointsOf(ownPart)),
            Strength(DamageAgainst(enemyPart, ownPart), HitPointsOf(enemyPart)));
    }

    /// <summary>Rates two forces against each other, the side with the shorter reach closing in under fire first.</summary>
    /// <param name="own">The own force.</param>
    /// <param name="enemy">The enemy force.</param>
    /// <returns>Both strengths, as <see cref="Compare"/> returns them.</returns>
    /// <remarks>
    /// <see cref="Compare"/> lets both sides fire from the start, so a flamethrower that reaches two tiles counted as
    /// much as a tank that reaches seven. Here the side whose fighters reach less on average first closes the
    /// difference at its speed while the other side fires at it, and the hit points it loses meanwhile no longer
    /// fight. A side of structures does not move and closes nothing. Only the unit choice rates this way: the estimates
    /// of attacks and retreats were calibrated with <see cref="Compare"/>.
    /// </remarks>
    internal static BattleBalance CompareWithApproach(CombatForce own, CombatForce enemy)
    {
        Group[] ownPart = [.. own.TakingPart(enemy)];
        Group[] enemyPart = [.. enemy.TakingPart(own)];
        if (ownPart.Length == 0 || enemyPart.Length == 0)
        {
            return new BattleBalance(AloneStrength(ownPart), AloneStrength(enemyPart));
        }

        double ownDamage = DamageAgainst(ownPart, enemyPart);
        double enemyDamage = DamageAgainst(enemyPart, ownPart);
        long ownHitPoints = HitPointsOf(ownPart);
        long enemyHitPoints = HitPointsOf(enemyPart);
        double gap = Reach(ownPart) - Reach(enemyPart);
        if (gap < 0)
        {
            ownHitPoints = RemainingAfterApproach(ownHitPoints, enemyDamage, -gap, Speed(ownPart));
        }
        else if (gap > 0)
        {
            enemyHitPoints = RemainingAfterApproach(enemyHitPoints, ownDamage, gap, Speed(enemyPart));
        }

        return new BattleBalance(Strength(ownDamage, ownHitPoints), Strength(enemyDamage, enemyHitPoints));
    }

    /// <summary>Gets the weapon reach of groups in pixels, averaged by their hit points.</summary>
    private static double Reach(IReadOnlyList<Group> groups) =>
        groups.Sum(group => (double)group.Combat.MaximumRangeInPixels * group.HitPoints) /
        Math.Max(1, HitPointsOf(groups));

    /// <summary>Gets the speed of groups in pixels per second, averaged by their hit points; structures stand still.</summary>
    private static double Speed(IReadOnlyList<Group> groups) =>
        groups.Sum(group => !group.IsStructure &&
                UnitDefinitionCatalog.TryGet(group.Combat.DefinitionId, out UnitDefinition? unit)
                ? unit.MovementSpeed * 30.0 / 32 * group.HitPoints
                : 0) /
        Math.Max(1, HitPointsOf(groups));

    /// <summary>Gets the hit points a side keeps after closing a distance under the other side's fire.</summary>
    /// <param name="hitPoints">The side's hit points.</param>
    /// <param name="damage">The other side's damage per ten seconds against it.</param>
    /// <param name="distance">The distance to close in pixels.</param>
    /// <param name="speed">The side's speed in pixels per second; a side that does not move closes nothing.</param>
    private static long RemainingAfterApproach(long hitPoints, double damage, double distance, double speed) =>
        speed <= 0 ? hitPoints : Math.Max(1, hitPoints - (long)(damage / 10 * distance / speed));

    /// <summary>Adds a fighter to its group, when it is armed.</summary>
    /// <param name="combat">Its combat values.</param>
    /// <param name="hitPoints">Its hit points.</param>
    /// <param name="armorPercent">Its armor.</param>
    /// <param name="isAirborne">Whether it flies.</param>
    /// <param name="isStructure">Whether it is a structure.</param>
    internal void Add(CombatDefinition combat, int hitPoints, int armorPercent, bool isAirborne, bool isStructure)
    {
        if (!combat.IsArmed || !combat.HasUsableRange)
        {
            return;
        }

        var key = (combat, armorPercent, isAirborne, isStructure);
        if (!_groups.TryGetValue(key, out Group? group))
        {
            group = new Group(combat, armorPercent, isAirborne, isStructure);
            _groups.Add(key, group);
        }

        group.Count++;
        group.HitPoints += Math.Max(1, hitPoints);
        HitPoints += Math.Max(1, hitPoints);
    }

    /// <summary>Gets the groups that take part in a fight against another force.</summary>
    private IEnumerable<Group> TakingPart(CombatForce other)
    {
        bool isReachedInTheAir = other._groups.Values.Any(group => CombatPower.CanDamageAir(group.Combat));
        return _groups.Values.Where(group => !group.IsAirborne || isReachedInTheAir);
    }

    /// <summary>Gets the strength of groups against unarmored vehicles.</summary>
    private static int AloneStrength(IReadOnlyList<Group> groups)
    {
        long damage = groups.Sum(group =>
            (long)group.Count * CombatPower.FiringRate(group.Combat, DamageClass.Vehicle, isAirborneTarget: false));
        return Strength(damage, HitPointsOf(groups));
    }

    /// <summary>Gets the hit points of groups together.</summary>
    private static long HitPointsOf(IReadOnlyList<Group> groups) => groups.Sum(group => group.HitPoints);

    /// <summary>Gets the damage per ten seconds of shooters against targets, spread by the targets' hit points.</summary>
    private static double DamageAgainst(IReadOnlyList<Group> shooters, IReadOnlyList<Group> targets)
    {
        long targetHitPoints = HitPointsOf(targets);
        int targetCount = targets.Sum(group => group.Count);
        double damage = 0;
        foreach (Group shooter in shooters)
        {
            foreach (Group target in targets)
            {
                damage += shooter.Count * Rate(shooter, target, targetCount) * target.HitPoints / targetHitPoints;
            }
        }

        return damage;
    }

    /// <summary>Gets one shooter's damage rate against a target of a group after the target's armor.</summary>
    private static double Rate(Group shooter, Group target, int targetCount)
    {
        if (shooter.IsStructure && target.Combat.MaximumRangeInPixels >= shooter.Combat.MaximumRangeInPixels)
        {
            return 0;
        }

        int rate = CombatPower.FiringRate(shooter.Combat, target.Combat.TargetClass, target.IsAirborne);
        (int area, int radius) = CombatPower.AreaFiringRate(shooter.Combat, target.Combat.TargetClass, target.IsAirborne);
        double damage = rate + area * (ImpactTargets(radius, target, targetCount) - 1);
        return damage * (100 - Math.Clamp(target.ArmorPercent, 0, 100)) / 100;
    }

    /// <summary>Gets how many targets one impact of an area weapon damages: the target and its neighbours in reach.</summary>
    /// <param name="radius">The weapon's area radius in pixels.</param>
    /// <param name="target">The group of the target.</param>
    /// <param name="targetCount">The number of fighters on the target's side, the most one impact can reach.</param>
    /// <remarks>
    /// The neighbours grow with the blast area up to the measured maximum; the fights showed no more targets for a
    /// larger radius.
    /// </remarks>
    private static double ImpactTargets(int radius, Group target, int targetCount)
    {
        if (radius <= 0)
        {
            return 1;
        }

        bool isInfantry = target.Combat.TargetClass == DamageClass.Infantry;
        double reach = radius + TargetExtentBySizeClass[Math.Clamp(target.Combat.SizeClass, 0, 3)];
        double neighbours = isInfantry ? InfantryNeighboursPerTile : OtherNeighboursPerTile;
        double tile = CombatDefinition.PixelsPerTile;
        double targets = 1 + neighbours * Math.PI * reach * reach / (tile * tile);
        return Math.Min(targetCount,
            Math.Min(targets, isInfantry ? MaximumInfantryImpactTargets : MaximumOtherImpactTargets));
    }

    /// <summary>Gets the strength of a damage rate and hit points by the square law.</summary>
    private static int Strength(double damage, long hitPoints) =>
        (int)Math.Min(int.MaxValue, Math.Sqrt(damage * hitPoints));
}
