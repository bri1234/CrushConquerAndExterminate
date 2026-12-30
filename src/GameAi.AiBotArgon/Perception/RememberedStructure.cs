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
using GameCoreLib.Enums;
using GameCoreLib.Numerics;

namespace GameAi.AiBotArgon.Perception;

/// <summary>
/// Describes one enemy structure this player has seen, whether or not it is visible right now.
/// </summary>
/// <remarks>
/// Structures do not move, so their last observed position stays useful long after they leave
/// sight. This is the knowledge a bot needs to plan an attack against a base; with full vision
/// (<see cref="WorldModel"/>) it covers every enemy structure, also one no own unit has ever seen.
/// </remarks>
/// <param name="Id">The stable runtime identifier of the structure.</param>
/// <param name="OwnerId">The owning player identifier.</param>
/// <param name="DefinitionId">The stable building-definition identifier.</param>
/// <param name="Position">The world position at which the structure was observed.</param>
/// <param name="UpgradeLevel">The upgrade level observed at <paramref name="LastSeenTick"/>.</param>
/// <param name="HitPoints">The hit points observed at <paramref name="LastSeenTick"/>.</param>
/// <param name="State">The construction or operating state when last seen.</param>
/// <param name="FirstSeenTick">The tick at which this structure was first observed.</param>
/// <param name="LastSeenTick">The tick at which this structure was most recently observed.</param>
public sealed record RememberedStructure(
    Guid Id,
    int OwnerId,
    int DefinitionId,
    FixedVector2 Position,
    int UpgradeLevel,
    int HitPoints,
    StructureState State,
    int FirstSeenTick,
    int LastSeenTick)
{
    /// <summary>Gets the weapons available when last seen. Only operational structures can fire.</summary>
    internal CombatDefinition? Armament =>
        State == StructureState.Operational &&
        CombatDefinitionCatalog.TryGet(DefinitionId, out CombatDefinition? combat) && combat.IsArmed && combat.HasUsableRange
            ? combat : null;
}
