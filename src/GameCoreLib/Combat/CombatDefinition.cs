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
/// Describes the combat values of one entity definition, both as attacker and as target.
/// </summary>
/// <remarks>
/// Ranges are pixels, where thirty-two pixels are one map tile; the sight range is tiles.
/// Delays retain their raw values, and armour and accuracy use fractions of 256.
/// Tick and percentage properties are derived views; combat applies veterancy to raw delays.
/// </remarks>
public sealed class CombatDefinition
{
    /// <summary>The number of pixels covered by one map tile.</summary>
    public const int PixelsPerTile = 32;

    /// <summary>The largest number of size classes used for scatter and splash.</summary>
    internal const int SizeClassCount = 4;

    private readonly int[] _weaponIds;

    /// <summary>Gets the stable entity-definition identifier.</summary>
    public int DefinitionId
    {
        get;
    }

    /// <summary>Gets the damage class this entity receives damage as.</summary>
    public DamageClass TargetClass
    {
        get;
    }

    /// <summary>Gets the base armour in fractions of 256.</summary>
    /// <remarks>
    /// A match may play with other values. Everything outside the default balance therefore reads
    /// the armour through <see cref="CombatBalance.GetBaseArmor"/>.
    /// </remarks>
    internal int DefaultBaseArmor
    {
        get;
    }

    /// <summary>Gets the hit chance in percent before the veterancy bonus.</summary>
    public int AccuracyPercent => VeterancyTables.ToPercent(Accuracy);

    /// <summary>Gets the hit threshold for a random byte.</summary>
    public int Accuracy
    {
        get;
    }

    /// <summary>Gets the sight range in map tiles.</summary>
    public int SightRangeInTiles
    {
        get;
    }

    /// <summary>Gets the dead zone below which the entity cannot fire, in pixels.</summary>
    public int MinimumRangeInPixels
    {
        get;
    }

    /// <summary>Gets the maximum weapon range in pixels.</summary>
    public int MaximumRangeInPixels
    {
        get;
    }

    /// <summary>Gets whether any distance at all satisfies both range limits.</summary>
    public bool HasUsableRange =>
        MaximumRangeInPixels > 0 && MinimumRangeInPixels <= MaximumRangeInPixels;

    /// <summary>Gets the number of shots in one volley; always at least one.</summary>
    public int ShotsPerVolley
    {
        get;
    }

    /// <summary>Gets the delay between two shots of the same volley, in simulation ticks.</summary>
    public int FireDelayTicks => GameCoreLib.Combat.VeterancyTables.GetOriginalDelayTicks(RawFireDelay, 0);

    /// <summary>Gets the pause after a completed volley, in simulation ticks.</summary>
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

    /// <summary>Gets the size class from zero through three.</summary>
    /// <remarks>
    /// It widens the scatter of incoming shots and shrinks the distance an area effect has
    /// to cover before it counts as a hit, which models the silhouette of large targets.
    /// </remarks>
    public int SizeClass
    {
        get;
    }

    /// <summary>Gets whether the weapon sits on a separately rotating turret.</summary>
    public bool HasTurret
    {
        get;
    }

    /// <summary>Gets whether losing this entity is left out of the score table.</summary>
    /// <remarks>
    /// Scenery, wreckage, and other objects that were never anybody's investment must not
    /// count as kills; otherwise driving through a forest would look like a battle won.
    /// </remarks>
    public bool ExcludedFromStatistics
    {
        get;
    }

    /// <summary>Gets whether a shot passes through this entity instead of stopping at it.</summary>
    public bool IsShootThrough
    {
        get;
    }

    /// <summary>Gets the weapon identifiers of the attack channels, ordered by channel.</summary>
    public IReadOnlyList<int> WeaponIds => _weaponIds;

    /// <summary>Gets whether the definition has at least one attack channel.</summary>
    public bool IsArmed => _weaponIds.Length > 0;

