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
using GameCoreLib.Combat;
using GameCoreLib.Combat.Destruction;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Production;
using static GameCoreLib.LevelFiles.CommonEntityArchiveCodec;

namespace GameCoreLib.LevelFiles;

/// <summary>Reads, writes, and validates infantry, vehicles, and aircraft with shared movement state.</summary>
internal static class MobileEntityArchiveCodec
{
    private const int MaximumNavigationPathLength = 100_000;

    /// <summary>Validates the persisted mobile state.</summary>
    private static void ValidateMobileState(MobileEntity mobileEntity)
    {
        if (mobileEntity.DefinitionId < 0 ||
             (uint)mobileEntity.ArmorUpgradeLevel > UpgradeEffectResolver.MaximumUpgradeLevel ||
             (uint)mobileEntity.PrototypeConfigurationWord > ushort.MaxValue ||
             mobileEntity.BlockedMovementTicks < 0 ||
             mobileEntity.YieldingToEntityId == Guid.Empty ||
             mobileEntity.YieldingToEntityId == mobileEntity.Id ||
             mobileEntity.NavigationPath.Count > MaximumNavigationPathLength ||
             mobileEntity.ContainerEntityId == Guid.Empty ||
             mobileEntity.IsDormant && (mobileEntity.PendingActionKind is not null ||
                 mobileEntity.IsLoaded || mobileEntity.IsPreparingSuicide || mobileEntity.LeavingProducerTicks > 0 ||
                 mobileEntity.Position != mobileEntity.Destination || mobileEntity.Velocity != FixedVector2.Zero ||
                 mobileEntity.NavigationPath.Count > 0 || mobileEntity.RouteWaypoints.Count > 0) ||
             mobileEntity.SuicidePreparationElapsedTicks < -1 ||
             (mobileEntity.IsPreparingSuicide != (mobileEntity.SuicideWeaponId >= 0) ||
              mobileEntity.IsPreparingSuicide != mobileEntity.SuicideTargetPosition.HasValue) ||
             mobileEntity.IsPreparingSuicide &&
             (!SuicidePreparationCatalog.Contains(mobileEntity.DefinitionId) ||
              !WeaponCatalog.TryGet(mobileEntity.SuicideWeaponId, out WeaponDefinition? suicideWeapon) ||
              suicideWeapon.Kind != ProjectileKind.SelfDestruct ||
              mobileEntity.SuicidePreparationElapsedTicks >
                  SuicidePreparationCatalog.Get(mobileEntity.DefinitionId).DurationTicks) ||
             // An action targets an entity or, for a forced attack, a point; never both.
             mobileEntity.PendingActionKind.HasValue !=
                 (mobileEntity.TargetEntityId.HasValue ^
                  mobileEntity.AttackGroundPosition.HasValue) ||
             (mobileEntity.AttackGroundPosition.HasValue &&
              mobileEntity.PendingActionKind != UnitActionKind.Attack) ||
             (mobileEntity.RepairEntryOrigin.HasValue &&
              mobileEntity.PendingActionKind != UnitActionKind.RepairBuilding) ||
             (mobileEntity.PendingActionKind is UnitActionKind actionKind &&
              !Enum.IsDefined(actionKind)) ||
             mobileEntity.TargetEntityId == Guid.Empty)
        {
            throw new InvalidDataException("The mobile entity production state is invalid.");
        }
    }

    /// <summary>Validates movement, actions, and vehicle-specific state.</summary>
    internal static void ValidateState(MobileEntity entity)
    {
        ValidateMobileState(entity);
        if (entity is Vehicle vehicle)
        {
            VehicleEntityArchiveCodec.ValidateTankerState(vehicle);
            VehicleEntityArchiveCodec.ValidateRepairBayState(vehicle);
        }
    }

