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

using GameCoreLib.Combat;

namespace GameCoreLib.Entity;

/// <summary>
/// Represents one shot travelling from its shooter towards a target.
/// </summary>
/// <remarks>
/// The damage is fixed when the shot is fired, not when it lands: the five class values are
/// raised by the shooter's bonuses once and carried along, so a promotion in flight changes
/// nothing. The projectile also carries its own random stream, because it can outlive the
/// entity that fired it.
/// </remarks>
public sealed class Projectile : GameEntity
{
    private readonly int[] _damage;

    /// <summary>Gets the identifier of the weapon that fired this shot.</summary>
    public int WeaponId
    {
        get;
    }

    /// <summary>Gets the identifier of the entity that fired.</summary>
    public Guid ShooterId
    {
        get;
    }

    /// <summary>Gets the identifier of the target entity, or empty for a ground shot.</summary>
    public Guid TargetEntityId
    {
        get;
    }

    /// <summary>Gets the position the shot is travelling to.</summary>
    public FixedVector2 TargetPosition
    {
        get; private set;
    }

    /// <summary>Gets the immutable point from which the current trajectory started.</summary>
    public FixedVector2 LaunchPosition
    {
        get; private set;
    }

    /// <summary>Gets the number of ticks the shot needs from launch to impact.</summary>
    /// <remarks>Zero for shots without a flight phase.</remarks>
    public int TotalFlightTicks
    {
        get; private set;
    }

    /// <summary>Gets the greatest height an arcing shot adds on top of its path, in pixels.</summary>
    public int ApexHeightInPixels
    {
        get; private set;
    }

    /// <summary>Gets the height the shot started at, in pixels.</summary>
    /// <remarks>Non-zero for a bomb, which begins its fall at the height of the aircraft.</remarks>
    public int LaunchHeightInPixels
    {
        get; private set;
    }

    /// <summary>Gets the height the blast goes off at, in pixels.</summary>
    public int ImpactHeightInPixels
    {
        get; private set;
    }

    /// <summary>
    /// Gets the current height of the shot above the ground, in pixels.
    /// </summary>
    /// <remarks>
    /// A ballistic shot follows a parabola that starts and ends at ground level, which is what
    /// lets it clear obstacles the straight-firing weapons cannot.
    /// </remarks>
    public int HeightInPixels
    {
        get
        {
            if (TotalFlightTicks <= 0)
            {
                return LaunchHeightInPixels;
            }

            int elapsed = Math.Clamp(ElapsedTicks, 0, TotalFlightTicks);
            int remaining = TotalFlightTicks - elapsed;

            // One formula covers both shapes: the launch height sinks linearly to the impact
            // height, and the apex adds a parabola on top that vanishes at both ends.
            long descent = (((long)LaunchHeightInPixels * remaining) +
                ((long)ImpactHeightInPixels * elapsed)) / TotalFlightTicks;
            long arc = 4L * ApexHeightInPixels * elapsed * remaining /
                ((long)TotalFlightTicks * TotalFlightTicks);
            return checked((int)(descent + arc));
        }
    }

    /// <summary>Gets the number of completed simulation ticks since the shot was fired.</summary>
    public int ElapsedTicks
    {
        get; private set;
    }

    /// <summary>Gets whether the shot is aimed at an entity rather than at a position.</summary>
    public bool HasEntityTarget => TargetEntityId != Guid.Empty;

    /// <summary>
    /// Gets the damage this shot deals to one damage class before armour.
    /// </summary>
    /// <param name="damageClass">The damage class of the entity that is hit.</param>
    /// <returns>The non-negative damage.</returns>
    public int GetDamage(DamageClass damageClass)
    {
        if (!Enum.IsDefined(damageClass))
        {
            throw new ArgumentOutOfRangeException(nameof(damageClass));
        }

        return _damage[(int)damageClass];
    }

