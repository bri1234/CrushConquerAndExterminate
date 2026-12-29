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

using GameApp.GameScreen;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using Microsoft.Xna.Framework;

namespace GameApp.BuildingInteraction;

/// <summary>
/// Resolves an owned mobile headquarters that can transform below the map pointer.
/// </summary>
internal static class HeadquartersDeploymentTargetResolver
{
    /// <summary>
    /// Finds the topmost valid mobile-headquarters deployment target.
    /// </summary>
    /// <param name="map">The current deterministic game map.</param>
    /// <param name="ownerId">The local player that must own the vehicle.</param>
    /// <param name="worldPosition">The pointer position in world pixels.</param>
    /// <param name="selectedEntityIds">The identifiers selected by the local player.</param>
    /// <returns>The deployable vehicle, or <see langword="null"/>.</returns>
    internal static Vehicle? Resolve(
        GameMap map,
        int ownerId,
        Point worldPosition,
        IReadOnlySet<Guid> selectedEntityIds)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(selectedEntityIds);
        ArgumentOutOfRangeException.ThrowIfNegative(ownerId);
        Vehicle? vehicle = EntitySelectionHitTester.FindTopmost(
            map.Entities,
            worldPosition) as Vehicle;
        return vehicle is not null &&
            selectedEntityIds.Contains(vehicle.Id) &&
            new BuildingSystem(map).CanDeployHeadquarters(vehicle.Id, ownerId)
                ? vehicle
                : null;
    }
}
