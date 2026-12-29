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
/// Identifies the flight behaviour and damage trigger of a weapon's projectile.
/// </summary>
/// <remarks>
/// The kind decides both the trajectory and whether an attack rolls against the target's
/// accuracy at all. Only <see cref="Hitscan"/> and <see cref="Direct"/> roll;
/// <see cref="Bolt"/> hits directly without rolling; every other kind always applies area
/// damage.
/// </remarks>
public enum ProjectileKind
{
    /// <summary>No state machine; the weapon is never fired regularly.</summary>
    None,

    /// <summary>No flight phase; the impact effect appears at the scattered target point.</summary>
    Hitscan,

    /// <summary>Straight flight at constant speed, aimed once when fired.</summary>
    Direct,

    /// <summary>Ballistic arc over a start height and a constant downward acceleration.</summary>
    Arc,

    /// <summary>Guided missile that periodically re-aims at its target.</summary>
    Homing,

    /// <summary>Arc with an additional lateral barrel offset for multi-tube launchers.</summary>
    SalvoArc,

    /// <summary>Bomb released from an aircraft, falling with its own shadow object.</summary>
    Bomb,

    /// <summary>Directed flame jet taken from a sixteen-way bank, without its own impact effect.</summary>
    Flame,

    /// <summary>Procedurally drawn lightning polyline; no projectile sprite exists.</summary>
    Beam,

    /// <summary>Single bolt without a flight image that hits directly, without an accuracy roll.</summary>
    Bolt,

    /// <summary>Detonates immediately at the target point.</summary>
    InstantArea,

    /// <summary>Detonates at the attacker's own position.</summary>
    SelfDestruct,

    /// <summary>Wave effect with its own effect object and draw routine.</summary>
    Wave,

    /// <summary>Arcing plasma projectile of a special form.</summary>
    PlasmaArc,
}
