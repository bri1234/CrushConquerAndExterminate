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

using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;

namespace GameCoreLib.Combat;

/// <summary>
/// Applies the area damage of one impact to everything within its radius.
/// </summary>
public sealed class SplashDamage
{
    /// <summary>
    /// The distance in pixels subtracted from a target's offset, by size class.
    /// </summary>
    /// <remarks>
    /// The deduction stands in for the target's own extent: a large vehicle is hit as soon as
    /// its edge lies inside the blast, not only when its centre does.
    /// </remarks>
    private static readonly int[] TargetShrinkBySizeClass = [1, 16, 32, 48];

    /// <summary>The largest number of targets one impact may damage.</summary>
    private const int MaximumTargetsPerImpact = 400;

    /// <summary>The infantry definitions exempt from their own side's flame weapons.</summary>
    private static readonly int[] FlamethrowerDefinitionIds = [12, 13, 14];

    private readonly GameMap _map;
    private readonly DamageResolver _damage;
    private readonly CombatTickIndex _index;

    /// <summary>
    /// Creates an area-damage resolver for one map.
    /// </summary>
    /// <param name="map">The map holding the potential targets.</param>
    /// <param name="damage">The resolver applying the individual hits.</param>
    public SplashDamage(GameMap map, DamageResolver damage)
        : this(map, damage, new CombatTickIndex(map))
    {
    }

