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
using GameCoreLib.LevelFiles.Documents;
using static GameCoreLib.LevelFiles.CommonEntityArchiveCodec;

namespace GameCoreLib.LevelFiles;

/// <summary>Reads, writes, and validates oil sources, technology bunkers, and ground decals.</summary>
internal static class PassiveEntityArchiveCodec
{
    /// <summary>Validates the persisted oil patch state.</summary>
    internal static void ValidateOilPatchState(OilPatch occupancyState)
    {
        if (occupancyState.OccupyingExtractorId == Guid.Empty ||
             (uint)occupancyState.OilContent > OilPatch.MaximumOilContent ||
             occupancyState.IsOilUnlimited &&
             occupancyState.OilContent != OilPatch.MaximumOilContent ||
             // A fire needs oil to feed on, and an oil rig standing on the source puts it out.
             occupancyState.IsBurning &&
             (occupancyState.OilContent == 0 || occupancyState.IsOccupied))
        {
            throw new InvalidDataException("The oil source occupancy state is invalid.");
        }
    }

    /// <summary>
    /// Ensures that an indestructible entity contains no damage or subtype-specific state.
    /// </summary>
    /// <param name="document">The entity document to validate.</param>
    /// <param name="entityName">The entity name used in validation errors.</param>
    /// <param name="allowTargetEntity">Whether oil-extractor occupancy may use the target field.</param>
    /// <param name="allowOilState">Whether runtime oil-source state may be present.</param>
    /// <param name="allowBunkerState">Whether opening and reward state may be present.</param>
    private static void RequirePassiveEntityState(
        EntityDocument document,
        string entityName,
        bool allowTargetEntity = false,
        bool allowOilState = false,
        bool allowBunkerState = false,
        bool allowCraterState = false)
    {
        if (document.MaximumHitPoints is not null || document.HitPoints is not null)
        {
            throw new InvalidDataException(
              $"The {entityName} must not contain hit-point state.");
        }

        if (document.State is not null ||
            document.DefinitionId is not null ||
            document.ActivationTick is not null ||
            document.WakeOnEnemySight is not null ||
            (!allowBunkerState && (document.IsBunkerOpened is not null || document.BunkerRewardDefinitionId is not null)) ||
            (!allowCraterState && document.CraterSequence is not null) ||
            document.ConstructionProgressRaw is not null ||
            document.StateElapsedTicks is not null ||
            document.RecyclingRefund is not null ||
            document.IsActive is not null ||
            document.IsProductionManaged is not null ||
            document.UpgradeLevel is not null ||
            document.RallyPoint is not null ||
            document.TowerKind is not null ||
            document.OrderedTargetEntityId is not null ||
            document.FenceKind is not null ||
            document.ArcToRight is not null ||
            document.ArcDown is not null ||
            (!allowTargetEntity && document.TargetEntityId is not null) ||
            document.PendingActionKind is not null ||
            document.RepairEntryOrigin is not null ||
            document.AttackGroundPosition is not null ||
            document.RepairOperations is not null ||
            document.Destination is not null ||
            document.Velocity is not null ||
            document.NavigationPath is not null ||
            document.RouteWaypoints is not null ||
            document.RoutePathId is not null ||
            document.BlockedMovementTicks is not null ||
            document.YieldingToEntityId is not null ||
            document.LeavingProducerTicks is not null ||
            document.RallyPointDestination is not null ||
            document.BodyAngle is not null ||
            document.HeightRaw is not null ||
            document.FlightState is not null ||
            document.FlightStateElapsedTicks is not null ||
            document.ArmorUpgradeLevel is not null ||
            document.PrototypeConfigurationWord is not null ||
            document.TankContent is not null ||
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
            document.RepairBay is not null ||
            document.IdleBehavior is not null ||
            (!allowOilState &&
            (document.OilContent is not null ||
             document.IsOilUnlimited is not null ||
             document.IsBurning is not null ||
             document.BurnCooldownTicks is not null)) ||
            document.EffectFrameCount is not null ||
            document.EffectTimingValue is not null ||
            document.EffectElapsedTicks is not null)
        {
            throw new InvalidDataException(
              $"The {entityName} must not contain damageable entity subtype state.");
        }
    }

