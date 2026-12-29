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

namespace GameCoreLib.Production.Prototypes;

/// <summary>
/// Describes the runtime identity of one modular-vehicle upper assembly.
/// </summary>
public sealed class PrototypeWeaponDefinition
{
    /// <summary>
    /// Creates one compiled upper-assembly definition.
    /// </summary>
    /// <param name="weaponIndex">The module-table index.</param>
    /// <param name="role">The behavior supplied by the assembly.</param>
    /// <param name="spriteId">The stable CCS sprite identifier.</param>
    /// <param name="maximumRangeInPixels">The action range of the assembly.</param>
    /// <param name="rawFireDelay">The delay between two actions of one burst.</param>
    /// <param name="rawReloadTime">The pause after a completed burst.</param>
    /// <param name="minimumRangeInPixels">The dead zone below which the assembly cannot act.</param>
    /// <param name="shotsPerVolley">The number of actions in one burst.</param>
    /// <param name="weaponId">The regular weapon identifier, if any.</param>
    /// <param name="transportCapacity">The infantry capacity, or zero.</param>
    internal PrototypeWeaponDefinition(
        int weaponIndex,
        PrototypeWeaponRole role,
        int spriteId,
        int maximumRangeInPixels,
        int rawFireDelay,
        int rawReloadTime,
        int minimumRangeInPixels = 0,
        int shotsPerVolley = 1,
        int? weaponId = null,
        int transportCapacity = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(weaponIndex);
        ArgumentOutOfRangeException.ThrowIfNegative(spriteId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumRangeInPixels);
        ArgumentOutOfRangeException.ThrowIfNegative(rawFireDelay);
        ArgumentOutOfRangeException.ThrowIfNegative(rawReloadTime);
        ArgumentOutOfRangeException.ThrowIfNegative(minimumRangeInPixels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(shotsPerVolley);
        if (weaponId is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(weaponId));
        }

        if (minimumRangeInPixels > maximumRangeInPixels)
        {
            throw new ArgumentOutOfRangeException(nameof(minimumRangeInPixels));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(transportCapacity);
        WeaponIndex = weaponIndex;
        Role = role;
        SpriteId = spriteId;
        MaximumRangeInPixels = maximumRangeInPixels;
        RawFireDelay = rawFireDelay;
        RawReloadTime = rawReloadTime;
        MinimumRangeInPixels = minimumRangeInPixels;
        ShotsPerVolley = shotsPerVolley;
        WeaponId = weaponId;
        TransportCapacity = transportCapacity;
    }

    /// <summary>Gets the module-table index.</summary>
    public int WeaponIndex
    {
        get;
    }

    /// <summary>Gets the behavior supplied by the assembly.</summary>
    public PrototypeWeaponRole Role
    {
        get;
    }

    /// <summary>Gets the stable CCS sprite identifier of the upper assembly.</summary>
    public int SpriteId
    {
        get;
    }

    /// <summary>Gets the action range of the assembly in pixels.</summary>
    public int MaximumRangeInPixels
    {
        get;
    }

    /// <summary>Gets the delay between two actions of one burst, in simulation ticks.</summary>
    public int FireDelayTicks => GameCoreLib.Combat.VeterancyTables.GetOriginalDelayTicks(RawFireDelay, 0);

    /// <summary>Gets the pause after a completed burst, in simulation ticks.</summary>
    public int ReloadTicks => GameCoreLib.Combat.VeterancyTables.GetOriginalDelayTicks(RawReloadTime, 0);

    /// <summary>Gets the unscaled delay between firing animations.</summary>
    public int RawFireDelay
    {
        get;
    }

    /// <summary>Gets the unscaled pause after a volley.</summary>
    public int RawReloadTime
    {
        get;
    }

    /// <summary>Gets the dead zone below which the assembly cannot act, in pixels.</summary>
    public int MinimumRangeInPixels
    {
        get;
    }

    /// <summary>Gets the number of actions in one burst; always at least one.</summary>
    public int ShotsPerVolley
    {
        get;
    }

    /// <summary>Gets the regular weapon identifier, or <see langword="null"/> for a special role.</summary>
    public int? WeaponId
    {
        get;
    }

    /// <summary>Gets the infantry capacity, or zero when the assembly is not a transporter.</summary>
    public int TransportCapacity
    {
        get;
    }
}