    /// <summary>
    /// Restores movement destination and velocity on a mobile entity.
    /// </summary>
    /// <param name="entity">The mobile entity being reconstructed.</param>
    /// <param name="document">The document containing the required movement values.</param>
    private static void RestoreMobileState(MobileEntity entity, EntityDocument document)
    {
        if (document.State is not null ||
            document.ConstructionProgressRaw is not null ||
            document.StateElapsedTicks is not null ||
            document.RecyclingRefund is not null ||
            document.IsActive is not null ||
            document.IsProductionManaged is not null ||
            document.UpgradeLevel is not null ||
            document.RallyPoint is not null ||
            document.RepairOperations is not null ||
            document.IsBunkerOpened is not null ||
            document.BunkerRewardDefinitionId is not null ||
            document.CraterSequence is not null ||
            document.TowerKind is not null ||
            document.OrderedTargetEntityId is not null ||
            document.FenceKind is not null ||
            document.ArcToRight is not null ||
            document.ArcDown is not null ||
            document.EffectFrameCount is not null ||
            document.EffectTimingValue is not null ||
            document.EffectElapsedTicks is not null)
        {
            throw new InvalidDataException(
              "A mobile entity must not contain structure state data.");
        }

        if (document.NavigationPath is not List<VectorDocument> navigationPath ||
            navigationPath.Count > MaximumNavigationPathLength ||
            document.RouteWaypoints?.Count > GameRules.MaximumRouteWaypointCount ||
            document.BlockedMovementTicks is not int blockedMovementTicks ||
            blockedMovementTicks < 0 ||
            document.BodyAngle is not int bodyAngle ||
            (uint)bodyAngle > byte.MaxValue)
        {
            throw new InvalidDataException(
              "A mobile entity must contain valid deterministic navigation state.");
        }

        entity.RestoreMovementState(
            GetVector(document.Destination, "destination"),
            GetVector(document.Velocity, "velocity"),
            navigationPath.Select((waypoint, index) =>
              GetVector(waypoint, $"navigation path waypoint {index}")),
            blockedMovementTicks);
        if (document.YieldingToEntityId == Guid.Empty ||
            document.YieldingToEntityId == entity.Id)
        {
            throw new InvalidDataException(
              "A mobile entity must yield to another unit.");
        }

        entity.RestoreYielding(document.YieldingToEntityId);
        entity.RestoreRoute(
            (document.RouteWaypoints ?? []).Select((waypoint, index) =>
              GetVector(waypoint, $"route waypoint {index}")),
            document.RoutePathId ?? 0);
        entity.BodyAngle = checked((byte)bodyAngle);
        entity.RestoreLeavingProducerState(document.LeavingProducerTicks ?? 0);
        entity.RestoreRallyPointDestination(document.RallyPointDestination is null
            ? null
            : GetVector(document.RallyPointDestination, "rally point destination"));
        if (document.ArmorUpgradeLevel is not int armorUpgradeLevel ||
            document.PrototypeConfigurationWord is not int prototypeConfigurationWord)
        {
            throw new InvalidDataException(
              "A mobile entity must contain its captured production state.");
        }

        entity.RestoreProductionState(armorUpgradeLevel, prototypeConfigurationWord);
        entity.RestorePendingAction(
            document.PendingActionKind,
            document.TargetEntityId,
            document.AttackGroundPosition is null
              ? null
              : GetVector(document.AttackGroundPosition, "attack ground position"));
        entity.RestoreRepairEntryOrigin(document.RepairEntryOrigin is null
            ? null
            : GetVector(document.RepairEntryOrigin, "repair entry origin"));
        if (document.SuicidePreparationElapsedTicks is not int suicideElapsedTicks ||
            document.SuicideWeaponId is not int suicideWeaponId)
        {
            throw new InvalidDataException(
              "A mobile entity must contain complete suicide-preparation state.");
        }

        FixedVector2? suicideTarget = document.SuicideTargetPosition is null
            ? null
            : GetVector(document.SuicideTargetPosition, "suicide target position");
        entity.RestoreTransportAndSuicideState(
            document.ContainerEntityId,
            document.IsUnloadRequested ?? false,
            suicideElapsedTicks,
            suicideWeaponId,
            suicideTarget);
        if (document.ActivationTick is int activationTick)
        {
            if (activationTick < 0 || entity.PendingActionKind is not null || entity.IsLoaded ||
                entity.Position != entity.Destination || entity.IsPreparingSuicide || entity.LeavingProducerTicks > 0 ||
                entity.Velocity != FixedVector2.Zero || entity.NavigationPath.Count > 0 || entity.RouteWaypoints.Count > 0)
            {
                throw new InvalidDataException("A dormant unit must be stationary and have no action.");
            }

            entity.SetDormant(activationTick, document.WakeOnEnemySight ?? false);
        }
        else if (document.WakeOnEnemySight == true)
        {
            throw new InvalidDataException("Only a dormant unit can wake on enemy sight.");
        }

        RestoreIdleBehavior(entity, document);
    }

    /// <summary>
    /// Restores the optional idle schedule and pose of an infantry unit.
    /// </summary>
    /// <param name="entity">The mobile entity being reconstructed.</param>
    /// <param name="document">The document containing the optional idle behaviour.</param>
    private static void RestoreIdleBehavior(MobileEntity entity, EntityDocument document)
    {
        if (document.IdleBehavior is not UnitIdleBehaviorDocument idleBehavior)
        {
            return;
        }

        if (entity is not Infantry infantry)
        {
            throw new InvalidDataException("Only an infantry unit can contain idle behaviour.");
        }

        try
        {
            infantry.RestoreIdleBehavior(
              idleBehavior.NextActionTick,
              idleBehavior.PoseKind,
              idleBehavior.PoseElapsedTicks);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException(
              "An infantry unit contains invalid idle behaviour.",
              exception);
        }
    }