    /// <summary>
    /// Gets the radius within which an idle entity looks for a target, in map tiles.
    /// </summary>
    /// <remarks>
    /// An entity only acquires targets it can actually reach, so the smaller of sight range
    /// and weapon range decides.
    /// </remarks>
    public int TargetAcquisitionRangeInTiles =>
        Math.Min(
            SightRangeInTiles,
            (MaximumRangeInPixels / PixelsPerTile) +
                (MaximumRangeInPixels % PixelsPerTile == 0 ? 0 : 1));

    /// <summary>
    /// Creates a validated combat definition.
    /// </summary>
    /// <param name="definitionId">The stable entity-definition identifier.</param>
    /// <param name="targetClass">The damage class the entity receives damage as.</param>
    /// <param name="baseArmor">The damage reduction in fractions of 256.</param>
    /// <param name="accuracy">The hit threshold from zero through 255.</param>
    /// <param name="sightRangeInTiles">The non-negative sight range in tiles.</param>
    /// <param name="minimumRangeInPixels">The non-negative dead zone in pixels.</param>
    /// <param name="maximumRangeInPixels">The non-negative weapon range in pixels.</param>
    /// <param name="shotsPerVolley">The positive number of shots per volley.</param>
    /// <param name="rawFireDelay">The non-negative delay between animations.</param>
    /// <param name="rawReloadTime">The non-negative pause after a volley.</param>
    /// <param name="sizeClass">The size class from zero through three.</param>
    /// <param name="hasTurret">Whether the weapon sits on a rotating turret.</param>
    /// <param name="excludedFromStatistics">Whether losing the entity is left out of the score.</param>
    /// <param name="isShootThrough">Whether shots pass through the entity.</param>
    /// <param name="weaponIds">The weapon identifiers of the attack channels.</param>
    internal CombatDefinition(
        int definitionId,
        DamageClass targetClass,
        int baseArmor,
        int accuracy,
        int sightRangeInTiles,
        int minimumRangeInPixels,
        int maximumRangeInPixels,
        int shotsPerVolley,
        int rawFireDelay,
        int rawReloadTime,
        int sizeClass,
        bool hasTurret,
        bool excludedFromStatistics,
        bool isShootThrough,
        int[] weaponIds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(definitionId);
        ArgumentNullException.ThrowIfNull(weaponIds);
        if (!Enum.IsDefined(targetClass))
        {
            throw new ArgumentOutOfRangeException(nameof(targetClass));
        }

        if (baseArmor is < 0 or > 255)
        {
            throw new ArgumentOutOfRangeException(nameof(baseArmor));
        }

        if (accuracy is < 0 or > 255)
        {
            throw new ArgumentOutOfRangeException(nameof(accuracy));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(sightRangeInTiles);
        ArgumentOutOfRangeException.ThrowIfNegative(minimumRangeInPixels);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumRangeInPixels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(shotsPerVolley);
        ArgumentOutOfRangeException.ThrowIfNegative(rawFireDelay);
        ArgumentOutOfRangeException.ThrowIfNegative(rawReloadTime);
        if ((uint)sizeClass >= SizeClassCount)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeClass));
        }

        if (weaponIds.Length > 2 || Array.Exists(weaponIds, value => value < 0))
        {
            throw new ArgumentException(
                $"Definition {definitionId} has an invalid attack channel list.",
                nameof(weaponIds));
        }

        DefinitionId = definitionId;
        TargetClass = targetClass;
        DefaultBaseArmor = baseArmor;
        Accuracy = accuracy;
        SightRangeInTiles = sightRangeInTiles;
        MinimumRangeInPixels = minimumRangeInPixels;
        MaximumRangeInPixels = maximumRangeInPixels;
        ShotsPerVolley = shotsPerVolley;
        RawFireDelay = rawFireDelay;
        RawReloadTime = rawReloadTime;
        SizeClass = sizeClass;
        HasTurret = hasTurret;
        ExcludedFromStatistics = excludedFromStatistics;
        IsShootThrough = isShootThrough;
        _weaponIds = weaponIds;
    }
}
