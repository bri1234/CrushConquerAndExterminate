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

using GameCoreLib.Numerics;
using GameCoreLib.Production;

namespace GameAi.AiBotArgon.Perception;

/// <summary>
/// Describes one enemy unit this player has seen, as it was when it was last visible.
/// </summary>
/// <remarks>
/// A unit moves, so its position is only a hint once it leaves sight. The hint is marked stale as soon as
/// its tile is visible again and the unit is not there; the unit itself still counts toward the enemy's
/// strength, because it most likely went somewhere else.
/// </remarks>
/// <param name="Id">The stable runtime identifier of the unit.</param>
/// <param name="OwnerId">The owning player identifier.</param>
/// <param name="DefinitionId">The stable unit-definition identifier.</param>
/// <param name="PrototypeConfigurationWord">The prototype configuration that selects the unit's weapons.</param>
/// <param name="Kind">The produced unit kind of the definition.</param>
/// <param name="Position">The world position at which the unit was last observed.</param>
/// <param name="HitPoints">The hit points observed at <paramref name="LastSeenTick"/>.</param>
/// <param name="ArmorPercent">The armor observed at <paramref name="LastSeenTick"/>.</param>
/// <param name="IsAirborne">Whether the unit was flying at <paramref name="LastSeenTick"/>.</param>
/// <param name="LastSeenTick">The tick at which the unit was most recently observed.</param>
/// <param name="IsPositionStale">Whether the unit's tile was seen empty after <paramref name="LastSeenTick"/>.</param>
public sealed record RememberedUnit(
    Guid Id,
    int OwnerId,
    int DefinitionId,
    int PrototypeConfigurationWord,
    ProductionProductKind Kind,
    FixedVector2 Position,
    int HitPoints,
    int ArmorPercent,
    bool IsAirborne,
    int LastSeenTick,
    bool IsPositionStale);