    /// <summary>
    /// Reads and validates a persisted unit-definition identifier.
    /// </summary>
    /// <param name="document">The unit document containing the identifier.</param>
    /// <param name="entityName">The unit subtype name used in validation errors.</param>
    /// <returns>The non-negative source unit-definition identifier.</returns>
    private static int GetUnitDefinitionId(EntityDocument document, string entityName)
    {
        if (document.DefinitionId is not int definitionId || definitionId < 0)
        {
            throw new InvalidDataException(
              $"A {entityName} must contain a valid unit-definition identifier.");
        }

        return definitionId;
    }

    /// <summary>Reconstructs and validates one vehicle document.</summary>
    internal static Vehicle CreateVehicle(EntityDocument document, FixedVector2 position, int spriteId)
    {
        (int maximumHitPoints, _) = GetDamageState(document);
        if (document.HeightRaw is not null ||
            document.FlightState is not null ||
            document.FlightStateElapsedTicks is not null)
        {
            throw new InvalidDataException("A vehicle must not contain aircraft flight data.");
        }

        var vehicle = new Vehicle(
            position,
            maximumHitPoints,
            document.OwnerId,
            GetUnitDefinitionId(document, "vehicle"),
            spriteId);
        RestoreMobileState(vehicle, document);
        VehicleEntityArchiveCodec.RestoreVehicleState(vehicle, document);
        return vehicle;
    }

    /// <summary>Reconstructs and validates one infantry document.</summary>
    internal static Infantry CreateInfantry(EntityDocument document, FixedVector2 position, int spriteId)
    {
        (int maximumHitPoints, _) = GetDamageState(document);
        if (document.HeightRaw is not null ||
            document.FlightState is not null ||
            document.FlightStateElapsedTicks is not null)
        {
            throw new InvalidDataException("Infantry must not contain aircraft flight data.");
        }

        var infantry = new Infantry(
            position,
            maximumHitPoints,
            document.OwnerId,
            GetUnitDefinitionId(document, "infantry"),
            spriteId);
        VehicleEntityArchiveCodec.RequireAbsentVehicleState(document, "infantry");
        RestoreMobileState(infantry, document);
        return infantry;
    }

    /// <summary>Reconstructs and validates one aircraft document.</summary>
    internal static Aircraft CreateAircraft(EntityDocument document, FixedVector2 position, int spriteId)
    {
        (int maximumHitPoints, _) = GetDamageState(document);
        if (document.HeightRaw is not long heightRaw ||
            heightRaw < 0 ||
            document.FlightState is not AircraftFlightState flightState ||
            !Enum.IsDefined(flightState) ||
            document.FlightStateElapsedTicks is not int flightStateElapsedTicks ||
            flightStateElapsedTicks < 0 ||
            (flightState == AircraftFlightState.Parked && heightRaw != 0) ||
            (flightState is AircraftFlightState.Flying or AircraftFlightState.Landing &&
              heightRaw == 0))
        {
            throw new InvalidDataException(
              "An aircraft must contain a consistent flight state, height, and definition.");
        }

        var aircraft = new Aircraft(
            position,
            maximumHitPoints,
            document.OwnerId,
            GetUnitDefinitionId(document, "aircraft"),
            spriteId);
        aircraft.RestoreFlightState(
            flightState,
            Fixed64.FromRaw(heightRaw),
            flightStateElapsedTicks);
        if (aircraft.Sortie is { } sortie && document.Bomber is { } saved)
        {
            if (saved.ReloadTicks > 0 && flightState != AircraftFlightState.Parked ||
                flightState == AircraftFlightState.Parked && (saved.Returning || saved.CompletedPasses != 0 || saved.Released != 0))
            {
                throw new InvalidDataException("The bomber sortie conflicts with its flight state.");
            }

            sortie.Restore(GetVector(saved.Home, "bomber takeoff position"), saved.CompletedPasses,
                saved.Released, saved.Returning, saved.ReloadTicks);
        }
        else if (aircraft.Sortie is not null || document.Bomber is not null)
        {
            throw new InvalidDataException("The sortie must match the aircraft type.");
        }

        VehicleEntityArchiveCodec.RequireAbsentVehicleState(document, "aircraft");
        RestoreMobileState(aircraft, document);
        return aircraft;
    }

