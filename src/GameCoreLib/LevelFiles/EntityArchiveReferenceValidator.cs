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
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Economy;
using GameCoreLib.Entity;

namespace GameCoreLib.LevelFiles;

/// <summary>Validates relationships and capacity across the complete entity set.</summary>
internal static class EntityArchiveReferenceValidator
{
    /// <summary>
    /// Validates the pylon an electric arc points at.
    /// </summary>
    /// <param name="pylon">The fence holding the arc.</param>
    /// <param name="arc">The arc to validate, when one stands.</param>
    /// <param name="entitiesById">All entities of the level keyed by identifier.</param>
    private static void ValidateFenceArc(
        Fence pylon,
        FenceArc? arc,
        IReadOnlyDictionary<Guid, GameEntity> entitiesById)
    {
        if (arc is null)
        {
            return;
        }

        if (arc.PartnerId == pylon.Id ||
            !entitiesById.TryGetValue(arc.PartnerId, out GameEntity? partner) ||
            partner is not Fence)
        {
            throw new InvalidDataException(
                $"Fence {pylon.Id} holds an arc towards the invalid pylon {arc.PartnerId}.");
        }
    }

    /// <summary>
    /// Validates target references held by towers, mobile actions, and occupied oil sources.
    /// </summary>
    /// <param name="entities">The entities that may contain target references.</param>
    /// <param name="entityIds">The identifiers available in the level.</param>
    internal static void ValidateEntityTargets(IEnumerable<GameEntity> entities, ISet<Guid> entityIds)
    {
        GameEntity[] entityArray = entities.ToArray();
        Dictionary<Guid, GameEntity> entitiesById = entityArray.ToDictionary(entity => entity.Id);
        HashSet<Guid> oilPatchIds = entityArray
            .OfType<OilPatch>()
            .Select(patch => patch.Id)
            .ToHashSet();
        ValidateTransportCapacity(entityArray);
        foreach (GameEntity entity in entityArray)
        {
            if (entity is MobileEntity { ContainerEntityId: Guid containerId } passenger)
            {
                if (containerId == passenger.Id ||
                    !entitiesById.TryGetValue(containerId, out GameEntity? container) ||
                    container is not MobileEntity carrier ||
                    carrier.OwnerId != passenger.OwnerId ||
                    carrier.IsLoaded)
                {
                    throw new InvalidDataException(
                        $"Mobile entity {passenger.Id} has an invalid container.");
                }
            }

            if (entity is MobileEntity { YieldingToEntityId: Guid rightOfWayId } yieldingUnit &&
                (rightOfWayId == yieldingUnit.Id ||
                 !entitiesById.TryGetValue(rightOfWayId, out GameEntity? rightOfWayUnit) ||
                 rightOfWayUnit is not MobileEntity))
            {
                throw new InvalidDataException(
                    $"Mobile entity {yieldingUnit.Id} gives way to an invalid unit.");
            }

            if (entity is Fence fence)
            {
                ValidateFenceArc(fence, fence.ArcToRight, entitiesById);
                ValidateFenceArc(fence, fence.ArcDown, entitiesById);
            }

            if (entity is Tower { OrderedTargetEntityId: Guid orderedTargetId } orderedTower &&
                (orderedTargetId == orderedTower.Id ||
                 !entitiesById.TryGetValue(orderedTargetId, out GameEntity? orderedTarget) ||
                 orderedTarget is not DamageableEntity))
            {
                throw new InvalidDataException(
                    $"Tower {orderedTower.Id} has an invalid ordered target {orderedTargetId}.");
            }

            Guid? target = entity switch
            {
                Tower tower => tower.TargetEntityId,
                MobileEntity mobile => mobile.TargetEntityId,
                OilPatch occupiedOilPatch => occupiedOilPatch.OccupyingExtractorId,
                _ => null,
            };
            if (target is not Guid targetEntityId)
            {
                continue;
            }

            if (targetEntityId == entity.Id)
            {
                throw new InvalidDataException($"Entity {entity.Id} must not target itself.");
            }

            if (!entityIds.Contains(targetEntityId))
            {
                throw new InvalidDataException(
                    $"Entity {entity.Id} references unknown target entity {targetEntityId}.");
            }

            if (entity is MobileEntity actionUnit)
            {
                bool isValidTarget = actionUnit.PendingActionKind switch
                {
                    UnitActionKind.DeployOilExtractor => oilPatchIds.Contains(targetEntityId),
                    UnitActionKind.Attack =>
                        entitiesById[targetEntityId] is DamageableEntity attackTarget &&
                        attackTarget.OwnerId != actionUnit.OwnerId,
                    UnitActionKind.RepairBuilding =>
                        entitiesById[targetEntityId] is StructureEntity repairTarget &&
                        BuildingRepairPolicy.CanRepair(actionUnit, actionUnit.OwnerId) &&
                        BuildingRepairPolicy.CanRepair(repairTarget, actionUnit.OwnerId) ||
                        entitiesById[targetEntityId] is TechBunker bunker &&
                        TechBunkerPolicy.CanEnter(actionUnit, bunker, actionUnit.OwnerId),
                    UnitActionKind.RepairUnit =>
                        PrototypeRepairSystem.IsRepairer(actionUnit) &&
                        PrototypeRepairSystem.CanBeRepaired(
                            entitiesById[targetEntityId],
                            actionUnit.OwnerId),
                    UnitActionKind.EnterTransport =>
                        entitiesById[targetEntityId] is MobileEntity transporter &&
                        transporter.OwnerId == actionUnit.OwnerId &&
                        TransportSystem.GetCapacity(transporter) > 0,
                    _ => false,
                };
                if (!isValidTarget)
                {
                    throw new InvalidDataException(
                        $"Mobile entity {actionUnit.Id} has an invalid action target.");
                }
            }

            if (entity is OilPatch oilSource &&
                (entitiesById[targetEntityId] is not StructureEntity extractor ||
                 !BuildingDefinitionCatalog.TryGet(
                     extractor.DefinitionId,
                     out BuildingDefinition? extractorDefinition) ||
                 !extractorDefinition.RequiresOilPatch ||
                 extractor.Position != extractorDefinition.Footprint.GetAnchorPosition(
                     oilSource.AnchorCell.X,
                     oilSource.AnchorCell.Y)))
            {
                throw new InvalidDataException(
                    $"Oil source {oilSource.Id} has an invalid occupying extractor.");
            }
        }

        foreach (Vehicle tanker in entityArray
            .OfType<Vehicle>()
            .Where(vehicle => vehicle.IsTanker && vehicle.TankerTargetEntityId.HasValue))
        {
            Guid targetId = tanker.TankerTargetEntityId!.Value;
            if (!entitiesById.TryGetValue(targetId, out GameEntity? target) ||
                target is not Building building ||
                building.OwnerId != tanker.OwnerId ||
                !IsCompatibleTankerTarget(tanker, building))
            {
                throw new InvalidDataException(
                    $"Tanker {tanker.Id} references invalid structure target {targetId}.");
            }
        }

        foreach (Vehicle tanker in entityArray
            .OfType<Vehicle>()
            .Where(vehicle => vehicle.IsTanker && vehicle.PendingTankerTargetEntityId.HasValue))
        {
            Guid targetId = tanker.PendingTankerTargetEntityId!.Value;
            if (!entitiesById.TryGetValue(targetId, out GameEntity? target) ||
                target is not Building building ||
                !TankerTargetPolicy.IsCompatible(tanker, building))
            {
                throw new InvalidDataException(
                    $"Tanker {tanker.Id} references invalid queued structure target {targetId}.");
            }
        }

        // A shuttle half may point at a structure that no longer exists, because a tanker only
        // notices the loss on its next idle tick. A structure that does exist must fit the role.
        foreach (Vehicle tanker in entityArray.OfType<Vehicle>().Where(vehicle => vehicle.IsTanker))
        {
            foreach ((Guid? structureId, bool powerStation) in new[]
            {
                (tanker.AutomaticOilExtractorId, false),
                (tanker.AutomaticPowerStationId, true),
            })
            {
                if (structureId is not Guid id ||
                    !entitiesById.TryGetValue(id, out GameEntity? shuttleHalf))
                {
                    continue;
                }

                if (shuttleHalf is not Building structure ||
                    structure.OwnerId != tanker.OwnerId ||
                    !TankerTargetPolicy.IsCompatible(tanker, structure) ||
                    TankerTargetPolicy.IsPowerStation(tanker, structure) != powerStation)
                {
                    throw new InvalidDataException(
                        $"Tanker {tanker.Id} references invalid shuttle structure {id}.");
                }
            }
        }

        if (entityArray
            .OfType<OilPatch>()
            .Where(oilPatch => oilPatch.OccupyingExtractorId.HasValue)
            .GroupBy(oilPatch => oilPatch.OccupyingExtractorId!.Value)
            .Any(group => group.Count() > 1))
        {
            throw new InvalidDataException("An oil extractor must not occupy multiple oil sources.");
        }
    }

