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
using GameCoreLib.Map;

namespace GameCoreLib.Multiplayer;

/// <summary>
/// Clears entity references that no longer address a usable entity.
/// </summary>
/// <remarks>
/// Destruction and recycling remove an entity while other entities may still point at it for
/// the rest of the tick. Those references are harmless for the simulation, which drops them on
/// the next idle tick of the holder, but they used to reach the snapshot validator and end the
/// match. The sanitizer removes them at a defined point instead, so the state that leaves a
/// tick never carries a reference into nothing.
///
/// Every repair is derived only from the entity set itself and applies in a fixed order, so all
/// peers of a lockstep match produce the same result and the state hash stays comparable.
/// </remarks>
public static class EntityReferenceSanitizer
{
    /// <summary>
    /// Repairs every dangling reference held by the entities of one map.
    /// </summary>
    /// <param name="map">The map whose entities are repaired in place.</param>
    /// <returns>The number of repaired references.</returns>
    public static int Sanitize(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return Sanitize(map.Entities);
    }

    /// <summary>
    /// Repairs every dangling reference held by one entity set.
    /// </summary>
    /// <param name="entities">The entities repaired in place.</param>
    /// <returns>The number of repaired references.</returns>
    /// <remarks>
    /// This runs inside every simulation tick, so it walks the entities once and orders nothing.
    /// Each repair below decides about a single entity and is therefore independent of the order
    /// entities arrive in, which matters because a peer restored from a snapshot holds them in a
    /// different order than one that has been running all along. The single rule that does need
    /// a canonical order, the duplicate oil-source occupancy, orders only the few entities it
    /// actually concerns.
    /// </remarks>
    public static int Sanitize(IReadOnlyList<GameEntity> entities)
    {
        ArgumentNullException.ThrowIfNull(entities);
        var entitiesById = new Dictionary<Guid, GameEntity>(entities.Count);
        foreach (GameEntity entity in entities)
        {
            entitiesById[entity.Id] = entity;
        }

        int repairs = 0;
        List<OilPatch>? occupiedOilPatches = null;
        foreach (GameEntity entity in entities)
        {
            repairs += SanitizeEntity(entity, entitiesById);
            if (entity is OilPatch { OccupyingExtractorId: not null } occupied)
            {
                (occupiedOilPatches ??= []).Add(occupied);
            }
        }

        return repairs + ResolveDuplicateOccupancy(occupiedOilPatches);
    }

    /// <summary>
    /// Leaves one extractor recorded on a single oil source and releases the others.
    /// </summary>
    /// <param name="occupiedOilPatches">The oil sources that still name an extractor.</param>
    /// <returns>The number of released oil sources.</returns>
    /// <remarks>
    /// The oil source with the lowest identifier keeps the extractor. The rule only has to be
    /// the same on every peer, because each of them performs this repair on its own copy.
    /// </remarks>
    private static int ResolveDuplicateOccupancy(List<OilPatch>? occupiedOilPatches)
    {
        if (occupiedOilPatches is null || occupiedOilPatches.Count < 2)
        {
            return 0;
        }

        int repairs = 0;
        foreach (IGrouping<Guid, OilPatch> group in occupiedOilPatches
            .GroupBy(oilPatch => oilPatch.OccupyingExtractorId!.Value)
            .Where(group => group.Count() > 1))
        {
            foreach (OilPatch surplus in group.OrderBy(oilPatch => oilPatch.Id).Skip(1))
            {
                surplus.RestoreOccupancy(null);
                repairs++;
            }
        }

        return repairs;
    }

    /// <summary>
    /// Repairs the references of one entity.
    /// </summary>
    /// <param name="entity">The entity to repair.</param>
    /// <param name="entitiesById">Every entity of the map indexed by identifier.</param>
    /// <returns>The number of repaired references.</returns>
    private static int SanitizeEntity(
        GameEntity entity,
        IReadOnlyDictionary<Guid, GameEntity> entitiesById)
    {
        int repairs = 0;
        switch (entity)
        {
            case Fence fence:
                repairs += SanitizeFence(fence, entitiesById);
                break;

            case Tower tower:
                if (tower.TargetEntityId is not null &&
                    !Exists<GameEntity>(tower.TargetEntityId, tower, entitiesById))
                {
                    tower.TargetEntityId = null;
                    repairs++;
                }

                if (tower.OrderedTargetEntityId is not null &&
                    !Exists<DamageableEntity>(tower.OrderedTargetEntityId, tower, entitiesById))
                {
                    tower.ClearAttackOrder();
                    repairs++;
                }
                break;

            case OilPatch oilPatch:
                repairs += SanitizeOilPatch(oilPatch, entitiesById);
                break;
        }

        if (entity is MobileEntity mobile)
        {
            repairs += SanitizeMobileEntity(mobile, entitiesById);
        }

        if (entity is Vehicle { IsTanker: true } tanker)
        {
            repairs += SanitizeTanker(tanker, entitiesById);
        }

        if (entity is Vehicle vehicle)
        {
            repairs += SanitizeRepairBayOrder(vehicle, entitiesById);
        }

        return repairs;
    }

    /// <summary>
    /// Drops both arcs of a pylon whose partner vanished.
    /// </summary>
    /// <param name="fence">The pylon holding the arcs.</param>
    /// <param name="entitiesById">Every entity of the map indexed by identifier.</param>
    /// <returns>The number of repaired references.</returns>
    private static int SanitizeFence(Fence fence, IReadOnlyDictionary<Guid, GameEntity> entitiesById)
    {
        int repairs = 0;
        if (fence.ArcToRight is FenceArc right && !Exists<Fence>(right.PartnerId, fence, entitiesById))
        {
            fence.ArcToRight = null;
            repairs++;
        }

        if (fence.ArcDown is FenceArc down && !Exists<Fence>(down.PartnerId, fence, entitiesById))
        {
            fence.ArcDown = null;
            repairs++;
        }

        return repairs;
    }

