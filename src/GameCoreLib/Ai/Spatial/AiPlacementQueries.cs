/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Navigation;
using GameCoreLib.Production;

namespace GameCoreLib.Ai;

/// <summary>Evaluates building, deployment and landing sites.</summary>
internal sealed class AiPlacementQueries(AiSpatialKnowledge knowledge)
{
    private const int OilPatchVisibilityMarginInTiles =
        OilPatch.ConstructionExclusionHorizontalRadius;

    /// <summary>
    /// Evaluates current building placement without revealing hidden occupancy or oil sources.
    /// </summary>
    /// <param name="buildingDefinitionId">The stable building-definition identifier.</param>
    /// <param name="position">The prospective world position.</param>
    /// <returns>The placement status from the observing player's perspective.</returns>
    public AiBuildingPlacementStatus EvaluateBuildingPlacement(
        int buildingDefinitionId,
        FixedVector2 position) =>
        EvaluateBuildingPlacementCore(buildingDefinitionId, position, afterMovingOwnUnits: false);

    /// <summary>Evaluates a missing headquarters site without requiring construction range.</summary>
    /// <param name="buildingDefinitionId">The headquarters definition.</param>
    /// <param name="position">The prospective reconstruction position.</param>
    /// <returns>The placement status based on legally observable terrain and entities.</returns>
    public AiBuildingPlacementStatus EvaluateHeadquartersReconstruction(int buildingDefinitionId, FixedVector2 position) =>
        EvaluateBuildingPlacementCore(buildingDefinitionId, position, afterMovingOwnUnits: false,
            headquartersReconstruction: true);

    /// <summary>Evaluates a visible building site after treating own mobile units as moved away.</summary>
    /// <remarks>The usual construction range, terrain, oil, and known static occupancy rules still apply.</remarks>
    /// <param name="buildingDefinitionId">The building definition.</param>
    /// <param name="position">The prospective construction position.</param>
    /// <returns>Whether the site would be legal after own mobile units leave it.</returns>
    public AiBuildingPlacementStatus EvaluateBuildingPlacementAfterMovingOwnUnits(
        int buildingDefinitionId,
        FixedVector2 position) =>
        EvaluateBuildingPlacementCore(buildingDefinitionId, position, afterMovingOwnUnits: true);

    /// <summary>Applies the same visibility and footprint checks to both building placement queries.</summary>
    /// <param name="buildingDefinitionId">The building definition.</param>
    /// <param name="position">The prospective construction position.</param>
    /// <param name="afterMovingOwnUnits">Whether own mobile units can leave before construction.</param>
    /// <param name="headquartersReconstruction">Whether a missing headquarters needs no producer or range.</param>
    /// <returns>The placement status without revealing unexplored map cells.</returns>
    private AiBuildingPlacementStatus EvaluateBuildingPlacementCore(
        int buildingDefinitionId,
        FixedVector2 position,
        bool afterMovingOwnUnits,
        bool headquartersReconstruction = false)
    {
        knowledge.DecisionScope.EnsureActive();
        if (!BuildingDefinitionCatalog.TryGet(buildingDefinitionId, out BuildingDefinition? definition) ||
            !knowledge.TryGetAnchor(position, out Point anchor))
        {
            return AiBuildingPlacementStatus.CannotPlace;
        }

        Rectangle footprint = definition.Footprint.GetTileBounds(anchor.X, anchor.Y);
        if (!knowledge.IsInsideMap(footprint))
        {
            return AiBuildingPlacementStatus.CannotPlace;
        }

        Rectangle informationArea = definition.RequiresOilPatch
            ? footprint
            : knowledge.ExpandAndClip(footprint, OilPatchVisibilityMarginInTiles);
        if (!knowledge.AllTilesObservable(informationArea))
        {
            return AiBuildingPlacementStatus.Unknown;
        }

        if (headquartersReconstruction)
        {
            return knowledge.State.Production.Players.TryGetValue(knowledge.PlayerId, out PlayerProductionState? player) &&
                HeadquartersReconstructionPolicy.CanStart(knowledge.State.Map, player, buildingDefinitionId, position)
                    ? AiBuildingPlacementStatus.CanPlace
                    : AiBuildingPlacementStatus.CannotPlace;
        }

        bool canPlace = afterMovingOwnUnits
            ? new BuildingPlacementRules(knowledge.State.Map).CanPlaceAfterMovingOwnUnits(
                definition, position, knowledge.PlayerId, knowledge.IsLegallyKnown)
            : new BuildingSystem(knowledge.State.Map).CanPlace(buildingDefinitionId, position, knowledge.PlayerId);
        return canPlace
            ? AiBuildingPlacementStatus.CanPlace
            : AiBuildingPlacementStatus.CannotPlace;
    }

