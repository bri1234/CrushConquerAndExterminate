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

using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;

namespace GameCoreLib.Buildings;

/// <summary>
/// Creates, advances, damages, and removes regular buildings on one game map.
/// </summary>
public sealed class BuildingSystem
{
    /// <summary>
    /// The maximum distance from an owned structure for direct production placement.
    /// </summary>
    public const int MaximumPlacementDistanceInTiles = 5;

    /// <summary>
    /// Determines whether two complete building rectangles are within construction range.
    /// </summary>
    /// <param name="candidateBounds">The prospective directly constructed building.</param>
    /// <param name="operationalBounds">A qualifying completed owned building.</param>
    /// <param name="maximumDistanceInTiles">The inclusive range in tiles along each axis.</param>
    /// <returns>Whether the rectangles are within the range along both axes.</returns>
    public static bool IsWithinPlacementDistance(
        Rectangle candidateBounds,
        Rectangle operationalBounds,
        int maximumDistanceInTiles)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumDistanceInTiles);
        long columnDistance = GetAxisDistance(
            candidateBounds.Left,
            candidateBounds.Right,
            operationalBounds.Left,
            operationalBounds.Right);
        long rowDistance = GetAxisDistance(
            candidateBounds.Top,
            candidateBounds.Bottom,
            operationalBounds.Top,
            operationalBounds.Bottom);
        return columnDistance <= maximumDistanceInTiles && rowDistance <= maximumDistanceInTiles;
    }

    /// <summary>
    /// Determines whether a completed structure opens construction range for another building.
    /// </summary>
    /// <param name="candidate">The building to construct.</param>
    /// <param name="source">The completed own structure near the construction site.</param>
    /// <returns>Whether the source lets the candidate be built within its range.</returns>
    public static bool ProvidesPlacementRange(BuildingDefinition candidate, BuildingDefinition source)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(source);
        if (source.Family != BuildingFamily.Normal)
        {
            return false;
        }

        return !source.RequiresOilPatch || candidate.Family != BuildingFamily.Normal;
    }

    /// <summary>Gets the minimum coordinate distance between tiles in two half-open intervals.</summary>
    private static long GetAxisDistance(int firstStart, int firstEnd, int secondStart, int secondEnd)
    {
        if (firstEnd <= secondStart)
        {
            return secondStart - (long)firstEnd + 1;
        }

        return secondEnd <= firstStart ? firstStart - (long)secondEnd + 1 : 0;
    }

    private readonly GameMap _map;
    private readonly BuildingPlacementRules _placementRules;
    private readonly WallConnectionUpdater _wallConnections;
    private readonly PowerStationTankerSpawner _powerStationTankerSpawner;

    /// <summary>
    /// Creates a building system for one map.
    /// </summary>
    /// <param name="map">The map whose entity collection is managed.</param>
    public BuildingSystem(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
        _placementRules = new BuildingPlacementRules(map);
        _wallConnections = new WallConnectionUpdater(map, _placementRules);
        _powerStationTankerSpawner = new PowerStationTankerSpawner(map);
    }

    /// <summary>
    /// Determines whether a regular building may occupy the requested map tile.
    /// </summary>
    /// <remarks>
    /// Without an owner, defensive buildings cannot claim the oil-extractor exception.
    /// Use the owner-aware overload when placing a player's defenses.
    /// </remarks>
    /// <param name="definitionId">The regular building-definition identifier.</param>
    /// <param name="position">The requested world position.</param>
    /// <returns><see langword="true"/> when terrain, occupancy, and oil rules permit placement.</returns>
    public bool CanPlace(int definitionId, FixedVector2 position)
    {
        return EvaluatePlacement(definitionId, position).CanPlace;
    }

    /// <summary>
    /// Determines whether a produced building may be placed within construction range.
    /// </summary>
    /// <param name="definitionId">The regular building-definition identifier.</param>
    /// <param name="position">The requested world position.</param>
    /// <param name="ownerId">The owner whose buildings provide construction range.</param>
    /// <returns>
    /// <see langword="true"/> when terrain, occupancy, oil, and construction-range rules permit placement.
    /// </returns>
    public bool CanPlace(int definitionId, FixedVector2 position, int ownerId)
    {
        return EvaluatePlacement(definitionId, position, ownerId).CanPlace;
    }

    /// <summary>
    /// Evaluates terrain, map bounds, occupancy, and oil rules for one placement.
    /// </summary>
    /// <remarks>Without an owner, defensive buildings cannot claim the oil-extractor exception.</remarks>
    /// <param name="definitionId">The regular building-definition identifier.</param>
    /// <param name="position">The requested world position.</param>
    /// <returns>The complete placement evaluation.</returns>
    public BuildingPlacementEvaluation EvaluatePlacement(
        int definitionId,
        FixedVector2 position)
    {
        if (!BuildingDefinitionCatalog.TryGet(definitionId, out BuildingDefinition? definition))
        {
            return new BuildingPlacementEvaluation(false, []);
        }

        return EvaluatePlacement(definition, position, ownerId: null);
    }

    /// <summary>
    /// Evaluates every placement rule, including construction range, for one produced building.
    /// </summary>
    /// <param name="definitionId">The regular building-definition identifier.</param>
    /// <param name="position">The requested world position.</param>
    /// <param name="ownerId">The owner whose structures provide construction range.</param>
    /// <returns>The complete placement evaluation.</returns>
    public BuildingPlacementEvaluation EvaluatePlacement(
        int definitionId,
        FixedVector2 position,
        int ownerId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ownerId);
        if (!BuildingDefinitionCatalog.TryGet(definitionId, out BuildingDefinition? definition))
        {
            return new BuildingPlacementEvaluation(false, []);
        }

        return EvaluatePlacement(definition, position, ownerId);
    }

    /// <summary>
    /// Evaluates placement for a validated definition and an optional construction-range owner.
    /// </summary>
    private BuildingPlacementEvaluation EvaluatePlacement(
        BuildingDefinition definition,
        FixedVector2 position,
        int? ownerId)
    {
        bool meetsPlacementWideRules = _placementRules.MeetsPlacementWideRules(
            definition,
            position);
        if (ownerId is int requiredOwnerId)
        {
            meetsPlacementWideRules &= _placementRules.HasOwnedStructureWithinDistance(
                definition,
                position,
                requiredOwnerId,
                MaximumPlacementDistanceInTiles);
        }

        return new BuildingPlacementEvaluation(
            meetsPlacementWideRules,
            _placementRules.GetPlacementTiles(definition, position, ignoredEntity: null, ownerId: ownerId));
    }

    /// <summary>
    /// Starts direct construction of a regular building.
    /// </summary>
    /// <param name="structureId">The deterministic, non-empty runtime identifier to assign.</param>
    /// <param name="definitionId">The regular building-definition identifier.</param>
    /// <param name="position">The requested world position.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <returns>The newly placed structure in the constructing state.</returns>
    public StructureEntity StartDirectConstruction(
        Guid structureId,
        int definitionId,
        FixedVector2 position,
        int ownerId)
    {
        return StartDirectConstruction(
            structureId,
            definitionId,
            position,
            ownerId,
            productionManaged: false);
    }

    /// <summary>
    /// Places a construction site whose progress is controlled by a production order.
    /// </summary>
    internal StructureEntity StartProductionConstruction(
        Guid structureId,
        int definitionId,
        FixedVector2 position,
        int ownerId)
    {
        if (!CanPlace(definitionId, position, ownerId))
        {
            throw new InvalidOperationException(
                $"Building definition {definitionId} cannot be placed at {position} " +
                $"for owner {ownerId}.");
        }

        return StartDirectConstruction(
            structureId,
            definitionId,
            position,
            ownerId,
            productionManaged: true);
    }

    /// <summary>Places a production-managed headquarters site without construction range.</summary>
    /// <param name="structureId">The deterministic construction-site identifier.</param>
    /// <param name="definitionId">The headquarters definition.</param>
    /// <param name="position">The validated reconstruction position.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <returns>The headquarters construction site.</returns>
    internal StructureEntity StartHeadquartersReconstruction(
        Guid structureId, int definitionId, FixedVector2 position, int ownerId)
    {
        if (definitionId is < 72 or > 74 || !CanPlace(definitionId, position))
        {
            throw new InvalidOperationException("The headquarters reconstruction site is invalid.");
        }

        return StartDirectConstruction(structureId, definitionId, position, ownerId, productionManaged: true);
    }

    /// <summary>
    /// Starts direct construction with the selected progress owner.
    /// </summary>
    private StructureEntity StartDirectConstruction(
        Guid structureId,
        int definitionId,
        FixedVector2 position,
        int ownerId,
        bool productionManaged)
    {
        ValidateNewIdentifier(structureId);
        ArgumentOutOfRangeException.ThrowIfNegative(ownerId);
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        if (!definition.SupportsCreationMethod(BuildingCreationMethod.DirectConstruction))
        {
            throw new InvalidOperationException(
                $"Building definition {definition.Id} cannot be constructed directly.");
        }

        BuildingCountLimitPolicy.EnsureCanCreate(_map, ownerId, definition.Id);
        _placementRules.Validate(definition, position, ignoredEntity: null, ownerId: ownerId);
        StructureEntity structure = StructureFactory.Create(definition, position, ownerId);
        structure.RestorePersistentState(structureId);
        structure.EnterState(StructureState.Constructing, Fixed64.Zero);
        structure.SetProductionManaged(productionManaged);
        _map.AddEntity(structure);
        _wallConnections.Update();
        return structure;
    }

    /// <summary>
    /// Applies paid production progress to one managed construction site.
    /// </summary>
    internal void SetProductionConstructionProgress(Guid structureId, Fixed64 progress)
    {
        StructureEntity structure = FindEntity<StructureEntity>(structureId, "structure");
        if (structure.State != StructureState.Constructing || !structure.IsProductionManaged)
        {
            throw new InvalidOperationException("The structure is not a production-managed construction site.");
        }

        structure.AdvanceConstructionProgress(progress);
    }

    /// <summary>
    /// Completes one fully paid production-managed construction site.
    /// </summary>
    internal void CompleteProductionConstruction(Guid structureId)
    {
        StructureEntity structure = FindEntity<StructureEntity>(structureId, "structure");
        if (structure.State != StructureState.Constructing || !structure.IsProductionManaged)
        {
            throw new InvalidOperationException("The structure is not a production-managed construction site.");
        }

        structure.AdvanceConstructionProgress(Fixed64.FromRaw(Fixed64.OneRaw));
        structure.SetProductionManaged(false);
        structure.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        _powerStationTankerSpawner.SpawnForCompletedStructure(structure);
    }

    /// <summary>
    /// Removes one canceled production-managed construction site.
    /// </summary>
    internal void CancelProductionConstruction(Guid structureId)
    {
        StructureEntity structure = FindEntity<StructureEntity>(structureId, "structure");
        if (structure.State != StructureState.Constructing || !structure.IsProductionManaged)
        {
            throw new InvalidOperationException("The structure is not a production-managed construction site.");
        }

        _map.RemoveEntity(structure);
        _wallConnections.Update();
    }

    /// <summary>
    /// Determines whether a deployable vehicle may transform at its current position.
    /// </summary>
    /// <param name="vehicleId">The prospective source vehicle.</param>
    /// <returns>Whether the mapped building can replace the vehicle.</returns>
    public bool CanDeployVehicle(Guid vehicleId)
    {
        Vehicle? vehicle = _map.Entities.OfType<Vehicle>().FirstOrDefault(
            candidate => candidate.Id == vehicleId);
        return vehicle is not null && CanDeployVehicleAt(vehicleId, vehicle.Position);
    }

    /// <summary>
    /// Determines whether an owned mobile headquarters may transform at its current position.
    /// </summary>
    /// <param name="vehicleId">The prospective mobile headquarters.</param>
    /// <param name="ownerId">The player that must own the vehicle.</param>
    /// <returns>Whether the mapped headquarters can replace the vehicle.</returns>
    public bool CanDeployHeadquarters(Guid vehicleId, int ownerId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ownerId);
        Vehicle? vehicle = _map.Entities.OfType<Vehicle>().FirstOrDefault(
            candidate => candidate.Id == vehicleId && candidate.OwnerId == ownerId);
        return vehicle is not null &&
            BuildingDefinitionCatalog.TryGetByDeploymentVehicleId(
                vehicle.DefinitionId,
                out BuildingDefinition? definition) &&
            definition.SupportsCreationMethod(BuildingCreationMethod.DirectConstruction) &&
            !definition.RequiresOilPatch &&
            CanDeployVehicleAt(vehicleId, vehicle.Position);
    }

    /// <summary>
    /// Determines whether a deployable vehicle may transform at a specified position.
    /// </summary>
    /// <param name="vehicleId">The prospective source vehicle.</param>
    /// <param name="position">The prospective replacement-building position.</param>
    /// <returns>Whether the mapped building can replace the vehicle at that position.</returns>
    internal bool CanDeployVehicleAt(Guid vehicleId, FixedVector2 position)
    {
        Vehicle? vehicle = _map.Entities.OfType<Vehicle>().FirstOrDefault(
            candidate => candidate.Id == vehicleId);
        return vehicle is not null &&
            BuildingDefinitionCatalog.TryGetByDeploymentVehicleId(
                vehicle.DefinitionId,
                out BuildingDefinition? definition) &&
            definition.DeploymentVehicleSpriteId == vehicle.SpriteId &&
            BuildingCountLimitPolicy.CanCreate(_map, vehicle.OwnerId, definition.Id) &&
            _placementRules.CanPlace(definition, position, vehicle);
    }

    /// <summary>
    /// Replaces a deployable vehicle with its mapped stationary building.
    /// </summary>
    /// <param name="vehicleId">The runtime identifier of the vehicle to deploy.</param>
    /// <returns>The replacement structure in the transforming state.</returns>
    public StructureEntity DeployVehicle(Guid vehicleId)
    {
        Vehicle vehicle = FindEntity<Vehicle>(vehicleId, "vehicle");
        return DeployVehicleAt(vehicle, vehicle.Position);
    }

    /// <summary>
    /// Replaces a deployable vehicle with its mapped building at a specified position.
    /// </summary>
    /// <param name="vehicleId">The runtime identifier of the vehicle to deploy.</param>
    /// <param name="position">The replacement-building position.</param>
    /// <returns>The replacement structure in the transforming state.</returns>
    internal StructureEntity DeployVehicleAt(Guid vehicleId, FixedVector2 position) =>
        DeployVehicleAt(FindEntity<Vehicle>(vehicleId, "vehicle"), position);

    /// <summary>
    /// Replaces a resolved deployable vehicle at the specified position.
    /// </summary>
    /// <param name="vehicle">The source vehicle.</param>
    /// <param name="position">The replacement-building position.</param>
    /// <returns>The replacement structure in the transforming state.</returns>
    private StructureEntity DeployVehicleAt(Vehicle vehicle, FixedVector2 position)
    {
        BuildingDefinition definition;
        try
        {
            definition = BuildingDefinitionCatalog.GetByDeploymentVehicleId(vehicle.DefinitionId);
        }
        catch (KeyNotFoundException exception)
        {
            throw new InvalidOperationException(
                $"Vehicle definition {vehicle.DefinitionId} cannot deploy a building.",
                exception);
        }

        if (definition.DeploymentVehicleSpriteId != vehicle.SpriteId)
        {
            throw new InvalidOperationException(
                $"Vehicle definition {vehicle.DefinitionId} requires CCS sprite " +
                $"{definition.DeploymentVehicleSpriteId}, but vehicle {vehicle.Id} uses {vehicle.SpriteId}.");
        }

        BuildingCountLimitPolicy.EnsureCanCreate(_map, vehicle.OwnerId, definition.Id);
        _placementRules.Validate(definition, position, vehicle);
        OilPatch? oilPatch = definition.RequiresOilPatch
            ? FindAvailableOilPatch(position)
                ?? throw new InvalidOperationException("The oil source is already occupied.")
            : null;
        StructureEntity structure = StructureFactory.Create(definition, position, vehicle.OwnerId);
        if (structure is Building oilExtractor && oilPatch is not null)
        {
            oilExtractor.RestoreOilState(oilPatch.OilContent, oilPatch.IsOilUnlimited);
        }

        structure.RestorePersistentState(vehicle.Id);
        structure.EnterState(
            StructureState.Transforming,
            Fixed64.FromRaw(Fixed64.OneRaw));

        _map.ReplaceEntity(vehicle, structure);

        // Clear the fire before placing the extractor.
        oilPatch?.Extinguish();
        oilPatch?.Occupy(structure.Id);
        _wallConnections.Update();
        return structure;
    }

    /// <summary>
    /// Finds the available oil source occupying the building anchor tile.
    /// </summary>
    /// <param name="position">The prospective oil-extractor position.</param>
    /// <returns>The stable first available source, or <see langword="null"/>.</returns>
    private OilPatch? FindAvailableOilPatch(FixedVector2 position)
    {
        if (!_placementRules.TryGetTile(position, out int column, out int row))
        {
            return null;
        }

        return _map.Entities
            .OfType<OilPatch>()
            .Where(oilPatch =>
                !oilPatch.IsOccupied &&
                _placementRules.OccupiesTile(oilPatch, column, row))
            .OrderBy(oilPatch => oilPatch.Id)
            .FirstOrDefault();
    }

    /// <summary>
    /// Applies damage and enters the destroying state when hit points reach zero.
    /// </summary>
    /// <remarks>
    /// Only the part of the death a structure owns happens here: its lifecycle state and the
    /// wall connections around it. The visible sequence belongs to the destruction system, which
    /// the damage resolver starts for every entity it destroys, so that one blast is scored and
    /// chained by the resolver that owns the tick rather than by a second one created here.
    /// </remarks>
    /// <param name="structureId">The runtime identifier of the target structure.</param>
    /// <param name="damage">The non-negative damage amount.</param>
    /// <param name="deathCause">The visual cause a lethal hit selects.</param>
    /// <returns>The hit points actually removed.</returns>
    public int ApplyDamage(
        Guid structureId,
        int damage,
        EntityDeathCause deathCause = EntityDeathCause.Normal)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(damage);
        StructureEntity structure = FindEntity<StructureEntity>(structureId, "structure");
        if (damage == 0 || structure.State == StructureState.Destroying)
        {
            return 0;
        }

        int appliedDamage = structure.ApplyDamage(damage);
        if (!structure.IsDestroyed)
        {
            return appliedDamage;
        }

        structure.EnterState(StructureState.Destroying, structure.ConstructionProgress);
        structure.BeginDestruction(deathCause);
        _wallConnections.Update();
        return appliedDamage;
    }

    /// <summary>
    /// Starts deliberate reverse construction without producing explosion effects.
    /// </summary>
    /// <param name="structureId">The runtime identifier of the operational or constructing structure.</param>
    public void StartRecycling(Guid structureId)
    {
        StructureEntity structure = FindEntity<StructureEntity>(structureId, "structure");
        bool canRecycle = structure.State == StructureState.Constructing ||
            structure.State == StructureState.Operational && !structure.IsDestroyed;
        if (!canRecycle)
        {
            throw new InvalidOperationException(
                "Only a constructing or intact operational structure can be recycled.");
        }

        BuildingDefinition definition = BuildingDefinitionCatalog.Get(structure.DefinitionId);
        int recyclingRefund = BuildingRecyclingRefundCalculator.Calculate(structure);
        structure.EnterRecyclingState(GetRecyclingTimelineOffset(
            structure.ConstructionProgress,
            definition.ConstructionDurationTicks),
            recyclingRefund);
        _wallConnections.Update();
    }

    /// <summary>
    /// Determines whether an owned structure can start deliberate reverse construction.
    /// </summary>
    /// <param name="structureId">The runtime identifier of the prospective structure.</param>
    /// <param name="ownerId">The player that must own the structure.</param>
    /// <returns>Whether the structure is a constructing or intact operational catalog building.</returns>
    public bool CanRecycleStructure(Guid structureId, int ownerId)
    {
        StructureEntity? structure = _map.Entities.OfType<StructureEntity>()
            .FirstOrDefault(candidate => candidate.Id == structureId);
        return structure is not null &&
            structure.OwnerId == ownerId &&
            (structure.State == StructureState.Constructing ||
                structure.State == StructureState.Operational && !structure.IsDestroyed) &&
            BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out _);
    }

    /// <summary>
    /// Converts construction progress to the matching position on the reverse timeline.
    /// </summary>
    /// <param name="progress">The current normalized construction progress.</param>
    /// <param name="durationTicks">The complete construction duration.</param>
    /// <returns>The elapsed recycling ticks that retain the current visual phase.</returns>
    private static int GetRecyclingTimelineOffset(Fixed64 progress, int durationTicks)
    {
        Int128 scaledProgress = (Int128)progress.RawValue * durationTicks;
        int constructedTicks = (int)((scaledProgress + Fixed64.OneRaw - 1) / Fixed64.OneRaw);
        return durationTicks - constructedTicks;
    }

    /// <summary>
    /// Changes the active visual state of an operational barrier or trap.
    /// </summary>
    /// <param name="structureId">The runtime identifier of the barrier or trap.</param>
    /// <param name="active">Whether its active animation is selected.</param>
    public void SetBarrierActive(Guid structureId, bool active)
    {
        StructureEntity structure = FindEntity<StructureEntity>(structureId, "structure");
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(structure.DefinitionId);
        if (definition.Family != BuildingFamily.Barrier || structure.State != StructureState.Operational)
        {
            throw new InvalidOperationException("Only an operational barrier or trap can be activated.");
        }

        structure.SetActive(active);
    }

    /// <summary>
    /// Advances all structure lifecycles and transient building effects by one deterministic tick.
    /// </summary>
    public void AdvanceTick() => AdvanceTickCore();

    /// <summary>
    /// Advances building state and returns resource credits from recycling completed this tick.
    /// </summary>
    /// <returns>The deterministic recycling credits in entity iteration order.</returns>
    internal IReadOnlyList<BuildingRecyclingRefund> AdvanceTickWithRecyclingRefunds()
    {
        return AdvanceTickCore();
    }

    /// <summary>
    /// Advances building state and collects resource credits before completed structures are removed.
    /// </summary>
    /// <returns>The deterministic recycling credits in entity iteration order.</returns>
    private IReadOnlyList<BuildingRecyclingRefund> AdvanceTickCore()
    {
        var removals = new List<GameEntity>();
        var recyclingRefunds = new List<BuildingRecyclingRefund>();
        foreach (StructureEntity structure in _map.Entities.OfType<StructureEntity>().ToArray())
        {
            bool wasOperational = structure.State == StructureState.Operational;
            if (StructureLifecycle.Advance(structure))
            {
                removals.Add(structure);
                if (structure.State == StructureState.Recycling)
                {
                    recyclingRefunds.Add(new BuildingRecyclingRefund(
                        structure.OwnerId,
                        structure.RecyclingRefund));
                }
            }

            if (!wasOperational && structure.State == StructureState.Operational)
            {
                _powerStationTankerSpawner.SpawnForCompletedStructure(structure);
            }
        }

        foreach (VisualEffectEntity effect in _map.Entities.OfType<VisualEffectEntity>().ToArray())
        {
            effect.AdvanceTick();
            if (effect.IsComplete)
            {
                removals.Add(effect);
            }
        }

        foreach (GameEntity entity in removals.Distinct())
        {
            if (entity is StructureEntity structure)
            {
                ReleaseOilPatch(structure);
                AddGroundDecal(structure);
            }

            _map.RemoveEntity(entity);
        }

        if (removals.Count > 0)
        {
            _wallConnections.Update();
        }

        return recyclingRefunds;
    }

    /// <summary>
    /// Leaves the earthy ground patch of a removed structure behind on the terrain.
    /// </summary>
    /// <remarks>
    /// While the structure stands, the patch is its shadow layer and disappears with it. Destroying
    /// or recycling the structure therefore replaces the layer with a standalone mark at the same
    /// position, which is what stays visible afterwards. Rebuilding on the same spot reuses the
    /// existing mark instead of stacking a second one on top of it.
    /// </remarks>
    /// <param name="structure">The destroyed or recycled structure.</param>
    private void AddGroundDecal(StructureEntity structure)
    {
        if (!BuildingDefinitionCatalog.TryGet(
                structure.DefinitionId,
                out BuildingDefinition? definition) ||
            definition.ShadowAnimationIndex is not int animationIndex)
        {
            return;
        }

        int spriteId = BuildingDefinitionCatalog.ShadowSpriteId;
        if (_map.Entities.OfType<GroundDecalEntity>().Any(decal =>
                decal.Position == structure.Position &&
                decal.SpriteId == spriteId &&
                decal.AnimationIndex == animationIndex))
        {
            return;
        }

        var groundDecal = new GroundDecalEntity(
            structure.Position,
            structure.OwnerId,
            spriteId,
            animationIndex);
        groundDecal.RestorePersistentState(DeterministicEntityId.Derive(
            structure.Id,
            sequence: 0,
            DeterministicEntityId.GroundDecalSalt));
        _map.AddEntity(groundDecal);
    }

    /// <summary>
    /// Makes an oil source visible and available after its extractor is destroyed or removed.
    /// </summary>
    /// <param name="extractor">The destroyed or removed oil-extractor structure.</param>
    private void ReleaseOilPatch(StructureEntity extractor)
    {
        foreach (OilPatch oilPatch in _map.Entities
            .OfType<OilPatch>()
            .Where(oilPatch => oilPatch.OccupyingExtractorId == extractor.Id))
        {
            if (extractor is Building { IsOilExtractor: true } oilExtractor)
            {
                oilPatch.RestoreOilState(
                    oilExtractor.OilContent,
                    oilExtractor.IsOilUnlimited);
            }

            oilPatch.Release(extractor.Id);
            if (extractor.State == StructureState.Destroying)
            {
                oilPatch.Ignite();
            }
        }
    }

    /// <summary>
    /// Finds one map entity by runtime identifier and required subtype.
    /// </summary>
    private TEntity FindEntity<TEntity>(Guid id, string entityName)
        where TEntity : GameEntity
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException($"The {entityName} identifier must not be empty.", nameof(id));
        }

        return _map.Entities.FirstOrDefault(entity => entity.Id == id) as TEntity
            ?? throw new KeyNotFoundException($"The map contains no {entityName} with identifier {id}.");
    }

    /// <summary>
    /// Validates a deterministic identifier for a newly created structure.
    /// </summary>
    private void ValidateNewIdentifier(Guid id)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("The structure identifier must not be empty.", nameof(id));
        }

        if (_map.Entities.Any(entity => entity.Id == id))
        {
            throw new InvalidOperationException($"Entity identifier {id} is already in use.");
        }
    }
}
