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
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Production;
using static GameCoreLib.LevelFiles.CommonEntityArchiveCodec;

namespace GameCoreLib.LevelFiles;

/// <summary>Reads, writes, and validates buildings, towers, and fences.</summary>
internal static class StructureEntityArchiveCodec
{
    /// <summary>Validates the persisted structure state.</summary>
    /// <remarks>
    /// A construction site destroyed while its production order still controls it stays production-managed until the
    /// production system cancels the order in the next tick, so a destroying structure may be production-managed.
    /// </remarks>
    private static void ValidateStructureState(StructureEntity structure)
    {
        if (structure.DefinitionId < 0 ||
             !Enum.IsDefined(structure.State) ||
             structure.ConstructionProgress.RawValue < 0 ||
             structure.ConstructionProgress.RawValue > Fixed64.OneRaw ||
             structure.StateElapsedTicks < 0 ||
             structure.RecyclingRefund < 0 ||
             (structure.State != StructureState.Recycling && structure.RecyclingRefund != 0) ||
             (structure.IsProductionManaged &&
              structure.State is not (StructureState.Constructing or StructureState.Destroying)) ||
             !HasCompatibleBuildingDefinition(structure) ||
             structure.RepairOperations.Any(operation => structure is not (Building or Tower) ||
                 operation.OwnerId != structure.OwnerId ||
                 operation.RemainingSteps is <= 0 or > BuildingRepairOperation.InitialSteps ||
                 (uint)operation.StepAccumulator >= GameRules.TicksPerSecond))
        {
            throw new InvalidDataException("The structure definition or lifecycle state is invalid.");
        }
    }

    /// <summary>Validates the persisted building state.</summary>
    private static void ValidateBuildingState(Building building)
    {
        if ((uint)building.UpgradeLevel > UpgradeEffectResolver.MaximumUpgradeLevel ||
             (!UpgradeEffectResolver.IsUpgradeableBuilding(building.DefinitionId) &&
              building.UpgradeLevel != 0) ||
             (building.IsOilExtractor &&
              ((uint)building.OilContent > OilPatch.MaximumOilContent ||
               building.IsOilUnlimited &&
               building.OilContent != OilPatch.MaximumOilContent)) ||
             (!building.IsOilExtractor &&
              (building.OilContent != 0 || building.IsOilUnlimited)))
        {
            throw new InvalidDataException("The building upgrade level is invalid.");
        }
    }

    /// <summary>Validates the persisted tower state.</summary>
    private static void ValidateTowerState(Tower tower)
    {
        if (!Enum.IsDefined(tower.Kind) ||
             tower.TargetEntityId == Guid.Empty ||
             tower.OrderedTargetEntityId == Guid.Empty ||
             (tower.OrderedTargetEntityId.HasValue && tower.AttackGroundPosition.HasValue))
        {
            throw new InvalidDataException("The tower state is invalid.");
        }
    }

    /// <summary>Validates the persisted fence state.</summary>
    private static void ValidateFenceState(Fence fence)
    {
        if (!Enum.IsDefined(fence.Kind))
        {
            throw new InvalidDataException("The fence state is invalid.");
        }

        if ((fence.ArcToRight is not null || fence.ArcDown is not null) &&
            (!BuildingDefinitionCatalog.TryGet(fence.DefinitionId, out BuildingDefinition? fenceDefinition) ||
             fenceDefinition.Family != BuildingFamily.Barrier))
        {
            throw new InvalidDataException("Only an energy fence can hold electric arcs.");
        }
    }

    /// <summary>Validates the shared lifecycle and the concrete structure subtype.</summary>
    internal static void ValidateState(StructureEntity entity)
    {
        ValidateStructureState(entity);
        switch (entity)
        {
            case Building building:
                ValidateBuildingState(building);
                break;
            case Tower tower:
                ValidateTowerState(tower);
                break;
            case Fence fence:
                ValidateFenceState(fence);
                break;
        }
    }

    /// <summary>
    /// Ensures that a structure document contains no state reserved for mobile entities.
    /// </summary>
    /// <param name="document">The structure document to validate.</param>
    /// <param name="entityName">The structure name used in validation errors.</param>
    /// <param name="allowOilState">Whether runtime oil-extractor state may be present.</param>
    /// <param name="allowRepairState">Whether active building-repair work may be present.</param>
    /// <param name="allowAttackOrder">Whether a tower's attack order may be present.</param>
    private static void RequireStructureState(
        EntityDocument document,
        string entityName,
        bool allowOilState = false,
        bool allowRepairState = false,
        bool allowAttackOrder = false)
    {
        if (document.Destination is not null ||
            document.Velocity is not null ||
            document.NavigationPath is not null ||
            document.RouteWaypoints is not null ||
            document.RoutePathId is not null ||
            document.BlockedMovementTicks is not null ||
            document.YieldingToEntityId is not null ||
            document.LeavingProducerTicks is not null ||
            document.RallyPointDestination is not null ||
            document.RepairEntryOrigin is not null ||
            (!allowAttackOrder &&
             (document.OrderedTargetEntityId is not null || document.AttackGroundPosition is not null)) ||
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
            (!allowRepairState && document.RepairOperations is not null) ||
            document.PendingActionKind is not null ||
            document.EffectFrameCount is not null ||
            document.EffectTimingValue is not null ||
            document.EffectElapsedTicks is not null)
        {
            throw new InvalidDataException($"A {entityName} must not contain mobile entity state.");
        }
    }