    /// <summary>
    /// Determines whether a computer player may reserve a hypothetical building position.
    /// </summary>
    /// <remarks>
    /// This planning query deliberately omits construction range and the observing player's mobile
    /// units. It applies terrain, bounds, known oil, and legally known static or foreign occupancy
    /// without consulting hidden entities. The caller must validate the site again before issuing
    /// a real construction command.
    /// </remarks>
    /// <param name="buildingDefinitionId">The stable building-definition identifier.</param>
    /// <param name="position">The prospective world position.</param>
    /// <returns>Whether the position can be reserved using the player's current knowledge.</returns>
    public bool CanPlanBuilding(int buildingDefinitionId, FixedVector2 position)
    {
        knowledge.DecisionScope.EnsureActive();
        return BuildingDefinitionCatalog.TryGet(
                buildingDefinitionId,
                out BuildingDefinition? definition) &&
            new BuildingPlacementRules(knowledge.State.Map).CanPlanPlacement(
                definition,
                position,
                knowledge.PlayerId,
                knowledge.IsLegallyKnown);
    }

    /// <summary>
    /// Evaluates whether an owned deployable vehicle may transform at one position.
    /// </summary>
    /// <remarks>
    /// This is the deployment counterpart of <see cref="EvaluateBuildingPlacement"/>, and it is
    /// not the same query: the deploying vehicle is excluded from the occupancy check, so a
    /// candidate the vehicle already stands on is answered on its merits instead of being
    /// rejected by the vehicle itself. Without that a computer player cannot score sites at all.
    /// </remarks>
    /// <param name="vehicleId">The owned deployable vehicle.</param>
    /// <param name="position">The prospective replacement-building position.</param>
    /// <returns>The deployment status from the observing player's perspective.</returns>
    public AiBuildingPlacementStatus EvaluateDeploymentSite(Guid vehicleId, FixedVector2 position)
    {
        knowledge.DecisionScope.EnsureActive();
        Vehicle? vehicle = knowledge.State.Map.TryGetEntity(vehicleId, out GameEntity? entity) &&
            entity is Vehicle candidate && candidate.OwnerId == knowledge.PlayerId && !candidate.IsDestroyed
                ? candidate
                : null;
        if (vehicle is null ||
            !BuildingDefinitionCatalog.TryGetByDeploymentVehicleId(
                vehicle.DefinitionId,
                out BuildingDefinition? definition) ||
            !knowledge.TryGetAnchor(position, out Point anchor))
        {
            return AiBuildingPlacementStatus.CannotPlace;
        }

        Rectangle footprint = definition.Footprint.GetTileBounds(anchor.X, anchor.Y);
        if (!knowledge.IsInsideMap(footprint))
        {
            return AiBuildingPlacementStatus.CannotPlace;
        }

        Rectangle informationArea = definition.RequiresOilPatch || definition.Family != BuildingFamily.Normal
            ? footprint
            : knowledge.ExpandAndClip(footprint, OilPatchVisibilityMarginInTiles);
        if (!knowledge.AllTilesObservable(informationArea))
        {
            return AiBuildingPlacementStatus.Unknown;
        }

        return new BuildingSystem(knowledge.State.Map).CanDeployVehicleAt(vehicleId, position)
            ? AiBuildingPlacementStatus.CanPlace
            : AiBuildingPlacementStatus.CannotPlace;
    }

    /// <summary>
    /// Evaluates whether an aircraft may touch down on one tile without revealing hidden state.
    /// </summary>
    /// <remarks>
    /// Aircraft cross every terrain but land only where a ground vehicle could stand, so a
    /// destination that forbids landing has to be replaced by the bot before it moves there.
    /// </remarks>
    /// <param name="unitDefinitionId">The stable aircraft-definition identifier.</param>
    /// <param name="anchor">The prospective landing anchor tile.</param>
    /// <param name="landingAircraftId">
    /// The aircraft allowed to occupy the result, so that a parked aircraft does not block itself.
    /// </param>
    /// <returns>The landing status from the observing player's perspective.</returns>
    public AiLandingSiteStatus EvaluateLandingSite(
        int unitDefinitionId,
        Point anchor,
        Guid? landingAircraftId = null)
    {
        knowledge.DecisionScope.EnsureActive();
        if (!UnitDefinitionCatalog.TryGet(unitDefinitionId, out UnitDefinition? definition) ||
            definition.MovementType != UnitMovementType.Air)
        {
            return AiLandingSiteStatus.CannotLand;
        }

        Rectangle footprint = UnitNavigationGrid.GetFootprintBounds(
            anchor,
            definition.NavigationSizeInTiles);
        if (!knowledge.IsInsideMap(footprint))
        {
            return AiLandingSiteStatus.CannotLand;
        }

        if (!knowledge.AllTilesObservable(footprint))
        {
            return AiLandingSiteStatus.Unknown;
        }

        IReadOnlyDictionary<Point, Guid> occupancy = knowledge.GetKnownGroundOccupancy();
        for (int row = footprint.Top; row < footprint.Bottom; row++)
        {
            for (int column = footprint.Left; column < footprint.Right; column++)
            {
                var cell = new Point(column, row);
                if (knowledge.KnownStructureObstacles[column, row] ||
                    !TerrainMovementCatalog.IsPassable(
                        AircraftFlightRules.LandingTerrainMask,
                        knowledge.MapView.GetTerrain(column, row)) ||
                    (occupancy.TryGetValue(cell, out Guid occupantId) &&
                        occupantId != landingAircraftId))
                {
                    return AiLandingSiteStatus.CannotLand;
                }
            }
        }

        return AiLandingSiteStatus.CanLand;
    }
}
