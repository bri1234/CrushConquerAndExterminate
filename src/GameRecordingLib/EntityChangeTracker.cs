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
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameRecordingLib.Records;
using Microsoft.Xna.Framework;

namespace GameRecordingLib;

/// <summary>
/// Compares the recorded entities after every tick with the previous tick and reports changes.
/// </summary>
/// <remarks>
/// Everything this tracker reports can be read from the state, so the simulation needs no hook
/// for it: appearance and disappearance, structure lifecycle, owner changes, tanker states and
/// assignments, and completed oil deliveries.
/// </remarks>
internal sealed class EntityChangeTracker
{
    private readonly Dictionary<Guid, TrackedEntity> _entities = [];
    private readonly List<Guid> _removed = [];

    /// <summary>The facts of one entity at the end of the previous tick.</summary>
    private sealed class TrackedEntity
    {
        /// <summary>Gets or sets the entity class name.</summary>
        public required string Kind { get; set; }

        /// <summary>Gets or sets the owning player slot.</summary>
        public int Owner { get; set; }

        /// <summary>Gets or sets the structure or unit definition.</summary>
        public int DefinitionId { get; set; }

        /// <summary>Gets or sets the last tile.</summary>
        public Point Tile { get; set; }

        /// <summary>Gets or sets the structure lifecycle state, when the entity is a structure.</summary>
        public StructureState? State { get; set; }

        /// <summary>Gets or sets the tanker state, when the entity is a tanker.</summary>
        public TankerState? TankerState { get; set; }

        /// <summary>Gets or sets the tanker load.</summary>
        public int TankContent { get; set; }

        /// <summary>Gets or sets the assigned extractor of a tanker.</summary>
        public Guid? ExtractorId { get; set; }

        /// <summary>Gets or sets the assigned power station of a tanker.</summary>
        public Guid? StationId { get; set; }

        /// <summary>Gets or sets the tanker load when unloading began.</summary>
        public int ContentAtUnloadStart { get; set; }

        /// <summary>Gets or sets the power station a tanker unloads at.</summary>
        public Guid? UnloadStationId { get; set; }

        /// <summary>Gets or sets the tick in which the entity was last seen.</summary>
        public int LastSeenTick { get; set; }
    }

    /// <summary>Registers the entities of the first tick without reporting them.</summary>
    /// <param name="map">The map of the prepared match.</param>
    /// <param name="tick">The current tick.</param>
    internal void Initialize(GameMap map, int tick)
    {
        _entities.Clear();
        foreach (GameEntity entity in map.Entities)
        {
            if (EntityFacts.IsRecorded(entity))
            {
                _entities.Add(entity.Id, Track(entity, tick));
            }
        }
    }

    /// <summary>Compares the map with the previous tick and writes every change.</summary>
    /// <param name="map">The map after the applied tick.</param>
    /// <param name="tick">The applied tick.</param>
    /// <param name="events">The receiver of the change events.</param>
    internal void Update(GameMap map, int tick, Action<RecordedEvent> events)
    {
        foreach (GameEntity entity in map.Entities)
        {
            if (!EntityFacts.IsRecorded(entity))
            {
                continue;
            }

            if (!_entities.TryGetValue(entity.Id, out TrackedEntity? tracked))
            {
                tracked = Track(entity, tick);
                _entities.Add(entity.Id, tracked);
                events(new EntityCreatedEvent(tick, entity.Id, tracked.Kind, tracked.Owner, tracked.DefinitionId,
                    EntityFacts.Name(tracked.DefinitionId), tracked.Tile));
                continue;
            }

            Compare(entity, tracked, tick, events);
        }

        _removed.Clear();
        foreach ((Guid id, TrackedEntity tracked) in _entities)
        {
            if (tracked.LastSeenTick != tick)
            {
                _removed.Add(id);
                events(new EntityRemovedEvent(tick, id, tracked.Kind, tracked.Owner, tracked.DefinitionId,
                    EntityFacts.Name(tracked.DefinitionId), tracked.Tile, tracked.State));
            }
        }

        foreach (Guid id in _removed)
        {
            _entities.Remove(id);
        }
    }

