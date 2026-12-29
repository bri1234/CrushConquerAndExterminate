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

using GameAi.AiBotArgon.Managers.Production;
using GameCoreLib.Ai;
using GameCoreLib.Enums;
using GameCoreLib.Production;

namespace GameAi.AiBotArgon.BuildGoals;

/// <summary>Ensures a number of buildings are started and eventually operational.</summary>
internal sealed class BuildingGoal(int index, int definitionId, int count, BudgetClass budgetClass)
    : BuildGoal(index, definitionId, budgetClass)
{
    /// <inheritdoc/>
    protected override bool IsStarted(AiWorldView world)
    {
        HashSet<Guid> startedIds = world.OwnStructureObservations
            .Where(structure => structure.DefinitionId == DefinitionId &&
                structure.State is not (StructureState.Destroying or StructureState.Recycling))
            .Select(structure => structure.Id)
            .ToHashSet();

        int startedCount = startedIds.Count;
        foreach (AiProductionOrderObservation order in world.OwnOrders)
        {
            if (order.Kind != ProductionOrderKind.Product || order.DefinitionId != DefinitionId)
            {
                continue;
            }

            if (order.TargetEntityId is not Guid targetId || startedIds.Add(targetId))
            {
                startedCount++;
            }
        }

        return startedCount >= count;
    }

    /// <inheritdoc/>
    protected override bool IsOperational(AiWorldView world) => world.OwnStructureObservations.Count(structure =>
        structure.DefinitionId == DefinitionId && structure.State == StructureState.Operational) >= count;

    /// <inheritdoc/>
    protected override bool IsCompleted(AiWorldView world) => IsOperational(world);

    /// <inheritdoc/>
    protected override bool NeedsRequest(AiWorldView world) => !IsStarted(world);

    /// <inheritdoc/>
    protected override ProductionRequest CreateRequest() =>
        new(Guid.NewGuid(), ProductionRequestKind.Build, DefinitionId, Class: Class);
}
