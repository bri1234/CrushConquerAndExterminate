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

using GameCoreLib.Buildings;
using GameCoreLib.Numerics;

namespace GameApp.BuildingInteraction;

/// <summary>
/// Describes the building preview currently shown below the map cursor.
/// </summary>
/// <param name="DefinitionId">The selected building definition.</param>
/// <param name="OwnerId">The local player who would own the building.</param>
/// <param name="Position">The tile-snapped world position.</param>
/// <param name="Placement">The complete per-tile and overall placement evaluation.</param>
internal readonly record struct BuildingPlacementPreview(
    int DefinitionId,
    int OwnerId,
    FixedVector2 Position,
    BuildingPlacementEvaluation Placement);