    /// <summary>
    /// Ensures that a non-tower document contains no tower-specific state.
    /// </summary>
    /// <param name="document">The entity document to validate.</param>
    /// <param name="entityName">The entity name used in validation errors.</param>
    private static void RequireAbsentTowerState(EntityDocument document, string entityName)
    {
        if (document.TowerKind is not null ||
            document.TargetEntityId is not null)
        {
            throw new InvalidDataException($"A {entityName} must not contain tower state.");
        }
    }

    /// <summary>
    /// Ensures that a non-fence document contains no fence-specific state.
    /// </summary>
    /// <param name="document">The entity document to validate.</param>
    /// <param name="entityName">The entity name used in validation errors.</param>
    private static void RequireAbsentFenceState(EntityDocument document, string entityName)
    {
        if (document.FenceKind is not null ||
            document.ArcToRight is not null ||
            document.ArcDown is not null)
        {
            throw new InvalidDataException($"A {entityName} must not contain fence state.");
        }
    }

    /// <summary>
    /// Reads and validates a persisted structure state.
    /// </summary>
    /// <param name="document">The structure document containing the state.</param>
    /// <returns>The validated structure state.</returns>
    private static StructureState GetStructureState(EntityDocument document)
    {
        if (document.State is not StructureState state || !Enum.IsDefined(state))
        {
            throw new InvalidDataException(
              "A structure must contain a valid lifecycle state.");
        }

        return state;
    }

    /// <summary>
    /// Restores and validates the complete lifecycle state of a structure.
    /// </summary>
    /// <param name="structure">The structure being reconstructed.</param>
    /// <param name="document">The persisted lifecycle values.</param>
    private static void RestoreStructureLifecycle(
        StructureEntity structure,
        EntityDocument document)
    {
        if (document.ConstructionProgressRaw is not long progressRaw ||
            progressRaw < 0 ||
            progressRaw > Fixed64.OneRaw ||
            document.StateElapsedTicks is not int elapsedTicks ||
            elapsedTicks < 0 ||
            document.RecyclingRefund is not int recyclingRefund ||
            recyclingRefund < 0 ||
            document.IsActive is not bool isActive ||
            document.IsProductionManaged is not bool isProductionManaged ||
            (structure is Building && document.UpgradeLevel is not int) ||
            (structure is not Building && document.UpgradeLevel is not null) ||
            (structure is not Building && document.RallyPoint is not null))
        {
            throw new InvalidDataException("A structure must contain valid lifecycle progress.");
        }

        StructureState state = GetStructureState(document);
        if (state != StructureState.Recycling && recyclingRefund != 0)
        {
            throw new InvalidDataException(
              "Only a recycling structure can contain a recycling refund.");
        }

        structure.RestoreLifecycleState(
            state,
            Fixed64.FromRaw(progressRaw),
            elapsedTicks,
            isActive,
            isProductionManaged,
            recyclingRefund);
        structure.RestoreRepairOperations((document.RepairOperations ?? []).Select(operation =>
            new BuildingRepairOperation(operation.OwnerId, operation.RemainingSteps, operation.StepAccumulator)));
    }

    /// <summary>
    /// Reads and validates a persisted building-definition identifier.
    /// </summary>
    /// <param name="document">The structure document containing the identifier.</param>
    /// <param name="spriteId">The persisted primary sprite identifier.</param>
    /// <param name="expectedFamilies">The building families accepted by the entity subtype.</param>
    /// <returns>The compatible non-negative building-definition identifier.</returns>
    private static int GetStructureDefinitionId(
        EntityDocument document,
        int spriteId,
        params BuildingFamily[] expectedFamilies)
    {
        if (document.DefinitionId is not int definitionId || definitionId < 0)
        {
            throw new InvalidDataException(
              "A structure must contain a valid building-definition identifier.");
        }

        if (BuildingDefinitionCatalog.TryGet(definitionId, out BuildingDefinition? definition) &&
            (definition.SpriteId != spriteId || !expectedFamilies.Contains(definition.Family)))
        {
            throw new InvalidDataException(
              $"Building definition {definitionId} is incompatible with the persisted structure.");
        }

        return definitionId;
    }

