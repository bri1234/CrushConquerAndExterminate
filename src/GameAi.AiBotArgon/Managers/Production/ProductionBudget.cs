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

using GameAi.AiBotArgon.Managers.Units;
using GameCoreLib.Ai;
using GameCoreLib.Enums;
using GameCoreLib.Production;

namespace GameAi.AiBotArgon.Managers.Production;

/// <summary>Computes the resources each spending class may use.</summary>
/// <remarks>
/// The game pays a running order's current copy gradually and every queued copy in full, so the resources minus what
/// the running orders still need are uncommitted. A request still waiting for its command, and a manager's explicit
/// reservation, keep their price from every lower <see cref="BudgetClass"/>. A manager sizes a new request by what is
/// free in its own class; requests of its own class are its own business, as the turns of camp and army show.
/// Every price here is what this player really pays. Comparing products with each other, or valuing an enemy, needs
/// only the catalog prices.
/// </remarks>
internal static class ProductionBudget
{
    /// <summary>Gets the resources that no running production order still needs.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <returns>The resources minus what the running orders still have to pay.</returns>
    internal static int Uncommitted(AiWorldView world) =>
        world.Resources - world.OwnOrders.Where(order => !order.IsPaused)
            .Sum(order => order.RemainingCost + Math.Max(0, order.RemainingCount - 1) * order.TotalCost);

    /// <summary>Gets the resources free for one class.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="budgetClass">The class asking.</param>
    /// <param name="claims">The prices of waiting requests and the reservations, with their classes.</param>
    /// <returns>The uncommitted resources minus every claim of a higher class; negative when they are overdrawn.</returns>
    internal static int Free(AiWorldView world, BudgetClass budgetClass,
        IEnumerable<(BudgetClass Class, int Amount)> claims) =>
        Uncommitted(world) - claims.Where(claim => claim.Class > budgetClass).Sum(claim => claim.Amount);

    /// <summary>Gets the full price of a request.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="request">The request.</param>
    /// <returns>The price of every requested copy, or of the upgrade.</returns>
    internal static int Price(AiWorldView world, ProductionRequest request) =>
        request.Kind == ProductionRequestKind.Upgrade
            ? UpgradePrice(world)
            : world.GetProductionCost(request.Design?.TotalCost ?? ProductionDefinitionCatalog.Get(request.DefinitionId).Cost) *
                request.Quantity;

    /// <summary>Gets the price of one copy of a regular product.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="definitionId">The product.</param>
    /// <returns>What this player pays for one copy.</returns>
    internal static int Price(AiWorldView world, int definitionId) =>
        world.GetProductionCost(ProductionDefinitionCatalog.Get(definitionId).Cost);

    /// <summary>Gets the price of one copy of a unit candidate.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="candidate">The regular product or prototype design.</param>
    /// <returns>What this player pays for one copy.</returns>
    internal static int Price(AiWorldView world, UnitCandidate candidate) =>
        world.GetProductionCost(candidate.Cost);

    /// <summary>Gets the price of the next building upgrade, which the research building's level decides.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <returns>The price; without an operational research building, the price of its first level.</returns>
    internal static int UpgradePrice(AiWorldView world)
    {
        AiStructureObservation? research = world.OwnStructureObservations.FirstOrDefault(structure =>
            UpgradeEffectResolver.IsResearchBuilding(structure.DefinitionId) &&
            structure.State == StructureState.Operational);
        return world.GetProductionCost(UpgradeEffectResolver.GetUpgradeCost(research?.UpgradeLevel ?? 0));
    }
}
