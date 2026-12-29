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

using GameCoreLib.Ai;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer;
using GameCoreLib.Production;
using GameRecordingLib.Records;

namespace GameRecordingLib;

/// <summary>Builds one line of <c>timeseries.jsonl</c> from the current match state.</summary>
internal static class TimeSeriesSampler
{
    /// <summary>The structure definitions that produce buildings or units.</summary>
    private static readonly HashSet<int> ProducerDefinitionIds =
        ProductionDefinitionCatalog.All.Select(product => product.ProducerDefinitionId).ToHashSet();

    /// <summary>Samples every player and every computer player that describes its state.</summary>
    /// <param name="match">The match between two ticks.</param>
    /// <returns>The sample of the current tick.</returns>
    internal static TimeSeriesSample Create(HeadlessMatch match)
    {
        LockstepGameState state = match.State;
        PlayerSample[] players = state.Production.Players.Values
            .OrderBy(player => player.PlayerId)
            .Select(player => CreatePlayer(state, player))
            .ToArray();
        AiStateSample[] ai = match.ComputerPlayers
            .Where(player => player is IAiStateSource)
            .Select(player => new AiStateSample(player.PlayerId, ((IAiStateSource)player).DescribeState()))
            .ToArray();
        return new TimeSeriesSample(state.CurrentTick, GameStateHasher.Compute(state), players, ai);
    }

    /// <summary>Samples the economy, army, orders, and tankers of one player.</summary>
    /// <param name="state">The match state.</param>
    /// <param name="player">The player's production state.</param>
    /// <returns>The player sample.</returns>
    private static PlayerSample CreatePlayer(LockstepGameState state, PlayerProductionState player)
    {
        int playerId = player.PlayerId;
        MobileEntity[] units = state.Map.Entities
            .OfType<MobileEntity>()
            .Where(unit => unit.OwnerId == playerId && !unit.IsDestroyed)
            .ToArray();
        StructureEntity[] structures = state.Map.Entities
            .OfType<StructureEntity>()
            .Where(structure => structure.OwnerId == playerId)
            .ToArray();
        ProductionOrder[] orders = state.Production.Orders
            .Where(order => order.PlayerId == playerId)
            .ToArray();

        return new PlayerSample(
            playerId,
            player.Faction,
            state.Match.IsEliminated(playerId),
            player.Resources,
            player.EarnedResources,
            player.Kills,
            player.Losses,
            units
                .GroupBy(unit => unit.DefinitionId)
                .OrderBy(group => group.Key)
                .Select(group => new UnitCountSample(group.Key, EntityFacts.Name(group.Key), group.Count()))
                .ToArray(),
            structures
                .GroupBy(structure => (structure.DefinitionId, structure.State))
                .OrderBy(group => group.Key.DefinitionId)
                .ThenBy(group => group.Key.State)
                .Select(group => new StructureCountSample(group.Key.DefinitionId,
                    EntityFacts.Name(group.Key.DefinitionId), group.Key.State, group.Count()))
                .ToArray(),
            orders
                .Select(order => new OrderSample(order.Id, order.ProducerEntityId, order.Kind, order.DefinitionId,
                    EntityFacts.Name(order.DefinitionId), order.RemainingCount, order.CompletedCount,
                    order.RemainingCost, order.TotalCost, order.IsPaused))
                .ToArray(),
            units
                .OfType<Vehicle>()
                .Where(vehicle => vehicle.IsTanker)
                .OrderBy(tanker => tanker.Id)
                .Select(EntityFacts.Tanker)
                .ToArray(),
            DescribeOilBuildings(structures, definition => definition.RequiresOilPatch),
            DescribeOilBuildings(structures, definition => definition.AcceptsOilDeliveries),
            structures
                .Where(structure => structure.State == StructureState.Operational &&
                    ProducerDefinitionIds.Contains(structure.DefinitionId))
                .OrderBy(structure => structure.Id)
                .Select(structure => new ProducerSample(structure.Id, structure.DefinitionId,
                    EntityFacts.Name(structure.DefinitionId), orders.Any(order =>
                        order.ProducerEntityId == structure.Id && !order.IsPaused && order.RemainingCount > 0)))
                .ToArray(),
            units
                .Where(unit => unit.BlockedMovementTicks > 0)
                .OrderBy(unit => unit.Id)
                .Select(unit => new BlockedUnitSample(unit.Id, unit.DefinitionId, EntityFacts.Tile(unit),
                    unit.BlockedMovementTicks))
                .ToArray());
    }

    /// <summary>Describes the own extractors or power stations.</summary>
    /// <param name="structures">The own structures.</param>
    /// <param name="isWanted">Selects the building definitions to describe.</param>
    /// <returns>The oil buildings ordered by identifier.</returns>
    private static OilBuildingSample[] DescribeOilBuildings(IEnumerable<StructureEntity> structures,
        Func<BuildingDefinition, bool> isWanted) =>
        structures
            .OfType<Building>()
            .Where(building => BuildingDefinitionCatalog.TryGet(building.DefinitionId, out BuildingDefinition? definition) &&
                isWanted(definition))
            .OrderBy(building => building.Id)
            .Select(building => new OilBuildingSample(building.Id, building.DefinitionId, EntityFacts.Tile(building),
                building.State, building.OilContent, building.IsOilUnlimited))
            .ToArray();
}