    /// <summary>
    /// Determines whether a structure matches its regular building definition.
    /// Special structures outside the regular catalog are accepted unchanged.
    /// </summary>
    /// <param name="structure">The structure to validate.</param>
    /// <returns><see langword="true"/> when the definition, sprite, and subtype agree.</returns>
    private static bool HasCompatibleBuildingDefinition(StructureEntity structure)
    {
        if (!BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? definition))
        {
            return true;
        }

        bool compatibleFamily = structure switch
        {
            Building => definition.Family == BuildingFamily.Normal,
            Tower => definition.Family == BuildingFamily.Tower,
            Fence => definition.Family is BuildingFamily.Wall or BuildingFamily.Barrier,
            _ => false,
        };
        return definition.SpriteId == structure.SpriteId &&
            compatibleFamily &&
            (!structure.IsActive || definition.Family == BuildingFamily.Barrier);
    }

    /// <summary>
    /// Persists one electric arc of an energy fence.
    /// </summary>
    /// <param name="arc">The arc, or <see langword="null"/> when none stands.</param>
    /// <returns>The document describing the arc, or <see langword="null"/>.</returns>
    private static FenceArcDocument? CreateFenceArcDocument(FenceArc? arc) =>
        arc is null
            ? null
            : new FenceArcDocument
            {
                PartnerId = arc.PartnerId,
                IsSuppressed = arc.IsSuppressed,
                RemainingRearmTicks = arc.RemainingRearmTicks,
                RemainingDamageTicks = arc.RemainingDamageTicks,
            };

    /// <summary>
    /// Reconstructs and validates one persisted electric arc.
    /// </summary>
    /// <param name="document">The persisted arc, or <see langword="null"/> when none stands.</param>
    /// <returns>The restored arc, or <see langword="null"/>.</returns>
    private static FenceArc? CreateFenceArc(FenceArcDocument? document)
    {
        if (document is null)
        {
            return null;
        }

        if (document.PartnerId is not Guid partnerId ||
            partnerId == Guid.Empty ||
            document.IsSuppressed is not bool isSuppressed ||
            document.RemainingRearmTicks is not int remainingRearmTicks ||
            document.RemainingDamageTicks is not int remainingDamageTicks)
        {
            throw new InvalidDataException("A fence arc must contain complete counters.");
        }

        var arc = new FenceArc(partnerId);
        try
        {
            arc.RestoreState(isSuppressed, remainingRearmTicks, remainingDamageTicks);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException("A fence arc contains invalid counters.", exception);
        }

        return arc;
    }

    /// <summary>Reconstructs and validates one building document.</summary>
    internal static Building CreateBuilding(EntityDocument document, FixedVector2 position, int spriteId, bool restoreOilState)
    {
        (int maximumHitPoints, _) = GetDamageState(document);
        RequireAbsentTowerState(document, "building");
        RequireAbsentFenceState(document, "building");
        int definitionId = GetStructureDefinitionId(
            document,
            spriteId,
            BuildingFamily.Normal);
        bool isOilExtractor =
            BuildingDefinitionCatalog.TryGet(
              definitionId,
              out BuildingDefinition? buildingDefinition) &&
            buildingDefinition.RequiresOilPatch;
        RequireStructureState(
            document,
            "building",
            allowOilState: restoreOilState && isOilExtractor,
            allowRepairState: true);
        if (restoreOilState && isOilExtractor &&
            (document.OilContent is not int extractorOilContent ||
            (uint)extractorOilContent > OilPatch.MaximumOilContent ||
            document.IsOilUnlimited is not bool extractorOilUnlimited ||
            extractorOilUnlimited &&
            extractorOilContent != OilPatch.MaximumOilContent))
        {
            throw new InvalidDataException(
              "An oil-extractor building must contain valid runtime oil state.");
        }

        var building = new Building(
            position,
            maximumHitPoints,
            document.OwnerId,
            definitionId,
            spriteId);
        if (restoreOilState && isOilExtractor)
        {
            building.RestoreOilState(
              document.OilContent!.Value,
              document.IsOilUnlimited!.Value);
        }

        RestoreStructureLifecycle(building, document);
        return building;
    }

    /// <summary>Reconstructs and validates one tower document.</summary>
    internal static Tower CreateTower(EntityDocument document, FixedVector2 position, int spriteId)
    {
        (int maximumHitPoints, _) = GetDamageState(document);
        RequireStructureState(document, "tower", allowRepairState: true, allowAttackOrder: true);
        RequireAbsentFenceState(document, "tower");

        if (document.TowerKind is not TowerKind kind || !Enum.IsDefined(kind))
        {
            throw new InvalidDataException("A tower must contain a valid tower kind.");
        }

        if (document.TargetEntityId == Guid.Empty ||
            document.OrderedTargetEntityId == Guid.Empty ||
            (document.OrderedTargetEntityId.HasValue && document.AttackGroundPosition is not null))
        {
            throw new InvalidDataException("The tower attack state is invalid.");
        }

        var tower = new Tower(
            position,
            maximumHitPoints,
            document.OwnerId,
            GetStructureDefinitionId(document, spriteId, BuildingFamily.Tower),
            spriteId,
            kind);
        if (document.OrderedTargetEntityId is Guid orderedTargetId)
        {
            tower.AssignAttack(orderedTargetId);
        }
        else if (document.AttackGroundPosition is not null)
        {
            tower.AssignGroundAttack(GetVector(document.AttackGroundPosition, "ground attack position"));
        }

        tower.TargetEntityId = document.TargetEntityId;
        RestoreStructureLifecycle(tower, document);
        return tower;
    }

    /// <summary>Reconstructs and validates one fence document.</summary>
    internal static Fence CreateFence(EntityDocument document, FixedVector2 position, int spriteId)
    {
        (int maximumHitPoints, _) = GetDamageState(document);
        RequireStructureState(document, "fence");
        RequireAbsentTowerState(document, "fence");

        if (document.FenceKind is not FenceKind kind || !Enum.IsDefined(kind))
        {
            throw new InvalidDataException("A fence must contain a valid fence kind.");
        }

        var fence = new Fence(
            position,
            maximumHitPoints,
            document.OwnerId,
            GetStructureDefinitionId(document, spriteId, BuildingFamily.Wall, BuildingFamily.Barrier),
            spriteId,
            kind);
        RestoreStructureLifecycle(fence, document);
        fence.ArcToRight = CreateFenceArc(document.ArcToRight);
        fence.ArcDown = CreateFenceArc(document.ArcDown);
        return fence;
    }

    /// <summary>Restores the remaining building state after common state.</summary>
    internal static void RestoreState(Building entity, EntityDocument document)
    {
        entity.RestoreUpgradeLevel(document.UpgradeLevel!.Value);
        entity.SetRallyPoint(document.RallyPoint is null
            ? null
            : GetVector(document.RallyPoint, "rally point"));
    }

    /// <summary>Writes lifecycle state shared by buildings, towers, and fences.</summary>
    private static EntityDocument CreateStructureDocument(StructureEntity structure, string type)
    {
        var document = CreateCommonDocument(structure, type);
        document.DefinitionId = structure.DefinitionId;
        document.State = structure.State;
        document.ConstructionProgressRaw = structure.ConstructionProgress.RawValue;
        document.StateElapsedTicks = structure.StateElapsedTicks;
        document.RecyclingRefund = structure.RecyclingRefund;
        document.IsActive = structure.IsActive;
        document.IsProductionManaged = structure.IsProductionManaged;
        document.RepairOperations = structure.RepairOperations.Count > 0
            ? structure.RepairOperations.Select(operation => new BuildingRepairOperationDocument
            {
                OwnerId = operation.OwnerId,
                RemainingSteps = operation.RemainingSteps,
                StepAccumulator = operation.StepAccumulator,
            }).ToList()
            : null;
        return document;
    }

    /// <summary>Writes building upgrades, rally points, repair work, and optional runtime oil.</summary>
    internal static EntityDocument CreateBuildingDocument(Building building, bool includeOilState)
    {
        var document = CreateStructureDocument(building, EntityDocument.BuildingType);
        document.UpgradeLevel = building.UpgradeLevel;
        document.RallyPoint = building.RallyPoint is FixedVector2 rallyPoint
            ? VectorDocument.FromVector(rallyPoint)
            : null;
        if (includeOilState && building.IsOilExtractor)
        {
            document.OilContent = building.OilContent;
            document.IsOilUnlimited = building.IsOilUnlimited;
        }
        return document;
    }

    /// <summary>Writes one tower using the existing entity document fields.</summary>
    internal static EntityDocument CreateTowerDocument(Tower entity)
    {
        var document = CreateStructureDocument(entity, EntityDocument.TowerType);
        document.TowerKind = entity.Kind;
        document.TargetEntityId = entity.TargetEntityId;
        document.OrderedTargetEntityId = entity.OrderedTargetEntityId;
        document.AttackGroundPosition = entity.AttackGroundPosition is FixedVector2 position
            ? VectorDocument.FromVector(position)
            : null;
        return document;
    }

    /// <summary>Writes one fence using the existing entity document fields.</summary>
    internal static EntityDocument CreateFenceDocument(Fence entity)
    {
        var document = CreateStructureDocument(entity, EntityDocument.FenceType);
        document.FenceKind = entity.Kind;
        document.ArcToRight = CreateFenceArcDocument(entity.ArcToRight);
        document.ArcDown = CreateFenceArcDocument(entity.ArcDown);
        return document;
    }
}
