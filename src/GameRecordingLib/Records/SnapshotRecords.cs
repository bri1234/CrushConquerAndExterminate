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

using GameCoreLib.Actions;
using GameCoreLib.Enums;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameRecordingLib.Records;

/// <summary>The content of one <c>snapshots/tick-N.json</c> file.</summary>
/// <param name="Tick">The tick of the snapshot.</param>
/// <param name="Entities">Every structure, unit, and oil source on the map.</param>
/// <param name="Visibility">The fog of war of every player, or <see langword="null"/> without fog.</param>
public sealed record MatchSnapshot(int Tick, IReadOnlyList<EntitySnapshot> Entities,
    IReadOnlyList<VisibilitySnapshot>? Visibility);

/// <summary>
/// The complete situation of one entity; properties that do not apply to its kind are omitted.
/// </summary>
public sealed record EntitySnapshot
{
    /// <summary>Gets the stable entity identifier.</summary>
    public required Guid Id { get; init; }

    /// <summary>Gets the entity class, for example <c>Building</c>, <c>Vehicle</c>, or <c>OilPatch</c>.</summary>
    public required string Kind { get; init; }

    /// <summary>Gets the owning player slot, or zero for neutral entities.</summary>
    public required int Owner { get; init; }

    /// <summary>Gets the structure or unit definition.</summary>
    public int? DefinitionId { get; init; }

    /// <summary>Gets the original display name of the definition, when it has one.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the world position in pixels.</summary>
    public required FixedVector2 Position { get; init; }

    /// <summary>Gets the tile that contains the position.</summary>
    public required Point Tile { get; init; }

    /// <summary>Gets the terrain of that tile.</summary>
    public required TerrainAttribute Terrain { get; init; }

    /// <summary>Gets the occupied tiles of a structure or oil source.</summary>
    public Rectangle? Footprint { get; init; }

    /// <summary>Gets the lifecycle state of a structure.</summary>
    public StructureState? State { get; init; }

    /// <summary>Gets the remaining hit points.</summary>
    public int? HitPoints { get; init; }

    /// <summary>Gets the maximum hit points.</summary>
    public int? MaximumHitPoints { get; init; }

    /// <summary>Gets the upgrade level of a building.</summary>
    public int? UpgradeLevel { get; init; }

    /// <summary>Gets the oil held by an extractor or an oil source.</summary>
    public int? OilContent { get; init; }

    /// <summary>Gets whether an oil source never runs dry.</summary>
    public bool? OilUnlimited { get; init; }

    /// <summary>Gets whether an extractor stands on the oil source.</summary>
    public bool? Occupied { get; init; }

    /// <summary>Gets whether the oil source burns.</summary>
    public bool? Burning { get; init; }

    /// <summary>Gets the delivery state of a tanker.</summary>
    public TankerSample? Tanker { get; init; }

    /// <summary>Gets how long the movement of a unit has been blocked.</summary>
    public int? BlockedTicks { get; init; }

    /// <summary>Gets the entity a unit currently targets.</summary>
    public Guid? TargetId { get; init; }

    /// <summary>Gets the action a unit is carrying out.</summary>
    public UnitActionKind? PendingAction { get; init; }

    /// <summary>Gets the transport that carries the unit.</summary>
    public Guid? ContainerId { get; init; }
}

/// <summary>The fog of war of one player.</summary>
/// <param name="PlayerId">The observing player slot.</param>
/// <param name="Rows">One string per tile row: <c>.</c> unexplored, <c>e</c> explored, <c>v</c> visible.</param>
public sealed record VisibilitySnapshot(int PlayerId, IReadOnlyList<string> Rows);