    /// <summary>Reconstructs and validates one oil patch document.</summary>
    internal static OilPatch CreateOilPatch(EntityDocument document, FixedVector2 position, int spriteId, bool restoreOilState)
    {
        RequirePassiveEntityState(
            document,
            "oil source",
            allowTargetEntity: true,
            allowOilState: restoreOilState);
        if (restoreOilState &&
            (document.OilContent is not int oilContent ||
            (uint)oilContent > OilPatch.MaximumOilContent ||
            document.IsOilUnlimited is not bool isOilUnlimited ||
            isOilUnlimited && oilContent != OilPatch.MaximumOilContent ||
            document.IsBurning is not bool isBurning ||
            document.BurnCooldownTicks is not int burnCooldownTicks ||
            (isBurning
               ? burnCooldownTicks is < 1 or > OilPatch.BurnIntervalTicks
               : burnCooldownTicks != 0) ||
            (isBurning && (oilContent == 0 || document.TargetEntityId is not null))))
        {
            throw new InvalidDataException("An oil source must contain valid runtime oil state.");
        }

        var oilPatch = new OilPatch(position, document.OwnerId, spriteId);
        oilPatch.RestoreOccupancy(document.TargetEntityId);
        if (restoreOilState)
        {
            oilPatch.RestoreOilState(
              document.OilContent!.Value,
              document.IsOilUnlimited!.Value);
            oilPatch.RestoreBurnState(
              document.IsBurning!.Value,
              document.BurnCooldownTicks!.Value);
        }

        return oilPatch;
    }

    /// <summary>Reconstructs and validates one technology bunker document.</summary>
    internal static TechBunker CreateTechBunker(EntityDocument document, FixedVector2 position, int spriteId)
    {
        RequirePassiveEntityState(document, "technology bunker", allowBunkerState: true);
        var bunker = new TechBunker(position, document.OwnerId, spriteId);
        try
        {
            bunker.RestoreBunkerState(document.IsBunkerOpened ?? false, document.BunkerRewardDefinitionId);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException("A bunker contains an invalid reward.", exception);
        }

        return bunker;
    }

    /// <summary>Reconstructs and validates one ground decal document.</summary>
    internal static GroundDecalEntity CreateGroundDecal(EntityDocument document, FixedVector2 position, int spriteId, int animationIndex)
    {
        RequirePassiveEntityState(document, "ground decal", allowCraterState: true);
        if (document.CraterSequence is < 0)
        {
            throw new InvalidDataException("A crater must not have a negative placement order.");
        }

        return new GroundDecalEntity(
            position,
            document.OwnerId,
            spriteId,
            animationIndex,
            document.CraterSequence);
    }

    /// <summary>Writes one oil patch using the existing entity document fields.</summary>
    internal static EntityDocument CreateOilPatchDocument(OilPatch entity, bool includeOilState)
    {
        var document = CreateCommonDocument(entity, EntityDocument.OilPatchType);
        document.TargetEntityId = entity.OccupyingExtractorId;
        if (includeOilState)
        {
            document.OilContent = entity.OilContent;
            document.IsOilUnlimited = entity.IsOilUnlimited;
            document.IsBurning = entity.IsBurning;
            document.BurnCooldownTicks = entity.BurnCooldownTicks;
        }
        return document;
    }

    /// <summary>Writes one technology bunker using the existing entity document fields.</summary>
    internal static EntityDocument CreateTechBunkerDocument(TechBunker entity)
    {
        EntityDocument document = CreateCommonDocument(entity, EntityDocument.TechBunkerType);
        document.IsBunkerOpened = entity.IsOpened;
        document.BunkerRewardDefinitionId = entity.RewardDefinitionId;
        return document;
    }

    /// <summary>Writes one ground decal using the existing entity document fields.</summary>
    internal static EntityDocument CreateGroundDecalDocument(GroundDecalEntity entity)
    {
        EntityDocument document = CreateCommonDocument(entity, EntityDocument.GroundDecalType);
        document.CraterSequence = entity.CraterSequence;
        return document;
    }
}