    /// <summary>Reports the differences of one entity and stores its new facts.</summary>
    /// <param name="entity">The entity after the tick.</param>
    /// <param name="tracked">Its facts after the previous tick.</param>
    /// <param name="tick">The applied tick.</param>
    /// <param name="events">The receiver of the change events.</param>
    private static void Compare(GameEntity entity, TrackedEntity tracked, int tick, Action<RecordedEvent> events)
    {
        tracked.LastSeenTick = tick;
        tracked.Tile = EntityFacts.Tile(entity);
        string kind = EntityFacts.Kind(entity);
        int definitionId = EntityFacts.DefinitionId(entity);
        if (kind != tracked.Kind || definitionId != tracked.DefinitionId)
        {
            events(new EntityTransformedEvent(tick, entity.Id, entity.OwnerId, tracked.Kind, tracked.DefinitionId,
                kind, definitionId, EntityFacts.Name(definitionId), tracked.Tile));
            tracked.Kind = kind;
            tracked.DefinitionId = definitionId;
            tracked.State = (entity as StructureEntity)?.State;
        }

        if (entity.OwnerId != tracked.Owner)
        {
            events(new OwnerChangedEvent(tick, entity.Id, tracked.Kind, tracked.DefinitionId, tracked.Owner,
                entity.OwnerId));
            tracked.Owner = entity.OwnerId;
        }

        if (entity is StructureEntity structure && tracked.State is StructureState previous &&
            structure.State != previous)
        {
            events(new StructureStateChangedEvent(tick, entity.Id, tracked.Owner, tracked.DefinitionId,
                EntityFacts.Name(tracked.DefinitionId), tracked.Tile, previous, structure.State));
            tracked.State = structure.State;
        }

        if (entity is Vehicle { IsTanker: true } tanker)
        {
            CompareTanker(tanker, tracked, tick, events);
        }
    }

    /// <summary>Reports tanker state changes, reassignments, and completed deliveries.</summary>
    /// <param name="tanker">The tanker after the tick.</param>
    /// <param name="tracked">Its facts after the previous tick.</param>
    /// <param name="tick">The applied tick.</param>
    /// <param name="events">The receiver of the change events.</param>
    private static void CompareTanker(Vehicle tanker, TrackedEntity tracked, int tick, Action<RecordedEvent> events)
    {
        if (tanker.AutomaticOilExtractorId != tracked.ExtractorId ||
            tanker.AutomaticPowerStationId != tracked.StationId)
        {
            events(new TankerAssignedEvent(tick, tanker.Id, tracked.Owner, tanker.AutomaticOilExtractorId,
                tanker.AutomaticPowerStationId, tracked.ExtractorId, tracked.StationId, tanker.TankContent,
                tanker.TankerState));
        }

        if (tanker.TankerState != tracked.TankerState)
        {
            TankerState previous = tracked.TankerState ?? tanker.TankerState;
            if (tanker.TankerState == TankerState.Unloading)
            {
                // The load before this tick is the load the tanker brought, even when the first
                // payment already happened in the tick it started unloading.
                tracked.ContentAtUnloadStart = tracked.TankContent;
                tracked.UnloadStationId = tanker.TankerTargetEntityId ?? tanker.AutomaticPowerStationId;
            }
            else if (previous == TankerState.Unloading)
            {
                events(new OilDeliveredEvent(tick, tanker.Id, tracked.Owner, tracked.UnloadStationId,
                    tracked.ExtractorId, tracked.ContentAtUnloadStart - tanker.TankContent));
            }

            events(new TankerStateChangedEvent(tick, tanker.Id, tracked.Owner, previous, tanker.TankerState,
                tanker.TankContent, tanker.AutomaticOilExtractorId, tanker.AutomaticPowerStationId, tracked.Tile));
        }

        tracked.TankerState = tanker.TankerState;
        tracked.TankContent = tanker.TankContent;
        tracked.ExtractorId = tanker.AutomaticOilExtractorId;
        tracked.StationId = tanker.AutomaticPowerStationId;
    }

    /// <summary>Captures the facts of a newly seen entity.</summary>
    /// <param name="entity">The entity.</param>
    /// <param name="tick">The tick in which it was seen.</param>
    /// <returns>The tracked facts.</returns>
    private static TrackedEntity Track(GameEntity entity, int tick)
    {
        var tracked = new TrackedEntity
        {
            Kind = EntityFacts.Kind(entity),
            Owner = entity.OwnerId,
            DefinitionId = EntityFacts.DefinitionId(entity),
            Tile = EntityFacts.Tile(entity),
            State = (entity as StructureEntity)?.State,
            LastSeenTick = tick,
        };
        if (entity is Vehicle { IsTanker: true } tanker)
        {
            tracked.TankerState = tanker.TankerState;
            tracked.TankContent = tanker.TankContent;
            tracked.ExtractorId = tanker.AutomaticOilExtractorId;
            tracked.StationId = tanker.AutomaticPowerStationId;
        }

        return tracked;
    }
}