    /// <summary>
    /// Creates an area-damage resolver sharing one combat tick index.
    /// </summary>
    /// <param name="map">The map holding the potential targets.</param>
    /// <param name="damage">The resolver applying the individual hits.</param>
    /// <param name="index">The shared spatial index of the combat tick.</param>
    internal SplashDamage(GameMap map, DamageResolver damage, CombatTickIndex index)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(damage);
        ArgumentNullException.ThrowIfNull(index);
        _map = map;
        _damage = damage;
        _index = index;
    }

    /// <summary>
    /// Damages everything within the blast radius of one impact.
    /// </summary>
    /// <param name="projectile">The shot that detonated.</param>
    /// <param name="weapon">The weapon that fired it.</param>
    /// <returns>The number of targets that took damage.</returns>
    public int Apply(Projectile projectile, WeaponDefinition weapon) =>
        ApplyCore(projectile, weapon, source: null);

    /// <summary>
    /// Damages everything within the blast radius of one impact.
    /// </summary>
    /// <param name="projectile">The shot that detonated.</param>
    /// <param name="weapon">The weapon that fired it.</param>
    /// <param name="attacker">The entity that fired, when it is still around.</param>
    /// <returns>The number of targets that took damage.</returns>
    public int Apply(Projectile projectile, WeaponDefinition weapon, DamageableEntity? attacker)
    {
        DamageSource? source = attacker is null
            ? null
            : new DamageSource(attacker.OwnerId, attacker, DamageCause.Weapon);
        return ApplyCore(projectile, weapon, source);
    }

    /// <summary>
    /// Damages an area while retaining source ownership after the attacker disappears.
    /// </summary>
    /// <param name="projectile">The shot that detonated.</param>
    /// <param name="weapon">The weapon that fired it.</param>
    /// <param name="source">The source used for experience and statistics.</param>
    /// <returns>The number of affected targets.</returns>
    internal int ApplyWithSource(
        Projectile projectile,
        WeaponDefinition weapon,
        DamageSource? source) =>
        ApplyCore(projectile, weapon, source);

    /// <summary>
    /// Applies area damage using a normalized damage source.
    /// </summary>
    /// <param name="projectile">The shot that detonated.</param>
    /// <param name="weapon">The weapon that fired it.</param>
    /// <param name="source">The source used for experience and statistics.</param>
    /// <returns>The number of affected targets.</returns>
    private int ApplyCore(
        Projectile projectile,
        WeaponDefinition weapon,
        DamageSource? source)
    {
        ArgumentNullException.ThrowIfNull(projectile);
        ArgumentNullException.ThrowIfNull(weapon);
        if (!weapon.HasSplash)
        {
            return 0;
        }

        int radius = weapon.SplashRadiusInPixels;
        bool shooterInTunnel = _map.TryGetEntity(projectile.ShooterId, out GameEntity? shooter) &&
            shooter is DamageableEntity { IsDestroyed: false } && IsUnderground(shooter.Position);
        int hits = 0;

        foreach (DamageableEntity candidate in EnumerateCandidates(projectile.Position, radius)
            .Distinct()
            .OrderBy(entity => entity.Id)
            .ToArray())
        {
            if (hits >= MaximumTargetsPerImpact)
            {
                break;
            }

            if (!IsAffected(projectile, weapon, candidate, radius, shooterInTunnel, out int rawDamage))
            {
                continue;
            }

            hits++;
            var victim = (DamageableEntity)candidate;
            _damage.Apply(victim, rawDamage, source);
            if (weapon.Flags.HasFlag(WeaponFlags.SplashCausesPanic) && !victim.IsDestroyed)
            {
                Panic(projectile, victim);
            }
        }

        IgniteOilSources(projectile.Position, radius);
        return hits;
    }

    /// <summary>
    /// Scorches everything around a point without an attacker behind it.
    /// </summary>
    /// <param name="position">The centre of the pulse.</param>
    /// <param name="radius">The radius in pixels.</param>
    /// <param name="damage">The damage every target class takes.</param>
    /// <returns>The number of targets that took damage.</returns>
    internal int ApplyPulse(FixedVector2 position, int radius, int damage)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(radius);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(damage);
        int hits = 0;
        foreach (DamageableEntity candidate in EnumerateCandidates(position, radius)
            .Distinct()
            .OrderBy(entity => entity.Id)
            .ToArray())
        {
            if (hits >= MaximumTargetsPerImpact)
            {
                break;
            }

            if (!AttackEvaluator.IsAttackable(candidate, out CombatDefinition definition) ||
                IsUnderground(candidate.Position) ||
                !IsWithinRadius(position, candidate.Position, radius, definition.SizeClass))
            {
                continue;
            }

            // The pulse burns along the ground, so it leaves a cruising aircraft alone.
            if (candidate is Aircraft airborne &&
                CombatGeometry.ToPixels(airborne.Height) >= radius)
            {
                continue;
            }

            hits++;
            _damage.Apply(candidate, damage, source: null);
        }

        IgniteOilSources(position, radius);
        return hits;
    }

    /// <summary>
    /// Sets every oil source the blast reaches alight.
    /// </summary>
    /// <param name="impact">The centre of the blast.</param>
    /// <param name="radius">The radius in pixels.</param>
    private void IgniteOilSources(FixedVector2 impact, int radius)
    {
        int centreX = CombatGeometry.ToPixels(impact.X);
        int centreY = CombatGeometry.ToPixels(impact.Y);
        int leftTile = Math.Max(0, centreX - radius) / MapTile.WidthInPixels;
        int topTile = Math.Max(0, centreY - radius) / MapTile.HeightInPixels;
        var blastTiles = new Rectangle(
            leftTile,
            topTile,
            ((centreX + radius) / MapTile.WidthInPixels) - leftTile + 1,
            ((centreY + radius) / MapTile.HeightInPixels) - topTile + 1);
        foreach (OilPatch oilPatch in _map.Entities.OfType<OilPatch>())
        {
            if (blastTiles.Intersects(oilPatch.GetFootprintBounds()))
            {
                oilPatch.Ignite();
            }
        }
    }

    /// <summary>
    /// Determines whether one entity is inside the blast and not exempt from it.
    /// </summary>
    /// <param name="projectile">The shot that detonated.</param>
    /// <param name="weapon">The weapon that fired it.</param>
    /// <param name="candidate">The entity being tested.</param>
    /// <param name="radius">The blast radius in pixels.</param>
    /// <param name="shooterInTunnel">Whether the currently valid shooter occupies a tunnel.</param>
    /// <param name="rawDamage">Receives the class damage the entity would take.</param>
    /// <returns>Whether the entity takes damage.</returns>
    private bool IsAffected(
        Projectile projectile,
        WeaponDefinition weapon,
        GameEntity candidate,
        int radius,
        bool shooterInTunnel,
        out int rawDamage)
    {
        rawDamage = 0;
        if (!AttackEvaluator.IsAttackable(candidate, out CombatDefinition definition))
        {
            return false;
        }

        bool isAirborne = candidate is Aircraft aircraft && CombatGeometry.ToPixels(aircraft.Height) > 0;
        if (!isAirborne && weapon.Flags.HasFlag(WeaponFlags.NoFriendlySplash) &&
            candidate.OwnerId == projectile.OwnerId)
        {
            return false;
        }

        if (weapon.Flags.HasFlag(WeaponFlags.FlameWeapon) &&
            candidate.OwnerId == projectile.OwnerId &&
            candidate is MobileEntity unit &&
            Array.IndexOf(FlamethrowerDefinitionIds, unit.DefinitionId) >= 0)
        {
            return false;
        }

        if (!IsWithinRadius(projectile.Position, candidate.Position, radius, definition.SizeClass))
        {
            return false;
        }

        // Test air and ground targets separately to account for height and tunnel protection.
        int targetHeight = candidate is Aircraft airborne
            ? CombatGeometry.ToPixels(airborne.Height)
            : 0;
        // A guided rocket above its blast radius affects airborne targets only.
        bool airOnly = weapon.Kind == ProjectileKind.Homing && projectile.ImpactHeightInPixels > radius;
        if (targetHeight > 0
            ? (!airOnly && shooterInTunnel) || Math.Abs(targetHeight - projectile.ImpactHeightInPixels) >= radius
            : airOnly || (!shooterInTunnel && IsUnderground(candidate.Position)))
        {
            return false;
        }

        rawDamage = projectile.GetDamage(definition.TargetClass);
        return true;
    }

    /// <summary>Limits ground candidates to the impact-radius tile window.</summary>
    private IEnumerable<DamageableEntity> EnumerateCandidates(FixedVector2 impact, int radius)
    {
        int x = CombatGeometry.ToPixels(impact.X);
        int y = CombatGeometry.ToPixels(impact.Y);
        int left = (x - radius) >> 5;
        int right = (x + radius) >> 5;
        int top = (y - radius) >> 5;
        int bottom = (y + radius) >> 5;
        foreach (DamageableEntity candidate in _index.EnumerateGroundSplash(
            new Rectangle(left, top, right - left + 1, bottom - top + 1)))
        {
            if (candidate is not Aircraft aircraft || CombatGeometry.ToPixels(aircraft.Height) <= 0)
            {
                yield return candidate;
            }
        }
        int airTileRadius = checked((radius + MapTile.WidthInPixels - 1) / MapTile.WidthInPixels + 2);
        foreach (DamageableEntity candidate in _index.EnumerateDamageable(CombatGeometry.ToTile(impact), airTileRadius))
        {
            if (candidate is Aircraft aircraft && CombatGeometry.ToPixels(aircraft.Height) > 0)
            {
                yield return candidate;
            }
        }
    }

    /// <summary>
    /// Determines whether one target lies inside a blast radius.
    /// </summary>
    /// <param name="impact">The impact point.</param>
    /// <param name="target">The target position.</param>
    /// <param name="radius">The blast radius in pixels.</param>
    /// <param name="sizeClass">The target's size class.</param>
    /// <returns>Whether the target is inside the blast.</returns>
    public static bool IsWithinRadius(
        FixedVector2 impact,
        FixedVector2 target,
        int radius,
        int sizeClass)
    {
        if ((uint)sizeClass >= TargetShrinkBySizeClass.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeClass));
        }

        int shrink = TargetShrinkBySizeClass[sizeClass];
        long deltaX = Math.Max(
            0,
            Math.Abs(CombatGeometry.ToPixels(target.X) - CombatGeometry.ToPixels(impact.X)) - shrink);
        long deltaY = Math.Max(
            0,
            Math.Abs(CombatGeometry.ToPixels(target.Y) - CombatGeometry.ToPixels(impact.Y)) - shrink);
        return (deltaX * deltaX) + (deltaY * deltaY) <= (long)radius * radius;
    }

    /// <summary>
    /// Determines whether a position lies on a tunnel tile.
    /// </summary>
    /// <param name="position">The world position to classify.</param>
    /// <returns>Whether the tile is infantry-only underground terrain.</returns>
    private bool IsUnderground(FixedVector2 position)
    {
        Point tile = CombatGeometry.ToTile(position);
        if ((uint)tile.X >= (uint)_map.WidthInTiles || (uint)tile.Y >= (uint)_map.HeightInTiles)
        {
            return false;
        }

        return _map.Tiles[tile.X, tile.Y].Terrain == TerrainAttribute.Underground;
    }

    /// <summary>
    /// Sends one shaken survivor running away from the blast.
    /// </summary>
    /// <param name="projectile">The shot that went off.</param>
    /// <param name="victim">The entity that survived it.</param>
    /// <remarks>
    /// A handful of weapons are built to break formations rather than to kill: their blast
    /// scatters whoever lives through it, which is worth more than the damage itself.
    /// </remarks>
    private static void Panic(Projectile projectile, DamageableEntity victim)
    {
        if (victim is not MobileEntity unit || unit.Id == projectile.ShooterId)
        {
            return;
        }

        long awayX = victim.Position.X.RawValue - projectile.Position.X.RawValue;
        long awayY = victim.Position.Y.RawValue - projectile.Position.Y.RawValue;
        if (awayX == 0 && awayY == 0)
        {
            return;
        }

        const int fleeDistanceInTiles = 4;
        long length = IntegerMath.Sqrt(
            (CombatGeometry.ToWorldUnits(Fixed64.FromRaw(awayX)) *
                CombatGeometry.ToWorldUnits(Fixed64.FromRaw(awayX))) +
            (CombatGeometry.ToWorldUnits(Fixed64.FromRaw(awayY)) *
                CombatGeometry.ToWorldUnits(Fixed64.FromRaw(awayY))));
        if (length == 0)
        {
            return;
        }

        long distance = fleeDistanceInTiles * MapTile.WidthInPixels * CombatGeometry.WorldUnitsPerPixel;
        unit.ClearPendingAction();
        unit.AssignDestination(new FixedVector2(
            victim.Position.X + Fixed64.FromRaw(CombatGeometry.FromWorldUnits(
                CombatGeometry.ToWorldUnits(Fixed64.FromRaw(awayX)) * distance / length)),
            victim.Position.Y + Fixed64.FromRaw(CombatGeometry.FromWorldUnits(
                CombatGeometry.ToWorldUnits(Fixed64.FromRaw(awayY)) * distance / length))));
    }
}
