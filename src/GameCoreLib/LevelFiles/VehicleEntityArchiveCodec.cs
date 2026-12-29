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
using GameCoreLib.LevelFiles.Documents;
using static GameCoreLib.LevelFiles.CommonEntityArchiveCodec;

namespace GameCoreLib.LevelFiles;

/// <summary>Maps and validates tanker automation and vehicle repair-bay state.</summary>
internal static class VehicleEntityArchiveCodec
{
    /// <summary>Validates the persisted tanker state.</summary>
    internal static void ValidateTankerState(Vehicle vehicle)
    {
        if ((uint)vehicle.TankContent > Vehicle.MaximumTankerContent ||
             !vehicle.IsTanker &&
             (vehicle.TankContent != 0 ||
              vehicle.TankerControlMode != TankerControlMode.Automatic ||
              vehicle.TankerState != TankerState.Idle ||
              vehicle.TankerTargetEntityId is not null ||
              vehicle.AutomaticOilExtractorId is not null ||
              vehicle.AutomaticPowerStationId is not null ||
              vehicle.TankerQueueTicket != 0 ||
              vehicle.PendingTankerTargetEntityId is not null ||
              vehicle.PendingTankerDestination is not null ||
              vehicle.TankerOilConversionFactor != 0 ||
              vehicle.TankerConversionRemainder != 0 ||
              vehicle.TankerLoadingDelaySteps != 0 ||
              vehicle.TankerUnloadResources != 0) ||
             vehicle.IsTanker &&
             (!Enum.IsDefined(vehicle.TankerControlMode) ||
              !Enum.IsDefined(vehicle.TankerState) ||
              vehicle.TankerTargetEntityId == Guid.Empty ||
              vehicle.AutomaticOilExtractorId == Guid.Empty ||
              vehicle.AutomaticPowerStationId == Guid.Empty ||
              vehicle.TankerQueueTicket < 0 ||
              vehicle.TankerQueueTicket > 0 && vehicle.TankerTargetEntityId is null ||
              vehicle.PendingTankerTargetEntityId == Guid.Empty ||
              (vehicle.PendingTankerTargetEntityId.HasValue ||
               vehicle.PendingTankerDestination.HasValue) && !vehicle.IsDockingAtStructure ||
              vehicle.PendingTankerTargetEntityId.HasValue &&
              vehicle.PendingTankerDestination.HasValue ||
              vehicle.TankerConversionRemainder < 0 ||
              (uint)vehicle.TankerLoadingDelaySteps > Economy.TankerTiming.LoadingDelaySteps ||
              vehicle.TankerState != TankerState.Loading && vehicle.TankerLoadingDelaySteps != 0 ||
              vehicle.TankerState == TankerState.Loading && vehicle.TankContent >= Vehicle.MaximumTankerContent ||
              vehicle.TankerState == TankerState.Unloading &&
              (vehicle.TankerOilConversionFactor <= 0 ||
               vehicle.TankerConversionRemainder >= vehicle.TankerOilConversionFactor ||
               vehicle.TankerUnloadResources <= 0 ||
               vehicle.TankerUnloadResources != Economy.OilConversion.Convert(vehicle.TankContent,
                   vehicle.TankerOilConversionFactor, vehicle.TankerConversionRemainder).Resources) ||
              vehicle.TankerState != TankerState.Unloading &&
              (vehicle.TankerOilConversionFactor != 0 ||
               vehicle.TankerConversionRemainder != 0 ||
               vehicle.TankerUnloadResources != 0)))
        {
            throw new InvalidDataException("The vehicle tanker state is invalid.");
        }
    }

