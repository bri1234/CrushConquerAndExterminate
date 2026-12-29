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

namespace GameCoreLib.Combat;

/// <summary>
/// Describes one weapon: its damage, its projectile behaviour, and its presentation.
/// </summary>
public sealed class WeaponDefinition
{
    /// <summary>The number of damage classes every weapon carries a value for.</summary>
    internal const int DamageClassCount = 5;

    /// <summary>The number of directions in a flight direction bank.</summary>
    internal const int DirectionBankSize = 16;

    /// <summary>The number of selectable beam colour styles.</summary>
    internal const int BeamStyleCount = 4;

    private readonly int[] _baseDamage;
    private readonly int[]? _flightDirectionBank;

    /// <summary>Gets the stable weapon identifier from zero through eighty-nine.</summary>
    public int WeaponId
    {
        get;
    }

    /// <summary>Gets the flight behaviour and damage trigger.</summary>
    public ProjectileKind Kind
    {
        get;
    }

    /// <summary>Gets the splash radius in pixels, or minus one when the weapon has none.</summary>
    public int SplashRadiusInPixels
    {
        get;
    }

    /// <summary>Gets whether the weapon damages an area around its impact point.</summary>
    public bool HasSplash => SplashRadiusInPixels >= 0;

    /// <summary>Gets the targeting, sight, and presentation rules.</summary>
    public WeaponFlags Flags
    {
        get;
    }

    /// <summary>Gets the flight speed in world units per simulation tick.</summary>
    public int FlightSpeed
    {
        get;
    }

    /// <summary>Gets the unscaled speed.</summary>
    public int RawFlightSpeed
    {
        get;
    }

    /// <summary>Gets the movement parameters for this projectile family.</summary>
    public ProjectileFlightParameters FlightParameters
    {
        get;
    }

    /// <summary>Gets the projectile sprite identifier, or minus one when nothing is drawn.</summary>
    public int FlightSpriteId
    {
        get;
    }

    /// <summary>Gets the direct flight animation index, or minus one when a bank is used.</summary>
    public int FlightAnimationIndex
    {
        get;
    }

    /// <summary>Gets the impact sprite identifier, or minus one when the sprite does not change.</summary>
    public int ImpactSpriteId
    {
        get;
    }

    /// <summary>Gets the impact animation index, or minus one when there is no impact effect.</summary>
    public int ImpactAnimationIndex
    {
        get;
    }

    /// <summary>Gets the number of frames in the impact animation.</summary>
    public int ImpactFrameCount
    {
        get;
    }

    /// <summary>Gets the launch sound identifier, or minus one when the weapon is silent.</summary>
    public int LaunchSoundId
    {
        get;
    }

    /// <summary>Gets the impact sound identifier, or minus one when the impact is silent.</summary>
    public int ImpactSoundId
    {
        get;
    }

    /// <summary>Gets the beam colour style, or minus one for every non-beam weapon.</summary>
    public int BeamStyle
    {
        get;
    }

    /// <summary>Gets whether the flight image is selected from a direction bank.</summary>
    public bool HasFlightDirectionBank => _flightDirectionBank is not null;

    /// <summary>
    /// Gets whether a shot at a unit is decided by an accuracy roll.
    /// </summary>
    /// <remarks>
    /// Only the two single-target families roll. A shot of theirs that misses deals no damage
    /// at all, and one that hits never spreads into an area even when a radius is configured.
    /// </remarks>
    public bool RollsForAccuracy => Kind is ProjectileKind.Hitscan or ProjectileKind.Direct;

    /// <summary>
    /// Gets whether every impact of this weapon damages an area.
    /// </summary>
    public bool AlwaysDamagesArea =>
        HasSplash &&
        Kind is not (ProjectileKind.None or ProjectileKind.Hitscan or
            ProjectileKind.Direct or ProjectileKind.Bolt);

    /// <summary>Gets the base damage dealt to one damage class before armour and bonuses.</summary>
    /// <remarks>
    /// A match may play with other values. Everything outside the default balance therefore reads
    /// the damage through <see cref="CombatBalance.GetBaseDamage"/>.
    /// </remarks>
    /// <param name="damageClass">The damage class of the target that is hit.</param>
    /// <returns>The non-negative base damage.</returns>
    internal int GetDefaultBaseDamage(DamageClass damageClass)
    {
        if (!Enum.IsDefined(damageClass))
        {
            throw new ArgumentOutOfRangeException(nameof(damageClass));
        }

        return _baseDamage[(int)damageClass];
    }

    /// <summary>
    /// Gets the flight animation index for one of the sixteen directions.
    /// </summary>
    /// <param name="direction">The zero-based direction, starting at north and turning clockwise.</param>
    /// <returns>The animation index to play for that direction.</returns>
    public int GetFlightAnimationIndex(int direction)
    {
        if (_flightDirectionBank is null)
        {
            throw new InvalidOperationException(
                $"Weapon {WeaponId} has no flight direction bank.");
        }

        if ((uint)direction >= DirectionBankSize)
        {
            throw new ArgumentOutOfRangeException(nameof(direction));
        }

        return _flightDirectionBank[direction];
    }

