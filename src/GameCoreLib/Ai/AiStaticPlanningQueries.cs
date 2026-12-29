/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Buildings;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Production;

namespace GameCoreLib.Ai;

/// <summary>
/// Exposes static terrain and level-oil rules to non-mutating planning tools.
/// </summary>
/// <remarks>
/// The query intentionally ignores every live unit and structure. It is intended for debug
/// planning against a level definition, not for issuing game commands. Callers must materialize
/// their results immediately and must not retain this wrapper as planning state.
/// </remarks>
public sealed class AiStaticPlanningQueries
{
    private readonly GameMap _map;
    private readonly BuildingPlacementRules _buildingPlacement;

    /// <summary>Creates static planning queries for one level map.</summary>
    /// <param name="map">The level map whose terrain and oil-source locations are inspected.</param>
    public AiStaticPlanningQueries(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
        _buildingPlacement = new BuildingPlacementRules(map);
    }

    /// <summary>Gets whether static level rules permit one hypothetical building.</summary>
    /// <param name="buildingDefinitionId">The stable building-definition identifier.</param>
    /// <param name="position">The prospective world position.</param>
    /// <returns>Whether bounds, terrain, and level oil sources permit the building.</returns>
    public bool CanPlanBuilding(int buildingDefinitionId, FixedVector2 position) =>
        BuildingDefinitionCatalog.TryGet(
            buildingDefinitionId,
            out BuildingDefinition? definition) &&
        _buildingPlacement.CanPlanStaticPlacement(definition, position);

    /// <summary>Gets whether a unit footprint can occupy one anchor on static terrain.</summary>
    /// <param name="unitDefinitionId">The stable unit-definition identifier.</param>
    /// <param name="anchor">The prospective navigation anchor.</param>
    /// <returns>Whether bounds and terrain permit the complete footprint.</returns>
    public bool IsTerrainPassable(int unitDefinitionId, Point anchor)
    {
        if (!UnitDefinitionCatalog.TryGet(unitDefinitionId, out UnitDefinition? definition))
        {
            return false;
        }

        Rectangle footprint = UnitNavigationGrid.GetFootprintBounds(
            anchor,
            definition.NavigationSizeInTiles);
        if (!UnitNavigationGrid.IsInsideMap(_map, footprint))
        {
            return false;
        }

        for (int row = footprint.Top; row < footprint.Bottom; row++)
        {
            for (int column = footprint.Left; column < footprint.Right; column++)
            {
                if (definition.MovementType != UnitMovementType.Air &&
                    !TerrainMovementCatalog.IsPassable(
                        definition,
                        _map.Tiles[column, row].Terrain))
                {
                    return false;
                }
            }
        }

        return true;
    }
}
