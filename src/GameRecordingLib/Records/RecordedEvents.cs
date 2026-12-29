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

using System.Text.Json.Serialization;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Multiplayer;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameRecordingLib.Records;

/// <summary>The base of every line in <c>events.jsonl</c>; the <c>type</c> property names the event.</summary>
/// <param name="Tick">The tick in which the event happened.</param>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(EntityCreatedEvent), "entityCreated")]
[JsonDerivedType(typeof(EntityRemovedEvent), "entityRemoved")]
[JsonDerivedType(typeof(EntityTransformedEvent), "entityTransformed")]
[JsonDerivedType(typeof(StructureStateChangedEvent), "structureStateChanged")]
[JsonDerivedType(typeof(OwnerChangedEvent), "ownerChanged")]
[JsonDerivedType(typeof(TankerStateChangedEvent), "tankerStateChanged")]
[JsonDerivedType(typeof(TankerAssignedEvent), "tankerAssigned")]
[JsonDerivedType(typeof(OilDeliveredEvent), "oilDelivered")]
[JsonDerivedType(typeof(OrderCreatedEvent), "orderCreated")]
[JsonDerivedType(typeof(ProductCompletedEvent), "productCompleted")]
[JsonDerivedType(typeof(OrderPauseChangedEvent), "orderPauseChanged")]
[JsonDerivedType(typeof(OrderRemovedEvent), "orderRemoved")]
[JsonDerivedType(typeof(CommandEvent), "command")]
[JsonDerivedType(typeof(DamageEvent), "damage")]
[JsonDerivedType(typeof(DestroyedEvent), "destroyed")]
[JsonDerivedType(typeof(OilRouteCostsEvent), "oilRouteCosts")]
public abstract record RecordedEvent([property: JsonPropertyOrder(-1)] int Tick);

/// <summary>A structure, unit, or oil source appeared.</summary>
public sealed record EntityCreatedEvent(int Tick, Guid Id, string Kind, int Owner, int DefinitionId,
    string? Name, Point Tile) : RecordedEvent(Tick);

/// <summary>A structure, unit, or oil source left the map.</summary>
public sealed record EntityRemovedEvent(int Tick, Guid Id, string Kind, int Owner, int DefinitionId,
    string? Name, Point Tile, StructureState? LastState) : RecordedEvent(Tick);

/// <summary>A structure changed its lifecycle state, for example from constructing to operational.</summary>
public sealed record StructureStateChangedEvent(int Tick, Guid Id, int Owner, int DefinitionId, string? Name,
    Point Tile, StructureState From, StructureState To) : RecordedEvent(Tick);

/// <summary>An entity turned into another kind under the same identifier, for example a deployed vehicle.</summary>
public sealed record EntityTransformedEvent(int Tick, Guid Id, int Owner, string FromKind, int FromDefinitionId,
    string Kind, int DefinitionId, string? Name, Point Tile) : RecordedEvent(Tick);

/// <summary>An entity changed its owner.</summary>
public sealed record OwnerChangedEvent(int Tick, Guid Id, string Kind, int DefinitionId, int From, int To)
    : RecordedEvent(Tick);

/// <summary>A tanker entered another state of its delivery cycle.</summary>
public sealed record TankerStateChangedEvent(int Tick, Guid Id, int Owner, TankerState From, TankerState To,
    int Content, Guid? ExtractorId, Guid? StationId, Point Tile) : RecordedEvent(Tick);

/// <summary>A tanker was given another extractor or power station.</summary>
public sealed record TankerAssignedEvent(int Tick, Guid Id, int Owner, Guid? ExtractorId, Guid? StationId,
    Guid? PreviousExtractorId, Guid? PreviousStationId, int Content, TankerState State) : RecordedEvent(Tick);

/// <summary>A tanker finished unloading at a power station.</summary>
public sealed record OilDeliveredEvent(int Tick, Guid TankerId, int Owner, Guid? StationId, Guid? ExtractorId,
    int Amount) : RecordedEvent(Tick);

/// <summary>A production, construction, or upgrade order appeared.</summary>
public sealed record OrderCreatedEvent(int Tick, Guid OrderId, int Owner, Guid ProducerId,
    ProductionOrderKind Kind, int DefinitionId, string? Name, int Quantity, int TotalCost, Guid? TargetId)
    : RecordedEvent(Tick);