    /// <summary>
    /// Creates a validated weapon descriptor.
    /// </summary>
    /// <param name="weaponId">The stable weapon identifier.</param>
    /// <param name="kind">The flight behaviour and damage trigger.</param>
    /// <param name="baseDamage">The five base damage values, ordered by damage class.</param>
    /// <param name="splashRadiusInPixels">The splash radius, or minus one for none.</param>
    /// <param name="flags">The targeting, sight, and presentation rules.</param>
    /// <param name="flightSpeed">The non-negative flight speed per simulation tick.</param>
    /// <param name="rawFlightSpeed">The speed in 8.8 world units per 30 Hz step.</param>
    /// <param name="flightParameters">The family-specific movement parameters.</param>
    /// <param name="flightSpriteId">The projectile sprite, or minus one.</param>
    /// <param name="flightAnimationIndex">The direct flight animation index, or minus one.</param>
    /// <param name="flightDirectionBank">The sixteen-way bank, or <see langword="null"/>.</param>
    /// <param name="impactSpriteId">The impact sprite, or minus one.</param>
    /// <param name="impactAnimationIndex">The impact animation index, or minus one.</param>
    /// <param name="impactFrameCount">The number of impact frames.</param>
    /// <param name="launchSoundId">The launch sound, or minus one.</param>
    /// <param name="impactSoundId">The impact sound, or minus one.</param>
    /// <param name="beamStyle">The beam colour style, or minus one.</param>
    internal WeaponDefinition(
        int weaponId,
        ProjectileKind kind,
        int[] baseDamage,
        int splashRadiusInPixels,
        WeaponFlags flags,
        int flightSpeed,
        int rawFlightSpeed,
        ProjectileFlightParameters flightParameters,
        int flightSpriteId,
        int flightAnimationIndex,
        int[]? flightDirectionBank,
        int impactSpriteId,
        int impactAnimationIndex,
        int impactFrameCount,
        int launchSoundId,
        int impactSoundId,
        int beamStyle)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(weaponId);
        ArgumentNullException.ThrowIfNull(baseDamage);
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        if (baseDamage.Length != DamageClassCount || Array.Exists(baseDamage, value => value < 0))
        {
            throw new ArgumentException(
                $"Weapon {weaponId} needs {DamageClassCount} non-negative damage values.",
                nameof(baseDamage));
        }

        if (splashRadiusInPixels < -1)
        {
            throw new ArgumentOutOfRangeException(nameof(splashRadiusInPixels));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(flightSpeed);
        if (rawFlightSpeed < -1)
        {
            throw new ArgumentOutOfRangeException(nameof(rawFlightSpeed));
        }
        bool requiresRawFlightSpeed = kind is
            ProjectileKind.Direct or ProjectileKind.Arc or ProjectileKind.Homing or
            ProjectileKind.Bomb or ProjectileKind.PlasmaArc;
        if (requiresRawFlightSpeed && rawFlightSpeed <= 0)
        {
            throw new ArgumentException(
                $"Weapon {weaponId} needs a positive raw flight speed for {kind}.",
                nameof(rawFlightSpeed));
        }
        if (kind == ProjectileKind.SalvoArc && flightParameters.Parameter2C <= 0)
        {
            throw new ArgumentException(
                $"Weapon {weaponId} needs a positive salvo acceleration.",
                nameof(flightParameters));
        }
        if (flightDirectionBank is not null &&
            (flightDirectionBank.Length != DirectionBankSize ||
             Array.Exists(flightDirectionBank, value => value < 0)))
        {
            throw new ArgumentException(
                $"Weapon {weaponId} needs {DirectionBankSize} non-negative bank entries.",
                nameof(flightDirectionBank));
        }

        if (flightDirectionBank is not null && flightAnimationIndex >= 0)
        {
            throw new ArgumentException(
                $"Weapon {weaponId} declares both a direction bank and a direct animation.",
                nameof(flightDirectionBank));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(impactFrameCount);
        if ((impactAnimationIndex >= 0) != (impactFrameCount > 0))
        {
            throw new ArgumentException(
                $"Weapon {weaponId} has an inconsistent impact animation.",
                nameof(impactAnimationIndex));
        }

        if (beamStyle is < -1 or >= BeamStyleCount ||
            (kind == ProjectileKind.Beam) != (beamStyle >= 0))
        {
            throw new ArgumentOutOfRangeException(
                nameof(beamStyle),
                beamStyle,
                $"Weapon {weaponId} needs a colour style exactly when it is a beam.");
        }

        WeaponId = weaponId;
        Kind = kind;
        _baseDamage = baseDamage;
        SplashRadiusInPixels = splashRadiusInPixels;
        Flags = flags;
        FlightSpeed = flightSpeed;
        RawFlightSpeed = rawFlightSpeed;
        FlightParameters = flightParameters;
        FlightSpriteId = flightSpriteId;
        FlightAnimationIndex = flightAnimationIndex;
        _flightDirectionBank = flightDirectionBank;
        ImpactSpriteId = impactSpriteId;
        ImpactAnimationIndex = impactAnimationIndex;
        ImpactFrameCount = impactFrameCount;
        LaunchSoundId = launchSoundId;
        ImpactSoundId = impactSoundId;
        BeamStyle = beamStyle;
    }
}
