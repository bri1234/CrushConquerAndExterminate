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
/// Describes why an attack can or cannot be carried out right now.
/// </summary>
/// <remarks>
/// The reasons are distinguished rather than reduced to a single flag because each one calls
/// for different behaviour: a unit closes in when it is too far, backs off when it is too
/// close, moves aside when its view is blocked, and drops the order when the target is gone.
/// </remarks>
public enum AttackReadiness
{
    /// <summary>The attack may be carried out.</summary>
    Ready,

    /// <summary>The target is beyond the weapon's maximum range.</summary>
    TooFar,

    /// <summary>The target belongs to a domain the weapon cannot engage.</summary>
    WrongDomain,

    /// <summary>The line from attacker to target is blocked.</summary>
    BlockedLineOfSight,

    /// <summary>The target is inside the weapon's dead zone.</summary>
    TooClose,

    /// <summary>The target no longer exists, or was never attackable.</summary>
    InvalidTarget,
}