    /// <summary>Validates the persisted repair-bay state.</summary>
    internal static void ValidateRepairBayState(Vehicle repairing)
    {
        if (!Enum.IsDefined(repairing.RepairBayState) ||
             repairing.RepairBayEntityId == Guid.Empty ||
             repairing.RepairBayQueueTicket < 0 ||
             (uint)repairing.RepairAccumulator >= Vehicle.RepairAccumulatorScale ||
             (repairing.RepairBayState == RepairBayState.None &&
              (repairing.RepairBayEntityId is not null ||
               repairing.RepairBayOriginCell is not null ||
               repairing.RepairBayQueueTicket != 0 ||
               repairing.RepairAccumulator != 0 ||
               repairing.IsRepairBayOrderCancelled ||
               repairing.PendingRepairBayDestination is not null)) ||
             (repairing.RepairBayState != RepairBayState.None &&
              repairing.RepairBayState != RepairBayState.ReturningToOrigin &&
              repairing.RepairBayEntityId is null) ||
             (repairing.RepairBayQueueTicket > 0 && repairing.RepairBayEntityId is null) ||
             (repairing.PendingRepairBayDestination is not null &&
              !repairing.IsRepairBayOrderCancelled) ||
             (repairing.IsRepairBayOrderCancelled && !repairing.IsDockingAtRepairBay))
        {
            throw new InvalidDataException("The vehicle repair-bay state is invalid.");
        }
    }

    /// <summary>
    /// Restores tanker-specific vehicle content and rejects it on ordinary vehicles.
    /// </summary>
    /// <param name="vehicle">The vehicle being reconstructed.</param>
    /// <param name="document">The document containing optional tanker state.</param>
    internal static void RestoreVehicleState(Vehicle vehicle, EntityDocument document)
    {
        RestoreRepairBayOrder(vehicle, document);
        if (vehicle.IsTanker)
        {
            if (document.TankContent is not int tankContent ||
              (uint)tankContent > Vehicle.MaximumTankerContent ||
              document.TankerControlMode is not TankerControlMode tankerControlMode ||
              document.TankerState is not TankerState tankerState ||
              document.TankerOilConversionFactor is not int oilConversionFactor ||
              document.TankerConversionRemainder is not int conversionRemainder ||
              document.TankerLoadingDelaySteps is not int loadingDelaySteps ||
              document.TankerUnloadResources is not int unloadResources ||
              document.TankerQueueTicket is not int queueTicket ||
              document.OilContent is not null ||
              document.IsOilUnlimited is not null ||
              document.IsBurning is not null ||
              document.BurnCooldownTicks is not null)
            {
                throw new InvalidDataException(
                    "A tanker vehicle must contain valid tank content.");
            }

            vehicle.RestoreTankContent(tankContent);
            try
            {
                FixedVector2? pendingDestination = document.PendingTankerDestination is null
                    ? null
                    : GetVector(document.PendingTankerDestination, "pending tanker destination");
                vehicle.RestoreTankerAutomation(
                    tankerControlMode,
                    tankerState,
                    document.TankerTargetEntityId,
                    document.AutomaticOilExtractorId,
                    document.AutomaticPowerStationId,
                    queueTicket,
                    document.PendingTankerTargetEntityId,
                    pendingDestination,
                    oilConversionFactor,
                    conversionRemainder,
                    loadingDelaySteps,
                    unloadResources);
            }
            catch (ArgumentException exception)
            {
                throw new InvalidDataException("A tanker vehicle contains invalid automation state.", exception);
            }

            return;
        }

        RequireAbsentVehicleState(document, "non-tanker vehicle");
    }

