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

using GameCoreLib.Enums;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameReviewLib.Placement;

/// <summary>A lifecycle state of a recorded structure and the tick it began.</summary>
/// <param name="Tick">The first tick of the state.</param>
/// <param name="State">The state.</param>
internal readonly record struct StructureStateChange(int Tick, StructureState State);

/// <summary>One structure of a recorded match while it belonged to one owner.</summary>
/// <param name="Id">The entity identifier.</param>
/// <param name="Kind">The entity class: <c>Building</c>, <c>Tower</c>, <c>Fence</c>, or <c>TechBunker</c>.</param>
/// <param name="Owner">The owning player slot, zero for neutral structures.</param>
/// <param name="DefinitionId">The building definition, zero for a technology bunker.</param>
/// <param name="Tile">The tile its position lies inside.</param>
/// <param name="Position">The world position the game placed it at.</param>
/// <param name="FirstTick">The first tick it stood.</param>
/// <param name="EndTick">The tick it left the map or changed hands, or <see langword="null"/> when it stood to the end.</param>
/// <param name="States">Its lifecycle states in order, the first one beginning at <paramref name="FirstTick"/>.</param>
internal sealed record RecordedStructure(Guid Id, string Kind, int Owner, int DefinitionId, Point Tile,
    FixedVector2 Position, int FirstTick, int? EndTick, IReadOnlyList<StructureStateChange> States)
{
    /// <summary>Gets whether the structure stands at a tick.</summary>
    /// <param name="tick">The tick.</param>
    /// <returns>Whether the tick lies in its lifetime.</returns>
    internal bool StandsAt(int tick) => FirstTick <= tick && (EndTick is null || tick < EndTick);

    /// <summary>Gets the lifecycle state at a tick of its lifetime.</summary>
    /// <param name="tick">The tick.</param>
    /// <returns>The last state that began at or before the tick.</returns>
    internal StructureState StateAt(int tick) => States.Last(change => change.Tick <= tick).State;
}
