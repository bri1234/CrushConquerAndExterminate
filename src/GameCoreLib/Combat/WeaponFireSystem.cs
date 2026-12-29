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

/// <summary>Emits projectiles in muzzle order and resolves immediate impacts.</summary>
internal readonly struct WeaponFireSystem(GameMap map, ProjectileSystem projectiles,
    CombatEffectFactory effects, SelfDestructSystem selfDestruct)
{
    /// <summary>Every damage class in the order shot damage is stored.</summary>
    private static readonly DamageClass[] DamageClasses = Enum.GetValues<DamageClass>();

    /// <summary>The range the muzzle group counters wrap around in.</summary>
    /// <remarks>
    /// No firing animation carries muzzles on more than a handful of frames, so any common
    /// multiple of the possible group counts selects the same group as an unbounded counter
    /// while keeping the persisted value small.
    /// </remarks>
    private const int MuzzleGroupCycle = 2520;

    /// <summary>Denominator of the temporary damage bonus.</summary>
    private const int TemporaryBonusScale = 256;

    /// <summary>
    /// Fires one shot from every muzzle carried by the current frame of the channel.
    /// </summary>
    /// <param name="attacker">The firing entity.</param>
    /// <param name="weapon">The weapon being fired.</param>
    /// <param name="target">The entity being shot at.</param>
    /// <param name="channelIndex">The zero-based attack channel being fired.</param>
    /// <param name="index">The current spatial index.</param>
    /// <param name="muzzles">The muzzle offsets of this frame event in order.</param>
    internal void Fire(
        DamageableEntity attacker,
        WeaponDefinition weapon,
        AttackTarget target,
        int channelIndex,
        CombatTickIndex index,
        IReadOnlyList<MuzzleOffset> muzzles)
    {
        if (weapon.Kind == ProjectileKind.SelfDestruct)
        {
            selfDestruct.ArmSelfDestruct(attacker, weapon, target.Position, index);
            return;
        }

        int veteranRank = attacker.VeteranRank;

        int[] damage = GetShotDamage(map.CombatBalance, attacker, weapon, veteranRank);

        int tubeSpreadInPixels = GetTubeSpreadInPixels(weapon, muzzles);

        FixedVector2 origin = attacker is MobileEntity mobile ? mobile.GetGroundAnchor() : attacker.Position;
        for (int muzzleIndex = 0; muzzleIndex < muzzles.Count; muzzleIndex++)
        {
            FixedVector2 launchPoint = ToMuzzlePosition(origin, muzzles[muzzleIndex]);
            FixedVector2 impactPoint = CombatScatter.Apply(
                attacker,
                target.Position,
                weapon,
                target.SizeClass);
            impactPoint = ApplyTubeSpread(
                launchPoint,
                impactPoint,
                muzzleIndex % 2 == 0 ? tubeSpreadInPixels : -tubeSpreadInPixels);

            Projectile projectile = CreateProjectile(
                attacker,
                weapon,
                target,
                launchPoint,
                impactPoint,
                GetHeightInPixels(attacker),
                target.HeightInPixels,
                damage);
            map.AddEntity(projectile);
            attacker.ShotSequence = unchecked(attacker.ShotSequence + 1);

            if (weapon.Kind == ProjectileKind.Beam)
            {
                effects.AddBeamEffect(attacker, launchPoint, projectile, weapon, target);
            }
            else if (weapon.Kind == ProjectileKind.Flame)
            {
                effects.AddFlameJet(attacker, launchPoint, projectile, weapon);
            }
            else if (weapon.Kind == ProjectileKind.Wave)
            {
                effects.AddWaveEffect(projectile, weapon);
            }

            if (!ProjectileFlightController.HasFlightPhase(weapon))
            {
                // A weapon without a flight phase lands in the tick it was fired.
                projectiles.Impact(projectile, weapon, index, launchPoint);
            }
        }

        AdvanceMuzzleGroup(attacker, channelIndex);
    }

    /// <summary>
    /// Gets the class damage one shot carries, per damage class.
    /// </summary>
    /// <param name="attacker">The firing entity.</param>
    /// <param name="weapon">The weapon being fired.</param>
    /// <param name="veteranRank">The attacker's veteran rank.</param>
    /// <returns>The damage of the shot, ordered by damage class.</returns>
    /// <remarks>
    /// The rank bonus and the temporary bonus of a berserker aura are both taken from the
    /// unmodified base damage and then added, so neither one scales the other.
    /// </remarks>
    internal static int[] GetShotDamage(
        CombatBalance balance,
        DamageableEntity attacker,
        WeaponDefinition weapon,
        int veteranRank)
    {
        int temporaryBonus = attacker.TemporaryAttackBonus;
        var damage = new int[DamageClasses.Length];
        for (int index = 0; index < DamageClasses.Length; index++)
        {
            int baseDamage = balance.GetBaseDamage(weapon.WeaponId, DamageClasses[index]);
            damage[index] = baseDamage +
                (baseDamage * VeterancyTables.GetDamageBonus(veteranRank) / VeterancyTables.FractionScale) +
                (baseDamage * temporaryBonus / TemporaryBonusScale);
        }

        return damage;
    }

    /// <summary>Moves one channel on to the muzzle group of its next shot.</summary>
    /// <param name="attacker">The entity that fired.</param>
    /// <param name="channelIndex">The zero-based attack channel.</param>
    private static void AdvanceMuzzleGroup(DamageableEntity attacker, int channelIndex)
    {
        // The counter only ever selects a group by remainder, so it is kept small enough that
        // a long match cannot overflow it.
        if (channelIndex == 0)
        {
            attacker.MuzzleGroupIndex = (attacker.MuzzleGroupIndex + 1) % MuzzleGroupCycle;
        }
        else
        {
            attacker.SecondaryMuzzleGroupIndex =
                (attacker.SecondaryMuzzleGroupIndex + 1) % MuzzleGroupCycle;
        }
    }

    /// <summary>
    /// Gets how far a salvo pushes its tubes apart, in pixels.
    /// </summary>
    /// <param name="weapon">The weapon being fired.</param>
    /// <param name="muzzles">The muzzles of the current shot.</param>
    /// <returns>Half the distance between the first two tubes, or zero.</returns>
    private static int GetTubeSpreadInPixels(
        WeaponDefinition weapon,
        IReadOnlyList<MuzzleOffset> muzzles)
    {
        if (weapon.Kind != ProjectileKind.SalvoArc || muzzles.Count < 2)
        {
            return 0;
        }

        long deltaX = muzzles[0].XInPixels - muzzles[1].XInPixels;
        long deltaY = muzzles[0].YInPixels - muzzles[1].YInPixels;
        return (int)(IntegerMath.Sqrt((deltaX * deltaX) + (deltaY * deltaY)) / 2);
    }

    /// <summary>
    /// Displaces an aim point sideways to the line of fire.
    /// </summary>
    /// <param name="launchPoint">The muzzle the shot leaves from.</param>
    /// <param name="impactPoint">The point the shot was aimed at.</param>
    /// <param name="spreadInPixels">The signed sideways displacement.</param>
    /// <returns>The displaced aim point.</returns>
    private static FixedVector2 ApplyTubeSpread(
        FixedVector2 launchPoint,
        FixedVector2 impactPoint,
        int spreadInPixels)
    {
        if (spreadInPixels == 0)
        {
            return impactPoint;
        }

        long deltaX = CombatGeometry.ToWorldUnits(impactPoint.X - launchPoint.X);
        long deltaY = CombatGeometry.ToWorldUnits(impactPoint.Y - launchPoint.Y);
        long length = IntegerMath.Sqrt((deltaX * deltaX) + (deltaY * deltaY));
        if (length == 0)
        {
            return impactPoint;
        }

        // Turning the line of fire a quarter turn gives the direction the tubes sit apart in.
        long offset = (long)spreadInPixels * CombatGeometry.WorldUnitsPerPixel;
        return FixedVector2.FromRaw(
            impactPoint.X.RawValue + CombatGeometry.FromWorldUnits(deltaY * offset / length),
            impactPoint.Y.RawValue - CombatGeometry.FromWorldUnits(deltaX * offset / length));
    }

    /// <summary>Adds a muzzle offset to a world position.</summary>
    /// <param name="position">The entity position.</param>
    /// <param name="muzzle">The muzzle offset in pixels.</param>
    /// <returns>The world position of the muzzle.</returns>
    private static FixedVector2 ToMuzzlePosition(FixedVector2 position, MuzzleOffset muzzle) =>
        new(
            position.X + Fixed64.FromInt32(muzzle.XInPixels),
            position.Y + Fixed64.FromInt32(muzzle.YInPixels));

    /// <summary>
    /// Gets the height one entity is at, in pixels.
    /// </summary>
    /// <param name="entity">The entity to measure.</param>
    /// <returns>Zero for anything on the ground; otherwise the flight height.</returns>
    private static int GetHeightInPixels(GameEntity entity) =>
        entity is Aircraft aircraft ? CombatGeometry.ToPixels(aircraft.Height) : 0;

    /// <summary>
    /// Creates the projectile of one shot with a reproducible identifier.
    /// </summary>
    /// <param name="attacker">The firing entity.</param>
    /// <param name="weapon">The weapon being fired.</param>
    /// <param name="target">The entity being shot at.</param>
    /// <param name="muzzlePoint">The barrel the shot leaves from.</param>
    /// <param name="impactPoint">The scattered point the shot travels to.</param>
    /// <param name="launchHeightInPixels">The height the shot starts at.</param>
    /// <param name="impactHeightInPixels">The height the blast goes off at.</param>
    /// <param name="damage">The five class damage values fixed at launch.</param>
    /// <returns>The projectile, not yet added to the map.</returns>
    private static Projectile CreateProjectile(
        DamageableEntity attacker,
        WeaponDefinition weapon,
        AttackTarget target,
        FixedVector2 muzzlePoint,
        FixedVector2 impactPoint,
        int launchHeightInPixels,
        int impactHeightInPixels,
        int[] damage)
    {
        // A weapon without a flight phase never moves, so it has to start where it lands;
        // otherwise its blast and its impact effect would both stay at the muzzle.
        FixedVector2 launchPoint = ProjectileFlightController.HasFlightPhase(weapon)
            ? muzzlePoint
            : impactPoint;
        var projectile = new Projectile(
            launchPoint,
            attacker.OwnerId,
            weapon.FlightSpriteId,
            weapon.WeaponId,
            attacker.Id,
            target.EntityId,
            impactPoint,
            damage);

        // The aim direction always runs from the muzzle, even when the shot starts on the
        // target: a flame jet has to point away from the unit that sprays it.
        byte angle = KkndDirectionAngle.FromVector(
            (impactPoint.X - muzzlePoint.X).RawValue,
            (impactPoint.Y - muzzlePoint.Y).RawValue,
            fallback: 0);
        projectile.Direction = KkndDirectionAngle.ToSixteenDirection(angle);
        projectile.AnimationIndex = weapon.HasFlightDirectionBank
            ? weapon.GetFlightAnimationIndex(projectile.Direction)
            : Math.Max(0, weapon.FlightAnimationIndex);
        ProjectileFlightController.Initialize(
            projectile,
            weapon,
            launchHeightInPixels,
            impactHeightInPixels);
        projectile.RestorePersistentState(DeterministicEntityId.Derive(
            attacker.Id,
            attacker.ShotSequence,
            DeterministicEntityId.ProjectileSalt));
        return projectile;
    }
}
