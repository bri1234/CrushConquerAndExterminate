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

using System.Text;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameRecordingLib.Records;
using Microsoft.Xna.Framework;

namespace GameRecordingLib;

/// <summary>Builds the content of one <c>snapshots/tick-N.json</c> file.</summary>
internal static class SnapshotBuilder
{
    /// <summary>Describes every recorded entity and, with fog of war, every player's visibility.</summary>
    /// <param name="state">The match state between two ticks.</param>
    /// <returns>The snapshot of the current tick.</returns>
    internal static MatchSnapshot Create(LockstepGameState state)
    {
        EntitySnapshot[] entities = state.Map.Entities
            .Where(EntityFacts.IsRecorded)
            .Select(entity => Describe(state.Map, entity))
            .ToArray();
        VisibilitySnapshot[]? visibility = state.FogOfWar.Mode == MultiplayerFogOfWarMode.Off
            ? null
            : state.Production.Players.Keys.Order().Select(playerId => DescribeVisibility(state, playerId)).ToArray();
        return new MatchSnapshot(state.CurrentTick, entities, visibility);
    }

    /// <summary>Describes one entity with the properties that apply to its kind.</summary>
    /// <param name="map">The map holding the entity.</param>
    /// <param name="entity">The entity to describe.</param>
    /// <returns>The entity snapshot.</returns>
    private static EntitySnapshot Describe(GameMap map, GameEntity entity)
    {
        Point tile = EntityFacts.Tile(entity);
        int definitionId = EntityFacts.DefinitionId(entity);
        var snapshot = new EntitySnapshot
        {
            Id = entity.Id,
            Kind = EntityFacts.Kind(entity),
            Owner = entity.OwnerId,
            DefinitionId = definitionId == 0 ? null : definitionId,
            Name = EntityFacts.Name(definitionId),
            Position = entity.Position,
            Tile = tile,
            Terrain = map.Tiles[Math.Clamp(tile.X, 0, map.WidthInTiles - 1),
                Math.Clamp(tile.Y, 0, map.HeightInTiles - 1)].Terrain,
            Footprint = EntityFacts.Footprint(entity),
        };

        return entity switch
        {
            Building building => snapshot with
            {
                State = building.State,
                HitPoints = building.HitPoints,
                MaximumHitPoints = building.MaximumHitPoints,
                UpgradeLevel = building.UpgradeLevel,
                OilContent = building.OilContent,
            },
            StructureEntity structure => snapshot with
            {
                State = structure.State,
                HitPoints = structure.HitPoints,
                MaximumHitPoints = structure.MaximumHitPoints,
            },
            MobileEntity unit => snapshot with
            {
                HitPoints = unit.HitPoints,
                MaximumHitPoints = unit.MaximumHitPoints,
                Tanker = unit is Vehicle { IsTanker: true } tanker ? EntityFacts.Tanker(tanker) : null,
                BlockedTicks = unit.BlockedMovementTicks,
                TargetId = unit.TargetEntityId,
                PendingAction = unit.PendingActionKind,
                ContainerId = unit.ContainerEntityId,
            },
            OilPatch oilPatch => snapshot with
            {
                OilContent = oilPatch.OilContent,
                OilUnlimited = oilPatch.IsOilUnlimited,
                Occupied = oilPatch.IsOccupied,
                Burning = oilPatch.IsBurning,
            },
            _ => snapshot,
        };
    }

    /// <summary>Encodes the fog of war of one player as one string per tile row.</summary>
    /// <param name="state">The match state.</param>
    /// <param name="playerId">The observing player.</param>
    /// <returns>The visibility snapshot.</returns>
    private static VisibilitySnapshot DescribeVisibility(LockstepGameState state, int playerId)
    {
        var rows = new string[state.Map.HeightInTiles];
        var row = new StringBuilder(state.Map.WidthInTiles);
        for (int y = 0; y < rows.Length; y++)
        {
            row.Clear();
            for (int x = 0; x < state.Map.WidthInTiles; x++)
            {
                row.Append(state.FogOfWar.GetTileState(playerId, x, y) switch
                {
                    FogOfWarTileState.Visible => 'v',
                    FogOfWarTileState.Explored => 'e',
                    _ => '.',
                });
            }

            rows[y] = row.ToString();
        }

        return new VisibilitySnapshot(playerId, rows);
    }
}