    /// <summary>
    /// Releases an oil source whose extractor no longer exists.
    /// </summary>
    /// <param name="oilPatch">The oil source to repair.</param>
    /// <param name="entitiesById">Every entity of the map indexed by identifier.</param>
    /// <returns>The number of repaired references.</returns>
    private static int SanitizeOilPatch(
        OilPatch oilPatch,
        IReadOnlyDictionary<Guid, GameEntity> entitiesById)
    {
        if (oilPatch.OccupyingExtractorId is not Guid extractorId ||
            Exists<StructureEntity>(extractorId, oilPatch, entitiesById))
        {
            return 0;
        }

        oilPatch.RestoreOccupancy(null);
        return 1;
    }

    /// <summary>
    /// Drops the transport, the entity-targeted action, and the giving way of a unit whose
    /// reference vanished.
    /// </summary>
    /// <param name="mobile">The unit to repair.</param>
    /// <param name="entitiesById">Every entity of the map indexed by identifier.</param>
    /// <returns>The number of repaired references.</returns>
    private static int SanitizeMobileEntity(
        MobileEntity mobile,
        IReadOnlyDictionary<Guid, GameEntity> entitiesById)
    {
        int repairs = 0;
        if (mobile.ContainerEntityId is Guid containerId &&
            !Exists<MobileEntity>(containerId, mobile, entitiesById))
        {
            mobile.SetContainerEntityId(null);
            repairs++;
        }

        if (mobile.TargetEntityId is Guid targetId &&
            !Exists<GameEntity>(targetId, mobile, entitiesById))
        {
            if (mobile is Aircraft { Sortie: not null })
            {
                mobile.EndAttack();
            }
            else
            {
                mobile.ClearPendingAction();
            }

            repairs++;
        }

        if (mobile.YieldingToEntityId is Guid rightOfWayId &&
            !Exists<MobileEntity>(rightOfWayId, mobile, entitiesById))
        {
            mobile.EndYielding();
            repairs++;
        }

        return repairs;
    }

    /// <summary>
    /// Drops the route and the shuttle halves of a tanker whose structure vanished.
    /// </summary>
    /// <param name="tanker">The tanker to repair.</param>
    /// <param name="entitiesById">Every entity of the map indexed by identifier.</param>
    /// <returns>The number of repaired references.</returns>
    /// <remarks>
    /// A missing current or queued target ends the running leg, because a tanker cannot travel
    /// to a structure that is gone. A missing shuttle half only clears that half: the tanker
    /// keeps the other one and the route planner completes the pair on its next idle tick.
    /// </remarks>
    private static int SanitizeTanker(
        Vehicle tanker,
        IReadOnlyDictionary<Guid, GameEntity> entitiesById)
    {
        int repairs = 0;
        if (tanker.TankerTargetEntityId is Guid targetId &&
                !Exists<Building>(targetId, tanker, entitiesById) ||
            tanker.PendingTankerTargetEntityId is Guid pendingId &&
                !Exists<Building>(pendingId, tanker, entitiesById))
        {
            tanker.ResetTankerAutomation();
            repairs++;
        }

        bool oilExtractorLost = tanker.AutomaticOilExtractorId is Guid oilExtractorId &&
            !Exists<Building>(oilExtractorId, tanker, entitiesById);
        bool powerStationLost = tanker.AutomaticPowerStationId is Guid powerStationId &&
            !Exists<Building>(powerStationId, tanker, entitiesById);
        if (oilExtractorLost || powerStationLost)
        {
            tanker.AssignTankerShuttle(
                oilExtractorLost ? null : tanker.AutomaticOilExtractorId,
                powerStationLost ? null : tanker.AutomaticPowerStationId);
            repairs++;
        }

        return repairs;
    }

    /// <summary>
    /// Ends a repair order whose repair bay is gone.
    /// </summary>
    /// <param name="vehicle">The vehicle holding the order.</param>
    /// <param name="entitiesById">Every entity of the map indexed by identifier.</param>
    /// <returns>The number of repaired references.</returns>
    /// <remarks>
    /// The vehicle is not inside the building any more, because a removed building no longer
    /// blocks its cells. Ending the order therefore leaves it where it stands.
    /// </remarks>
    private static int SanitizeRepairBayOrder(
        Vehicle vehicle,
        IReadOnlyDictionary<Guid, GameEntity> entitiesById)
    {
        if (vehicle.RepairBayEntityId is not Guid repairBayId ||
            Exists<Building>(repairBayId, vehicle, entitiesById))
        {
            return 0;
        }

        vehicle.ResetRepairBay();
        return 1;
    }

    /// <summary>
    /// Gets whether one reference addresses a different entity of the required runtime type.
    /// </summary>
    /// <typeparam name="TEntity">The type the referenced entity must have.</typeparam>
    /// <param name="referencedId">The referenced identifier, when present.</param>
    /// <param name="holder">The entity holding the reference.</param>
    /// <param name="entitiesById">Every entity of the map indexed by identifier.</param>
    /// <returns>Whether the reference is usable.</returns>
    private static bool Exists<TEntity>(
        Guid? referencedId,
        GameEntity holder,
        IReadOnlyDictionary<Guid, GameEntity> entitiesById)
        where TEntity : GameEntity =>
        referencedId is Guid id &&
        id != holder.Id &&
        entitiesById.TryGetValue(id, out GameEntity? referenced) &&
        referenced is TEntity;
}
