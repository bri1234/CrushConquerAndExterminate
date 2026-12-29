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

using Microsoft.Xna.Framework;

namespace GameApp.GameScreen;

/// <summary>
/// Contains the local presentation state of one selected unit or building.
/// </summary>
/// <param name="WorldBounds">The logical entity bounds in world pixels.</param>
/// <param name="HitPoints">The current hit points.</param>
/// <param name="MaximumHitPoints">The maximum hit points.</param>
/// <param name="IsBuilding">Whether five technology fields are displayed.</param>
/// <param name="TechnologyLevel">The number of active technology fields from zero through five.</param>
/// <param name="TankContent">The current tanker content, or <see langword="null"/> for other entities.</param>
/// <param name="MaximumTankContent">The tanker capacity, or <see langword="null"/> for other entities.</param>
/// <param name="OilContent">The remaining oil-source or extractor content, or <see langword="null"/>.</param>
/// <param name="MaximumOilContent">The oil-source or extractor capacity, or <see langword="null"/>.</param>
/// <param name="ProducerNumber">
/// The one-based sidebar column number of a local unit-production building, or
/// <see langword="null"/> for every other entity.
/// </param>
/// <param name="RallyPoint">
/// The world position finished units gather at, or <see langword="null"/> when the entity is
/// not a producing building or has no gathering point.
/// </param>
/// <param name="ControlGroup">
/// The digit of the numbered group the unit belongs to, or <see langword="null"/> when it
/// belongs to none.
/// </param>
/// <param name="UsedTransportCapacity">
/// The places taken inside a transport assembly, or <see langword="null"/> for every entity
/// that carries nobody.
/// </param>
/// <param name="TransportCapacity">
/// The places a transport assembly offers, or <see langword="null"/> for every other entity.
/// </param>
/// <param name="RoutePoints">
/// The stops still to be driven of the route the player laid out, or <see langword="null"/>
/// for a unit without one.
/// </param>
/// <param name="RoutePathId">
/// The identifier shared by the units of one route, or zero without a route. The overlay draws
/// one line per identifier so a selected group shows a single path.
/// </param>
internal readonly record struct EntitySelectionStatus(
    Rectangle WorldBounds,
    int HitPoints,
    int MaximumHitPoints,
    bool IsBuilding,
    int TechnologyLevel,
    int? TankContent = null,
    int? MaximumTankContent = null,
    int? OilContent = null,
    int? MaximumOilContent = null,
    int? ProducerNumber = null,
    Point? RallyPoint = null,
    int? ControlGroup = null,
    int? UsedTransportCapacity = null,
    int? TransportCapacity = null,
    IReadOnlyList<Point>? RoutePoints = null,
    uint RoutePathId = 0);