    /// <summary>
    /// Creates a shot in flight.
    /// </summary>
    /// <param name="position">The launch position in world pixels.</param>
    /// <param name="ownerId">The player the shooter belongs to.</param>
    /// <param name="spriteId">The projectile sprite, or minus one when nothing is drawn.</param>
    /// <param name="weaponId">The weapon that fired.</param>
    /// <param name="shooterId">The identifier of the firing entity.</param>
    /// <param name="targetEntityId">The target entity, or empty for a ground shot.</param>
    /// <param name="targetPosition">The position the shot travels to.</param>
    /// <param name="damage">The five class damage values fixed at launch.</param>
    public Projectile(
        FixedVector2 position,
        int ownerId,
        int spriteId,
        int weaponId,
        Guid shooterId,
        Guid targetEntityId,
        FixedVector2 targetPosition,
        int[] damage)
        : base(position, ownerId, Math.Max(spriteId, 0))
    {
        ArgumentNullException.ThrowIfNull(damage);
        ArgumentOutOfRangeException.ThrowIfNegative(weaponId);
        if (shooterId == Guid.Empty)
        {
            throw new ArgumentException("The shooter identifier must not be empty.", nameof(shooterId));
        }

        if (damage.Length != WeaponDefinition.DamageClassCount ||
            Array.Exists(damage, value => value < 0))
        {
            throw new ArgumentException(
                $"A projectile needs {WeaponDefinition.DamageClassCount} non-negative damage values.",
                nameof(damage));
        }

        WeaponId = weaponId;
        ShooterId = shooterId;
        TargetEntityId = targetEntityId;
        TargetPosition = targetPosition;
        LaunchPosition = position;
        _damage = damage;
        DirectionTableIndex = -1;
    }

    /// <summary>
    /// Moves the shot to a new position after one simulation tick.
    /// </summary>
    /// <param name="position">The new position in world pixels.</param>
    internal void AdvanceTo(FixedVector2 position)
    {
        Position = position;
        ElapsedTicks = checked(ElapsedTicks + 1);
    }

    /// <summary>
    /// Re-aims a guided shot at its target's current position.
    /// </summary>
    /// <param name="targetPosition">The target's current position.</param>
    /// <param name="targetHeightInPixels">The target's current height above the ground.</param>
    internal void SteerTowards(FixedVector2 targetPosition, int targetHeightInPixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(targetHeightInPixels);
        TargetPosition = targetPosition;
        ImpactHeightInPixels = targetHeightInPixels;
    }

    /// <summary>
    /// Records the flight profile determined when the shot was fired.
    /// </summary>
    /// <param name="totalFlightTicks">The non-negative number of ticks until impact.</param>
    /// <param name="apexHeightInPixels">The non-negative peak height of a ballistic arc.</param>
    /// <param name="launchHeightInPixels">The non-negative height the shot started at.</param>
    /// <param name="impactHeightInPixels">The non-negative height the blast goes off at.</param>
    internal void SetFlightProfile(
        int totalFlightTicks,
        int apexHeightInPixels,
        int launchHeightInPixels = 0,
        int impactHeightInPixels = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(totalFlightTicks);
        ArgumentOutOfRangeException.ThrowIfNegative(apexHeightInPixels);
        ArgumentOutOfRangeException.ThrowIfNegative(launchHeightInPixels);
        ArgumentOutOfRangeException.ThrowIfNegative(impactHeightInPixels);
        TotalFlightTicks = totalFlightTicks;
        ApexHeightInPixels = apexHeightInPixels;
        LaunchHeightInPixels = launchHeightInPixels;
        ImpactHeightInPixels = impactHeightInPixels;
    }

    /// <summary>
    /// Restores the flight state read from persisted state.
    /// </summary>
    /// <param name="elapsedTicks">The non-negative elapsed flight time.</param>
    /// <param name="totalFlightTicks">The non-negative number of ticks until impact.</param>
    /// <param name="apexHeightInPixels">The non-negative peak height of a ballistic arc.</param>
    /// <param name="launchHeightInPixels">The non-negative height the shot started at.</param>
    /// <param name="impactHeightInPixels">The non-negative height the blast goes off at.</param>
    /// <param name="launchPosition">The immutable start point used to reconstruct the path.</param>
    internal void RestoreFlightState(
        int elapsedTicks,
        int totalFlightTicks,
        int apexHeightInPixels,
        int launchHeightInPixels,
        int impactHeightInPixels,
        FixedVector2 launchPosition)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(elapsedTicks);
        ElapsedTicks = elapsedTicks;
        LaunchPosition = launchPosition;
        SetFlightProfile(
            totalFlightTicks,
            apexHeightInPixels,
            launchHeightInPixels,
            impactHeightInPixels);
    }
}