    /// <summary>
    /// Gets whether a tanker state and faction match one reserved structure.
    /// </summary>
    /// <param name="tanker">The tanker containing the autonomous state.</param>
    /// <param name="building">The referenced structure.</param>
    /// <returns>Whether the structure definition matches the required role and faction.</returns>
    private static bool IsCompatibleTankerTarget(Vehicle tanker, Building building)
    {
        bool requiresPowerStation = tanker.RequiresPowerStationTarget;
        return TankerTargetPolicy.IsCompatible(tanker, building) &&
            TankerTargetPolicy.IsPowerStation(tanker, building) == requiresPowerStation;
    }

    /// <summary>
    /// Ensures that no transporter carries more than it has room for, and that only a
    /// transporter waits to unload.
    /// </summary>
    /// <param name="entities">The entities of the restored map.</param>
    /// <remarks>
    /// The state is rejected rather than repaired, exactly as a prototype configuration word
    /// that does not fit its chassis is rejected: a saved game that overloads a transporter is
    /// not a saved game this simulation produced.
    /// </remarks>
    private static void ValidateTransportCapacity(IReadOnlyList<GameEntity> entities)
    {
        Dictionary<Guid, int> usedPlaces = [];
        foreach (GameEntity entity in entities)
        {
            if (entity is MobileEntity { ContainerEntityId: Guid containerId } passenger)
            {
                usedPlaces[containerId] = usedPlaces.GetValueOrDefault(containerId) +
                    TransportSystem.GetTransportCost(passenger);
            }
        }

        foreach (GameEntity entity in entities)
        {
            if (entity is not MobileEntity transporter)
            {
                continue;
            }

            int capacity = TransportSystem.GetCapacity(transporter);
            if (usedPlaces.TryGetValue(transporter.Id, out int used) && used > capacity)
            {
                throw new InvalidDataException(
                    $"Mobile entity {transporter.Id} carries more than it has room for.");
            }

            if (transporter.IsUnloadRequested && capacity == 0)
            {
                throw new InvalidDataException(
                    $"Mobile entity {transporter.Id} waits to unload without being a transporter.");
            }
        }
    }
}
