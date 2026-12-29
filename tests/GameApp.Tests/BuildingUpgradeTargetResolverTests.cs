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

using GameApp.BuildingInteraction;
using GameApp.GameScreen;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies upgrade-mode cursor decisions for selected research buildings.
/// </summary>
public sealed class BuildingUpgradeTargetResolverTests
{
    /// <summary>
    /// Offers an upgrade for a supported owned building while a research building is selected.
    /// </summary>
    [Fact]
    public void UpgradeableOwnedBuildingIsAvailable()
    {
        (GameMap map, PlayerProductionState player, Building research, Building target) =
            CreateScenario(targetDefinitionId: 75);

        BuildingUpgradeTarget result = Assert.IsType<BuildingUpgradeTarget>(
            Resolve(map, player, research, target));

        Assert.Equal(BuildingUpgradeTargetMode.Available, result.Mode);
        Assert.Equal(research.Id, result.ResearchBuildingId);
        Assert.Equal(target.Id, result.TargetBuildingId);
    }

    /// <summary>
    /// Uses the unavailable cursor for a building family without upgrade support.
    /// </summary>
    [Fact]
    public void UnsupportedBuildingIsUnavailable()
    {
        (GameMap map, PlayerProductionState player, Building research, Building target) =
            CreateScenario(targetDefinitionId: 87);

        BuildingUpgradeTarget result = Assert.IsType<BuildingUpgradeTarget>(
            Resolve(map, player, research, target));

        Assert.Equal(BuildingUpgradeTargetMode.Unavailable, result.Mode);
    }

    /// <summary>
    /// Uses the unavailable cursor after the target reaches the lobby technology limit.
    /// </summary>
    [Fact]
    public void BuildingAtMatchTechnologyLimitIsUnavailable()
    {
        var map = new GameMap(16, 8);
        var player = new PlayerProductionState(
            1,
            GameSpriteFaction.Remnants,
            resources: 350,
            maximumTechnologyLevel: 1);
        Building research = AddBuilding(map, 99, 1, 1, player.PlayerId);
        Building target = AddBuilding(map, 75, 5, 1, player.PlayerId);
        var production = new ProductionSystem(map, [player]);
        production.StartBuildingUpgrade(
            CreateId(7),
            player.PlayerId,
            research.Id,
            target.Id);
        for (int tick = 0; production.Orders.Count > 0 && tick < 600; tick++)
        {
            production.AdvanceTick();
        }

        BuildingUpgradeTarget result = Assert.IsType<BuildingUpgradeTarget>(
            Resolve(map, player, research, target, production.Orders));

        Assert.Equal(1, target.UpgradeLevel);
        Assert.Equal(BuildingUpgradeTargetMode.Unavailable, result.Mode);
    }

    /// <summary>
    /// Offers cancellation only over the active target and rejects every other target.
    /// </summary>
    [Fact]
    public void ActiveUpgradeCanOnlyBeCancelledAtItsTarget()
    {
        (GameMap map, PlayerProductionState player, Building research, Building target) =
            CreateScenario(targetDefinitionId: 75);
        Building other = AddBuilding(map, 78, 8, 1, player.PlayerId);
        var production = new ProductionSystem(map, [player]);
        ProductionOrder order = production.StartBuildingUpgrade(
            CreateId(5),
            player.PlayerId,
            research.Id,
            target.Id);

        BuildingUpgradeTarget activeTarget = Assert.IsType<BuildingUpgradeTarget>(
            Resolve(map, player, research, target, production.Orders));
        BuildingUpgradeTarget otherTarget = Assert.IsType<BuildingUpgradeTarget>(
            Resolve(map, player, research, other, production.Orders));

        Assert.Equal(BuildingUpgradeTargetMode.Cancel, activeTarget.Mode);
        Assert.Equal(order.Id, activeTarget.OrderId);
        Assert.Equal(BuildingUpgradeTargetMode.Unavailable, otherTarget.Mode);
    }

    /// <summary>
    /// Makes the retained target available again after its upgrade is paused.
    /// </summary>
    [Fact]
    public void PausedUpgradeTargetIsAvailableForResume()
    {
        (GameMap map, PlayerProductionState player, Building research, Building target) =
            CreateScenario(targetDefinitionId: 75);
        var production = new ProductionSystem(map, [player]);
        ProductionOrder order = production.StartBuildingUpgrade(
            CreateId(6),
            player.PlayerId,
            research.Id,
            target.Id);
        production.PauseBuildingUpgrade(order.Id, player.PlayerId);

        BuildingUpgradeTarget result = Assert.IsType<BuildingUpgradeTarget>(
            Resolve(map, player, research, target, production.Orders));

        Assert.Equal(BuildingUpgradeTargetMode.Available, result.Mode);
    }