/// <summary>An order finished one or more of its products.</summary>
public sealed record ProductCompletedEvent(int Tick, Guid OrderId, int Owner, Guid ProducerId, int DefinitionId,
    string? Name, int Count) : RecordedEvent(Tick);

/// <summary>An order was paused or resumed.</summary>
public sealed record OrderPauseChangedEvent(int Tick, Guid OrderId, int Owner, bool Paused)
    : RecordedEvent(Tick);

/// <summary>An order disappeared, either finished or cancelled.</summary>
/// <param name="Reason"><c>completed</c> when nothing was left to produce, otherwise <c>cancelled</c>.</param>
public sealed record OrderRemovedEvent(int Tick, Guid OrderId, int Owner, int DefinitionId, string? Name,
    string Reason, int Completed, int Remaining, int PaidCost) : RecordedEvent(Tick);

/// <summary>A command reached the tick and was executed or rejected.</summary>
public sealed record CommandEvent(int Tick, int Player, uint Sequence, GameCommandKind Kind, bool Accepted,
    Guid? UnitId, Guid? TargetId, int? DefinitionId, int? Quantity, Point? DestinationTile) : RecordedEvent(Tick);

/// <summary>Damage one attacker dealt to one target within a sample interval.</summary>
/// <param name="Tick">The tick of the last hit.</param>
/// <param name="FirstTick">The tick of the first hit in the interval.</param>
/// <param name="AttackerTile">
/// The tile the attacker's position lay inside at the first hit, when the attacker still existed. The game traces
/// shots between these tiles (<c>LineOfSight.IsClear</c>), unlike the navigation cells of <see cref="DestroyedEvent"/>.
/// </param>
/// <param name="TargetTile">The tile the target's position lay inside at the first hit.</param>
public sealed record DamageEvent(int Tick, int FirstTick, Guid? AttackerId, int? AttackerOwner,
    int? AttackerDefinitionId, Guid TargetId, int TargetOwner, int TargetDefinitionId, int Amount, int Hits,
    Point? AttackerTile = null, Point? TargetTile = null)
    : RecordedEvent(Tick);

/// <summary>Damage destroyed an entity.</summary>
public sealed record DestroyedEvent(int Tick, Guid Id, string Kind, int Owner, int DefinitionId, string? Name,
    Point Tile, EntityDeathCause Cause, Guid? KillerId, int? KillerOwner, int? KillerDefinitionId)
    : RecordedEvent(Tick);

/// <summary>
/// The tanker route costs from a player's power stations, or its headquarters without one, to every oil source,
/// measured with the game's own path search when an extractor appeared or a power station became operational.
/// </summary>
/// <param name="Reason"><c>extractorPlaced</c> or <c>powerStationOperational</c>.</param>
/// <param name="ExtractorId">The extractor that appeared, for <c>extractorPlaced</c>.</param>
/// <param name="CostPerTile">The path cost of one straight tile, to convert costs into tiles.</param>
/// <param name="Origins">One cost list per power station or headquarters.</param>
public sealed record OilRouteCostsEvent(int Tick, int Owner, string Reason, Guid? ExtractorId, int CostPerTile,
    IReadOnlyList<OilRouteOrigin> Origins) : RecordedEvent(Tick);

/// <summary>The route costs from one power station or headquarters.</summary>
/// <param name="StationId">The power station, or <see langword="null"/> for the headquarters.</param>
/// <param name="Kind"><c>powerStation</c> or <c>headquarters</c>.</param>
/// <param name="Tile">The anchor tile of the building.</param>
/// <param name="Sources">The cost to every oil source.</param>
public sealed record OilRouteOrigin(Guid? StationId, string Kind, Point Tile, IReadOnlyList<OilSourceCost> Sources);

/// <summary>The route cost to one oil source.</summary>
/// <param name="PatchId">The oil source.</param>
/// <param name="Tile">The tile of the oil source.</param>
/// <param name="Cost">The cheapest tanker route cost to a tile next to the source, or <see langword="null"/> when unreachable.</param>
/// <param name="ExtractorId">The extractor standing on the source, or <see langword="null"/> when it is free.</param>
public sealed record OilSourceCost(Guid PatchId, Point Tile, int? Cost, Guid? ExtractorId);
