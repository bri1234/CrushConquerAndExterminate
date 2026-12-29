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
/// Describes the targeting, line-of-sight, and presentation rules of one weapon.
/// </summary>
[Flags]
public enum WeaponFlags
{
    /// <summary>No flag is set.</summary>
    None = 0,

    /// <summary>A shot may be redirected onto a blocking object in the line of fire.</summary>
    RedirectToBlocker = 0x0001,

    /// <summary>Wall tiles do not block the line of sight.</summary>
    WallsDoNotBlockSight = 0x0002,

    /// <summary>The line-of-sight check is skipped entirely.</summary>
    SkipLineOfSight = 0x0004,

    /// <summary>
    /// The weapon may engage airborne targets. Without this flag every target above
    /// ground level is unattackable.
    /// </summary>
    CanTargetAir = 0x0008,

    /// <summary>Only high-flying targets are valid; the ground search is skipped.</summary>
    AirTargetsOnly = 0x0010,

    /// <summary>A splash hit makes surviving targets flee instead of merely taking damage.</summary>
    SplashCausesPanic = 0x0020,

    /// <summary>The flight image is chosen from a sixteen-way direction bank.</summary>
    DirectionalFlightSprite = 0x0040,

    /// <summary>
    /// Flame weapon: same-owner flamethrower infantry is exempt from the splash, and victims
    /// use the burning death animation.
    /// </summary>
    FlameWeapon = 0x0080,

    /// <summary>The flight sprite uses additive blending.</summary>
    AdditiveFlightSprite = 0x0100,

    /// <summary>Same-owner ground targets take no splash damage; allies and air targets are not exempt.</summary>
    NoFriendlySplash = 0x0200,

    /// <summary>No additional companion or shadow object is created.</summary>
    NoCompanionObject = 0x0400,

    /// <summary>The random scatter offset is suppressed.</summary>
    NoScatter = 0x0800,
}
