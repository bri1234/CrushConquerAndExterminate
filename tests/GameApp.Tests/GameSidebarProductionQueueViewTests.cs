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

using GameApp.Sidebar;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies the sidebar aggregation of one player's queued unit production.
/// </summary>
public sealed class GameSidebarProductionQueueViewTests
{
    /// <summary>
    /// Keeps the counter and progress of one product separate for every producing building.
    /// </summary>
    [Fact]
    public void CountersOfOneProductStaySeparatePerProducer()
    {
        ProductionOrder[] orders =
        [
            CreateUnitOrder(
                orderSeed: 1,
                playerId: 1,
                producerSeed: 10,
                definitionId: 6,
                remainingCost: 50,
                remainingCount: 2),
            CreateUnitOrder(
                orderSeed: 2,
                playerId: 1,
                producerSeed: 11,
                definitionId: 6,
                remainingCost: 90,
                remainingCount: 3),
        ];

        IReadOnlyDictionary<GameSidebarProductionQueueKey, GameSidebarProductionQueueEntry> entries =
            GameSidebarProductionQueueView.Create(orders, playerId: 1);

        GameSidebarProductionQueueEntry first = GameSidebarProductionQueueView.Get(
            entries,
            CreateId(10),
            6);
        Assert.Equal(2, first.Count);
        Assert.Equal(Fixed64.OneRaw / 2, first.Progress.RawValue);

        GameSidebarProductionQueueEntry second = GameSidebarProductionQueueView.Get(
            entries,
            CreateId(11),
            6);
        Assert.Equal(3, second.Count);
        Assert.Equal(Fixed64.OneRaw / 10, second.Progress.RawValue);

        Assert.Equal(0, GameSidebarProductionQueueView.Get(entries, CreateId(12), 6).Count);
    }

    /// <summary>
    /// Ignores orders of other players, building sites, and upgrades.
    /// </summary>
    [Fact]
    public void ForeignPlayersBuildingSitesAndUpgradesAreIgnored()
    {
        ProductionOrder[] orders =
        [
            CreateUnitOrder(
                orderSeed: 3,
                playerId: 2,
                producerSeed: 10,
                definitionId: 6,
                remainingCost: 10,
                remainingCount: 4),
            ProductionOrder.Restore(
                CreateId(4),
                playerId: 1,
                CreateId(10),
                ProductionOrderKind.Product,
                definitionId: 75,
                CreateId(20),
                totalCost: 400,
                remainingCost: 200,
                remainingCount: 1,
                completedCount: 0,
                progressAccumulator: 0,
                baseTickRate: 86),
            ProductionOrder.Restore(
                CreateId(5),
                playerId: 1,
                CreateId(10),
                ProductionOrderKind.BuildingUpgrade,
                definitionId: 75,
                CreateId(10),
                totalCost: 500,
                remainingCost: 250,
                remainingCount: 1,
                completedCount: 0,
                progressAccumulator: 0,
                baseTickRate: 86),
        ];

        IReadOnlyDictionary<GameSidebarProductionQueueKey, GameSidebarProductionQueueEntry> entries =
            GameSidebarProductionQueueView.Create(orders, playerId: 1);

        Assert.Empty(entries);
        Assert.Equal(0, GameSidebarProductionQueueView.Get(entries, CreateId(10), 6).Count);
        Assert.Equal(
            Fixed64.Zero,
            GameSidebarProductionQueueView.Get(entries, CreateId(10), 75).Progress);
    }

    /// <summary>
    /// Creates one restored repeatable unit order without a construction site.
    /// </summary>
    private static ProductionOrder CreateUnitOrder(
        int orderSeed,
        int playerId,
        int producerSeed,
        int definitionId,
        int remainingCost,
        int remainingCount) =>
        ProductionOrder.Restore(
            CreateId(orderSeed),
            playerId,
            CreateId(producerSeed),
            ProductionOrderKind.Product,
            definitionId,
            targetEntityId: null,
            totalCost: 100,
            remainingCost,
            remainingCount,
            completedCount: 0,
            progressAccumulator: 0,
            baseTickRate: 86);

    /// <summary>
    /// Creates a deterministic non-empty identifier from a small integer.
    /// </summary>
    private static Guid CreateId(int value)
    {
        Span<byte> bytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(bytes, value);
        bytes[15] = 1;
        return new Guid(bytes);
    }
}