    /// <summary>
    /// Offers another supported target after the previous upgrade is paused.
    /// </summary>
    [Fact]
    public void PausedUpgradeDoesNotOccupyActiveSlot()
    {
        (GameMap map, PlayerProductionState player, Building research, Building target) =
            CreateScenario(targetDefinitionId: 75);
        Building other = AddBuilding(map, 78, 8, 1, player.PlayerId);
        var production = new ProductionSystem(map, [player]);
        ProductionOrder order = production.StartBuildingUpgrade(
            CreateId(8),
            player.PlayerId,
            research.Id,
            target.Id);
        production.PauseBuildingUpgrade(order.Id, player.PlayerId);

        BuildingUpgradeTarget result = Assert.IsType<BuildingUpgradeTarget>(
            Resolve(map, player, research, other, production.Orders));

        Assert.Equal(BuildingUpgradeTargetMode.Available, result.Mode);
    }

    /// <summary>A paused weapons upgrade reserves the faction level across all input paths.</summary>
    [Fact]
    public void PausedWeaponsUpgradeBlocksAnotherArmory()
    {
        var (map, player, research, target) = CreateScenario(targetDefinitionId: 81);
        Building other = AddBuilding(map, 81, 8, 1, player.PlayerId);
        var production = new ProductionSystem(map, [player]);
        ProductionOrder order = production.StartBuildingUpgrade(CreateId(8), player.PlayerId, research.Id, target.Id);
        production.PauseBuildingUpgrade(order.Id, player.PlayerId);

        var cursor = Assert.IsType<BuildingUpgradeTarget>(Resolve(map, player, research, other, production.Orders));
        Assert.Equal(BuildingUpgradeTargetMode.Unavailable, cursor.Mode);
        Assert.Throws<InvalidOperationException>(() =>
            production.StartBuildingUpgrade(CreateId(9), player.PlayerId, research.Id, other.Id));
        Assert.True(Assert.Single(production.Orders).IsPaused);
    }

    /// <summary>
    /// Resolves one target with the selected research building and optional live orders.
    /// </summary>
    private static BuildingUpgradeTarget? Resolve(
        GameMap map,
        PlayerProductionState player,
        Building research,
        Building target,
        IReadOnlyList<ProductionOrder>? orders = null)
    {
        // The click has to land on the ground the building stands on, which is the smaller of
        // its two areas and the one the pointer is answered by.
        Rectangle bounds = EntitySelectionHitTester.GetPointerBounds(target);
        return BuildingUpgradeTargetResolver.Resolve(
            map,
            new Dictionary<int, PlayerProductionState> { [player.PlayerId] = player },
            orders ?? [],
            player.PlayerId,
            new HashSet<Guid> { research.Id },
            bounds.Center);
    }

    /// <summary>
    /// Creates an owned research building and one separated target building.
    /// </summary>
    private static (GameMap Map, PlayerProductionState Player, Building Research, Building Target)
        CreateScenario(int targetDefinitionId)
    {
        var map = new GameMap(16, 8);
        var player = new PlayerProductionState(1, GameSpriteFaction.Remnants, 1000);
        Building research = AddBuilding(map, 99, 1, 1, player.PlayerId);
        Building target = AddBuilding(map, targetDefinitionId, 5, 1, player.PlayerId);
        return (map, player, research, target);
    }

    /// <summary>
    /// Adds one regular building with a stable identity.
    /// </summary>
    private static Building AddBuilding(
        GameMap map,
        int definitionId,
        int column,
        int row,
        int ownerId)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        var building = new Building(
            FixedVector2.FromPixels(column * MapTile.WidthInPixels, row * MapTile.HeightInPixels),
            definition.MaximumHitPoints,
            ownerId,
            definition.Id,
            definition.SpriteId);
        map.AddEntity(building);
        return building;
    }

    /// <summary>
    /// Creates one deterministic non-empty identifier.
    /// </summary>
    private static Guid CreateId(int value) => new(value, 0, 0, new byte[8]);
}
