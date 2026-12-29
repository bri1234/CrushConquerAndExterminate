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

using GameCoreLib.Production;

namespace GameAi.AiBotArgon.Perception;

/// <summary>
/// Summarizes what this player has learned about one enemy mobile unit type.
/// </summary>
/// <remarks>
/// Individual enemy units move and are rarely worth remembering by identity, but the fact that
/// a type was fielded at all does not expire: it is the evidence a counter-composition is built
/// from. The largest number seen at one time is a lower bound on the opponent's investment.
/// </remarks>
/// <param name="DefinitionId">The stable unit-definition identifier.</param>
/// <param name="Kind">The produced unit kind of that definition.</param>
/// <param name="FirstSeenTick">The tick at which this type was first observed.</param>
/// <param name="LastSeenTick">The tick at which this type was most recently observed.</param>
/// <param name="MaximumCountSeen">The largest number of this type observed at one tick.</param>
public sealed record EnemyUnitSighting(
    int DefinitionId,
    ProductionProductKind Kind,
    int FirstSeenTick,
    int LastSeenTick,
    int MaximumCountSeen);
