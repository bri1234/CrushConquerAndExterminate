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
using GameCoreLib.Docking;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Production;

namespace GameCoreLib.Buildings;

/// <summary>
/// Creates the faction-specific free tanker when a power station becomes operational.
/// </summary>
internal sealed class PowerStationTankerSpawner
{
    private readonly GameMap _map;
    private readonly UnitSpawnPositionResolver _positionResolver;

    /// <summary>
    /// Creates a tanker spawner for one game map.
    /// </summary>
    /// <param name="map">The map receiving completed tanker units.</param>
    internal PowerStationTankerSpawner(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
        _positionResolver = new UnitSpawnPositionResolver(map);
    }

    /// <summary>
    /// Spawns the free faction tanker when the completed structure is a power station.
    /// </summary>
    /// <remarks>
    /// The tanker appears next to the station's approach cell, where tankers dock, rather than at
    /// whichever corner of the footprint the scan reaches first. On the converted single-player
    /// maps that corner was often a niche between cliffs or a pocket the station closed off, and
    /// the tanker never left it.
    /// </remarks>
    /// <param name="structure">The structure that has just become operational.</param>
    internal void SpawnForCompletedStructure(StructureEntity structure)
    {
        ArgumentNullException.ThrowIfNull(structure);
        int? tankerDefinitionId = GetTankerDefinitionId(structure.DefinitionId);
        if (tankerDefinitionId is not int definitionId)
        {
            return;
        }

        UnitDefinition tankerDefinition = UnitDefinitionCatalog.Get(definitionId);
        BuildingDefinition powerStationDefinition = BuildingDefinitionCatalog.Get(
            structure.DefinitionId);
        Point anchor = UnitNavigationGrid.GetContainingCell(structure.Position);
        Rectangle sourceBounds = powerStationDefinition.Footprint.GetTileBounds(anchor.X, anchor.Y);
        FixedVector2? dock = DockingProfileCatalog.TryGet(structure.DefinitionId, out DockingProfile profile)
            ? UnitNavigationGrid.GetWorldPosition(new Point(
                anchor.X + profile.ApproachTileOffset.X,
                anchor.Y + profile.ApproachTileOffset.Y))
            : null;
        FixedVector2? spawnPosition = _positionResolver.FindNearestFreePosition(
            tankerDefinition,
            sourceBounds,
            dock);
        if (spawnPosition is not FixedVector2 position)
        {
            return;
        }

        Guid tankerId = CreateTankerId(structure.Id);
        if (_map.Entities.Any(entity => entity.Id == tankerId))
        {
            throw new InvalidOperationException(
                $"Free tanker identifier {tankerId} is already in use.");
        }

        MobileEntity tanker = UnitFactory.Create(
            tankerDefinition,
            position,
            structure.OwnerId,
            tankerId,
            armorUpgradeLevel: 0);

        // The free tanker starts its shuttle at the station that supplied it, which keeps its
        // first round trip short without waiting for the route planner to rate every candidate.
        if (tanker is Vehicle { IsTanker: true } freeTanker)
        {
            freeTanker.AssignTankerShuttle(oilExtractorId: null, powerStationId: structure.Id);
        }

        _map.AddEntity(tanker);
    }

    /// <summary>
    /// Resolves the faction-specific free tanker supplied with a power station.
    /// </summary>
    /// <param name="structureDefinitionId">The building definition identifier.</param>
    /// <returns>The tanker definition identifier, or <see langword="null"/> for other buildings.</returns>
    internal static int? GetTankerDefinitionId(int structureDefinitionId) =>
        PowerStationEconomy.GetFreeTankerDefinitionId(structureDefinitionId);

    /// <summary>
    /// Derives the deterministic free-tanker identifier from its power station.
    /// </summary>
    /// <param name="structureId">The completed power-station identifier.</param>
    /// <returns>A stable non-empty tanker identifier.</returns>
    private static Guid CreateTankerId(Guid structureId) =>
        DeterministicEntityId.Derive(structureId, 0, DeterministicEntityId.TankerSalt);
}
