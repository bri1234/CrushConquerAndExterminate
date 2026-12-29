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
using GameCoreLib.Map;

namespace GameCoreLib.Combat;

/// <summary>
/// Moves shots in flight and resolves what happens where they land.
/// </summary>
public sealed class ProjectileSystem
{
    /// <summary>
    /// The number of ticks a guided shot keeps moving before it gives up.
    /// </summary>
    private const int GuidedFlightTickLimit = 22;

    private readonly GameMap _map;
    private readonly DamageResolver _damage;

    /// <summary>
    /// Creates a projectile system for one map.
    /// </summary>
    /// <param name="map">The map holding the projectiles and their targets.</param>
    /// <param name="damage">The resolver applying hits.</param>
    public ProjectileSystem(GameMap map, DamageResolver damage)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(damage);
        _map = map;
        _damage = damage;
    }

    /// <summary>
    /// Advances every shot in flight by one simulation tick.
    /// </summary>
    public void AdvanceTick() => AdvanceTick(new CombatTickIndex(_map));

    /// <summary>
    /// Advances every shot while sharing the spatial index of the current combat tick.
    /// </summary>
    /// <param name="index">The current combat tick index.</param>
    internal void AdvanceTick(CombatTickIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        foreach (Projectile projectile in _map.Entities
            .OfType<Projectile>()
            .OrderBy(projectile => projectile.Id)
            .ToArray())
        {
            WeaponDefinition weapon = WeaponCatalog.Get(projectile.WeaponId);
            if (weapon.Kind == ProjectileKind.Homing)
            {
                Steer(projectile, weapon);
                AdvanceGuided(projectile, weapon, index);
                continue;
            }

            if (!ProjectileFlightController.HasFlightPhase(weapon))
            {
                Impact(projectile, weapon, index);
                continue;
            }

            if (projectile.ElapsedTicks + 1 >= projectile.TotalFlightTicks)
            {
                projectile.AdvanceTo(projectile.TargetPosition);
                Impact(projectile, weapon, index);
                continue;
            }

            projectile.AdvanceTo(ProjectileFlightController.GetNextPosition(projectile, weapon));
        }
    }

    /// <summary>Advances one guided projectile using its continuously refreshed target.</summary>
    private void AdvanceGuided(
        Projectile projectile,
        WeaponDefinition weapon,
        CombatTickIndex index)
    {
        int remaining = CombatGeometry.DistanceInWorldUnits(
            projectile.Position,
            projectile.TargetPosition);
        bool expired = projectile.ElapsedTicks >= GuidedFlightTickLimit;
        if (weapon.FlightSpeed <= 0 || expired)
        {
            Impact(projectile, weapon, index);
            return;
        }

        if (remaining <= weapon.FlightSpeed)
        {
            projectile.AdvanceTo(projectile.TargetPosition);
            Impact(projectile, weapon, index);
            return;
        }

        projectile.AdvanceTo(CombatGeometry.MoveTowards(
            projectile.Position,
            projectile.TargetPosition,
            weapon.FlightSpeed,
            remaining));
    }

    /// <summary>
    /// Resolves one shot at the point it reached and removes it from the map.
    /// </summary>
    /// <param name="projectile">The shot that arrived.</param>
    /// <param name="weapon">The weapon that fired it.</param>
    public void Impact(Projectile projectile, WeaponDefinition weapon) =>
        Impact(projectile, weapon, new CombatTickIndex(_map));

    /// <summary>
    /// Resolves one shot using the shared spatial index of the current combat tick.
    /// </summary>
    /// <param name="projectile">The shot that arrived.</param>
    /// <param name="weapon">The weapon that fired it.</param>
    /// <param name="index">The current combat tick index.</param>
    /// <param name="muzzle">Optional origin for a short-lived instant shot tracer.</param>
    internal void Impact(
        Projectile projectile,
        WeaponDefinition weapon,
        CombatTickIndex index,
        FixedVector2? muzzle = null)
    {
        ArgumentNullException.ThrowIfNull(projectile);
        ArgumentNullException.ThrowIfNull(weapon);
        ArgumentNullException.ThrowIfNull(index);

        _map.RemoveEntity(projectile);
        AddImpactEffect(projectile, weapon, muzzle);

        DamageableEntity? shooter = _map.TryGetEntity(projectile.ShooterId, out GameEntity? shooterEntity)
            ? shooterEntity as DamageableEntity
            : null;
        var source = new DamageSource(
            projectile.OwnerId,
            shooter,
            DamageCause.Weapon,
            weapon.Flags);

        if (weapon.AlwaysDamagesArea)
        {
            new SplashDamage(_map, _damage, index).ApplyWithSource(projectile, weapon, source);
            return;
        }

        // Hitscan/direct handlers require a valid shooter even for ground shots.
        if (weapon.RollsForAccuracy && (shooter is null || shooter.IsDestroyed))
        {
            return;
        }

        if (!projectile.HasEntityTarget)
        {
            // Ground shots use the blast calculation because they have no individual target.
            if (weapon.HasSplash)
            {
                new SplashDamage(_map, _damage, index).ApplyWithSource(projectile, weapon, source);
            }

            return;
        }

        _map.TryGetEntity(projectile.TargetEntityId, out GameEntity? target);
        if (target is null || !AttackEvaluator.IsAttackable(target, out CombatDefinition definition))
        {
            return;
        }

        // The roll decides everything for the families that use one: a miss deals no damage at
        // all, not even area damage, although its effect and sound still play. A bolt has no
        // roll and simply lands.
        if (weapon.RollsForAccuracy &&
            (!CombatLoadoutResolver.TryResolve(shooter!, out CombatDefinition? shooterDefinition) ||
             projectile.NextRandomBelow(VeterancyTables.FractionScale) >= Math.Min(
                 255, shooterDefinition.Accuracy + VeterancyTables.GetAccuracyBonus(shooter!.VeteranRank))))
        {
            return;
        }

        _damage.Apply(
            (DamageableEntity)target,
            projectile.GetDamage(definition.TargetClass),
            source);
    }

    /// <summary>
    /// Re-aims a guided shot at its target's current position.
    /// </summary>
    /// <param name="projectile">The guided shot.</param>
    private void Steer(Projectile projectile, WeaponDefinition weapon)
    {
        if (!projectile.HasEntityTarget)
        {
            return;
        }

        _map.TryGetEntity(projectile.TargetEntityId, out GameEntity? target);
        if (target is not null && AttackEvaluator.IsAttackable(target, out _))
        {
            projectile.SteerTowards(
                target.Position,
                target is Aircraft aircraft ? CombatGeometry.ToPixels(aircraft.Height) : 0);
            byte angle = KkndDirectionAngle.FromVector(
                (target.Position.X - projectile.Position.X).RawValue,
                (target.Position.Y - projectile.Position.Y).RawValue,
                (byte)(projectile.Direction << 4));
            projectile.Direction = KkndDirectionAngle.ToSixteenDirection(angle);
            if (weapon.HasFlightDirectionBank)
            {
                projectile.AnimationIndex = weapon.GetFlightAnimationIndex(projectile.Direction);
            }
        }
    }

    /// <summary>
    /// Adds the visible impact effect of one shot, when its weapon has one.
    /// </summary>
    /// <param name="projectile">The shot that arrived.</param>
    /// <param name="weapon">The weapon that fired it.</param>
    /// <param name="muzzle">The visible source of an instant shot, when available.</param>
    private void AddImpactEffect(Projectile projectile, WeaponDefinition weapon, FixedVector2? muzzle)
    {
        if (weapon.ImpactSpriteId < 0 || weapon.ImpactAnimationIndex < 0)
        {
            return;
        }

        var effect = new VisualEffectEntity(
            projectile.Position,
            projectile.OwnerId,
            weapon.ImpactSpriteId,
            weapon.ImpactAnimationIndex,
            weapon.ImpactFrameCount)
        {
            SourceWeaponId = weapon.WeaponId,
            Tracer = muzzle is { } origin && weapon.Kind is ProjectileKind.Hitscan or ProjectileKind.Bolt
                ? (projectile.ShooterId, origin, projectile.LaunchHeightInPixels) : null,
        };
        effect.RestorePersistentState(DeterministicEntityId.Derive(
            projectile.Id,
            0,
            DeterministicEntityId.EffectSalt));
        _map.AddEntity(effect);
    }
}