    /// <summary>Writes the navigation, production, and action values shared by mobile units.</summary>
    private static EntityDocument CreateMobileDocument(MobileEntity mobileEntity, string type)
    {
        var document = CreateCommonDocument(mobileEntity, type);
        document.ActivationTick = mobileEntity.ActivationTick;
        document.WakeOnEnemySight = mobileEntity.IsDormant ? mobileEntity.WakeOnEnemySight : null;
        document.DefinitionId = mobileEntity.DefinitionId;
        document.ArmorUpgradeLevel = mobileEntity.ArmorUpgradeLevel;
        document.PrototypeConfigurationWord = mobileEntity.PrototypeConfigurationWord;
        document.Destination = VectorDocument.FromVector(mobileEntity.Destination);
        document.Velocity = VectorDocument.FromVector(mobileEntity.Velocity);
        document.NavigationPath = mobileEntity.NavigationPath
            .Select(VectorDocument.FromVector)
            .ToList();
        document.RouteWaypoints = mobileEntity.RouteWaypoints.Count == 0
            ? null
            : mobileEntity.RouteWaypoints.Select(VectorDocument.FromVector).ToList();
        document.RoutePathId = mobileEntity.RoutePathId == 0
            ? null
            : mobileEntity.RoutePathId;
        document.BlockedMovementTicks = mobileEntity.BlockedMovementTicks;
        document.YieldingToEntityId = mobileEntity.YieldingToEntityId;
        document.LeavingProducerTicks = mobileEntity.LeavingProducerTicks;
        document.RallyPointDestination =
            mobileEntity.RallyPointDestination is FixedVector2 pendingRallyPoint
              ? VectorDocument.FromVector(pendingRallyPoint)
              : null;
        document.BodyAngle = mobileEntity.BodyAngle;
        document.PendingActionKind = mobileEntity.PendingActionKind;
        document.TargetEntityId = mobileEntity.TargetEntityId;
        document.AttackGroundPosition =
            mobileEntity.AttackGroundPosition is FixedVector2 attackGroundPosition
              ? VectorDocument.FromVector(attackGroundPosition)
              : null;
        document.RepairEntryOrigin = mobileEntity.RepairEntryOrigin is FixedVector2 repairOrigin
            ? VectorDocument.FromVector(repairOrigin)
            : null;
        document.ContainerEntityId = mobileEntity.ContainerEntityId;
        document.IsUnloadRequested = mobileEntity.IsUnloadRequested ? true : null;
        document.SuicidePreparationElapsedTicks = mobileEntity.SuicidePreparationElapsedTicks;
        document.SuicideWeaponId = mobileEntity.SuicideWeaponId;
        document.SuicideTargetPosition = mobileEntity.SuicideTargetPosition is FixedVector2 suicideTarget
            ? VectorDocument.FromVector(suicideTarget)
            : null;
        return document;
    }

    /// <summary>Writes one vehicle using the existing entity document fields.</summary>
    internal static EntityDocument CreateVehicleDocument(Vehicle entity)
    {
        var document = CreateMobileDocument(entity, EntityDocument.VehicleType);
        VehicleEntityArchiveCodec.WriteState(entity, document);
        return document;
    }

    /// <summary>Writes one infantry using the existing entity document fields.</summary>
    internal static EntityDocument CreateInfantryDocument(Infantry entity)
    {
        var document = CreateMobileDocument(entity, EntityDocument.InfantryType);
        if (entity.NextIdleActionTick != 0 || entity.IdlePoseKind != UnitIdlePoseKind.None)
        {
            document.IdleBehavior = new UnitIdleBehaviorDocument
            {
                NextActionTick = entity.NextIdleActionTick,
                PoseKind = entity.IdlePoseKind,
                PoseElapsedTicks = entity.IdlePoseElapsedTicks,
            };
        }
        return document;
    }

    /// <summary>Writes one aircraft using the existing entity document fields.</summary>
    internal static EntityDocument CreateAircraftDocument(Aircraft entity)
    {
        var document = CreateMobileDocument(entity, EntityDocument.AircraftType);
        document.HeightRaw = entity.Height.RawValue;
        document.FlightState = entity.FlightState;
        document.FlightStateElapsedTicks = entity.FlightStateElapsedTicks;
        if (entity.Sortie is { } sortie)
        {
            document.Bomber = new BomberSortieDocument(VectorDocument.FromVector(sortie.Home),
                sortie.CompletedPasses, sortie.Released, sortie.Returning, sortie.ReloadTicks);
        }

        return document;
    }
}