    /// <summary>
    /// Restores the repair-bay order of one vehicle, if the document carries one.
    /// </summary>
    /// <param name="vehicle">The vehicle being reconstructed.</param>
    /// <param name="document">The document containing the optional repair-bay order.</param>
    private static void RestoreRepairBayOrder(Vehicle vehicle, EntityDocument document)
    {
        if (document.RepairBay is not RepairBayDocument repairBay)
        {
            return;
        }

        if (!Enum.IsDefined(repairBay.State) ||
            repairBay.State == RepairBayState.None ||
            repairBay.OriginCellColumn is null != (repairBay.OriginCellRow is null))
        {
            throw new InvalidDataException("A vehicle contains an invalid repair-bay order.");
        }

        Point? originCell = repairBay.OriginCellColumn is int column &&
            repairBay.OriginCellRow is int row
            ? new Point(column, row)
            : null;
        try
        {
            vehicle.RestoreRepairBayState(
              repairBay.State,
              repairBay.RepairBayEntityId,
              originCell,
              repairBay.QueueTicket,
              repairBay.RepairAccumulator,
              repairBay.IsOrderCancelled,
              repairBay.PendingDestination is null
                  ? null
                  : GetVector(repairBay.PendingDestination, "pending repair-bay destination"));
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException(
              "A vehicle contains an invalid repair-bay order.",
              exception);
        }
    }

    /// <summary>
    /// Ensures that a non-tanker entity contains no tanker-specific state.
    /// </summary>
    /// <param name="document">The entity document to validate.</param>
    /// <param name="entityName">The entity name used in validation errors.</param>
    internal static void RequireAbsentVehicleState(EntityDocument document, string entityName)
    {
        if (document.TankContent is not null ||
            document.TankerControlMode is not null ||
            document.TankerState is not null ||
            document.TankerTargetEntityId is not null ||
            document.PendingTankerTargetEntityId is not null ||
            document.PendingTankerDestination is not null ||
            document.TankerOilConversionFactor is not null ||
            document.TankerConversionRemainder is not null ||
            document.TankerLoadingDelaySteps is not null ||
            document.TankerUnloadResources is not null ||
            document.AutomaticOilExtractorId is not null ||
            document.AutomaticPowerStationId is not null ||
            document.TankerQueueTicket is not null ||
            document.OilContent is not null ||
            document.IsOilUnlimited is not null ||
            document.IsBurning is not null ||
            document.BurnCooldownTicks is not null)
        {
            throw new InvalidDataException(
              $"A {entityName} must not contain tanker content.");
        }
    }

    /// <summary>Writes optional repair-bay state and the complete tanker state.</summary>
    internal static void WriteState(Vehicle entity, EntityDocument document)
    {
        if (entity is Vehicle { RepairBayState: not RepairBayState.None } repairing)
        {
            document.RepairBay = new RepairBayDocument
            {
                State = repairing.RepairBayState,
                RepairBayEntityId = repairing.RepairBayEntityId,
                OriginCellColumn = repairing.RepairBayOriginCell?.X,
                OriginCellRow = repairing.RepairBayOriginCell?.Y,
                QueueTicket = repairing.RepairBayQueueTicket,
                RepairAccumulator = repairing.RepairAccumulator,
                IsOrderCancelled = repairing.IsRepairBayOrderCancelled,
                PendingDestination =
                  repairing.PendingRepairBayDestination is FixedVector2 pendingDestination
                      ? VectorDocument.FromVector(pendingDestination)
                      : null,
            };
        }

        if (entity is Vehicle { IsTanker: true } tanker)
        {
            document.TankContent = tanker.TankContent;
            document.TankerControlMode = tanker.TankerControlMode;
            document.TankerState = tanker.TankerState;
            document.TankerTargetEntityId = tanker.TankerTargetEntityId;
            document.AutomaticOilExtractorId = tanker.AutomaticOilExtractorId;
            document.AutomaticPowerStationId = tanker.AutomaticPowerStationId;
            document.TankerQueueTicket = tanker.TankerQueueTicket;
            document.PendingTankerTargetEntityId = tanker.PendingTankerTargetEntityId;
            document.PendingTankerDestination = tanker.PendingTankerDestination is FixedVector2 destination
              ? VectorDocument.FromVector(destination)
              : null;
            document.TankerOilConversionFactor = tanker.TankerOilConversionFactor;
            document.TankerConversionRemainder = tanker.TankerConversionRemainder;
            document.TankerLoadingDelaySteps = tanker.TankerLoadingDelaySteps;
            document.TankerUnloadResources = tanker.TankerUnloadResources;
        }
    }
}
