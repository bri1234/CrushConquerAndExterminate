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
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameApp.GameScreen;

/// <summary>
/// Resolves health, tanker-content, and technology presentation data for a selected entity.
/// </summary>
internal static class EntitySelectionStatusResolver
{
    /// <summary>
    /// Creates the presentation state for one selected unit or building.
    /// </summary>
    /// <param name="entity">The selected entity.</param>
    /// <param name="players">The active production states keyed by player identifier.</param>
    /// <param name="producerNumber">The sidebar column number of a local production building.</param>
    /// <param name="controlGroup">The numbered group the unit belongs to, when it belongs to one.</param>
    /// <returns>The resolved local selection status.</returns>
    internal static EntitySelectionStatus Resolve(
        GameEntity entity,
        IReadOnlyDictionary<int, PlayerProductionState> players,
        int? producerNumber = null,
        int? controlGroup = null,
        GameMap? map = null)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(players);

        int hitPoints = entity is DamageableEntity damageable ? damageable.HitPoints : 1;
        int maximumHitPoints = entity is DamageableEntity maximumDamageable
            ? maximumDamageable.MaximumHitPoints
            : 1;
        bool isBuilding = entity is StructureEntity or TechBunker;
        int technologyLevel = entity is Building { IsOilExtractor: false } building
            ? building.UpgradeLevel
            : 0;
        int? tankContent = entity is Vehicle { IsTanker: true } tanker
            ? tanker.TankContent
            : null;
        int? oilContent = entity switch
        {
            OilPatch oilPatch => oilPatch.OilContent,
            Building { IsOilExtractor: true } oilExtractor => oilExtractor.OilContent,
            _ => null,
        };

        int? transportCapacity = map is not null &&
            entity is MobileEntity transporter &&
            TransportSystem.GetCapacity(transporter) is int capacity and > 0
            ? capacity
            : null;

        return new EntitySelectionStatus(
            EntitySelectionHitTester.GetWorldBounds(entity),
            hitPoints,
            maximumHitPoints,
            isBuilding,
            technologyLevel,
            tankContent,
            tankContent.HasValue ? Vehicle.MaximumTankerContent : null,
            oilContent,
            oilContent.HasValue ? OilPatch.MaximumOilContent : null,
            producerNumber,
            entity is Building { RallyPoint: FixedVector2 rallyPoint }
                ? new Point(
                    (int)rallyPoint.X.ToSingle(),
                    (int)rallyPoint.Y.ToSingle())
                : null,
            controlGroup,
            transportCapacity is null
                ? null
                : transportCapacity - TransportSystem.GetFreeCapacity(
                    map!,
                    (MobileEntity)entity),
            transportCapacity,
            entity is MobileEntity { RouteWaypoints.Count: > 0 } routed
                ? routed.RouteWaypoints
                    .Select(waypoint => new Point(
                        (int)waypoint.X.ToSingle(),
                        (int)waypoint.Y.ToSingle()))
                    .ToArray()
                : null,
            entity is MobileEntity routedUnit ? routedUnit.RoutePathId : 0u);
    }

}
