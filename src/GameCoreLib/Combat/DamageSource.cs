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

namespace GameCoreLib.Combat;

/// <summary>
/// Describes who owns damage independently of whether the attacking entity still exists.
/// </summary>
/// <param name="OwnerId">The player credited for the damage.</param>
/// <param name="Attacker">The still-living attacker eligible for experience, when present.</param>
/// <param name="Cause">The kind of event that produced the damage.</param>
/// <param name="WeaponFlags">The flags of the weapon responsible for the hit.</param>
internal readonly record struct DamageSource(
    int OwnerId,
    DamageableEntity? Attacker,
    DamageCause Cause,
    WeaponFlags WeaponFlags = WeaponFlags.None);

/// <summary>
/// Identifies the simulation event responsible for damage.
/// </summary>
internal enum DamageCause
{
    /// <summary>A regular weapon projectile or immediate shot.</summary>
    Weapon,

    /// <summary>A moving vehicle ran over infantry.</summary>
    Crushing,

    /// <summary>A destroyed entity exploded or struck the ground.</summary>
    Wreckage,
}
