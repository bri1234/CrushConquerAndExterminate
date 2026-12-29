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

using GameCoreLib.Actions;
using GameCoreLib.Buildings;
using GameCoreLib.Economy;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Navigation;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Multiplayer;

/// <summary>
/// Creates the deterministic starting force of <see cref="LockstepGameState"/>.
/// </summary>
public sealed partial class LockstepGameState
{
    /// <summary>Replaces regular forces with one requested deterministic headless profile.</summary>
    /// <param name="profile">The force profile shared by every player.</param>
    /// <param name="startPositions">The resolved player start positions.</param>
    internal void ReplaceStartingForces(
        HeadlessStartingForce profile,
        IReadOnlyDictionary<int, StartPosition> startPositions)
    {
        ArgumentNullException.ThrowIfNull(startPositions);
        if (profile == HeadlessStartingForce.Standard)
        {
            return;
        }

        int[] playerIds = Production.Players.Keys.Order().ToArray();
        if (!playerIds.SequenceEqual(startPositions.Keys.Order()))
        {
            throw new ArgumentException(
                "The start-position assignments must cover every active player exactly once.",
                nameof(startPositions));
        }

        Map.RemoveEntities(entity => playerIds.Contains(entity.OwnerId));
        foreach (int playerId in playerIds)
        {
            CreateSpecialStartingForce(
                Production.Players[playerId],
                startPositions[playerId],
                profile);
        }

        FogOfWar.Update(Map, Match);
    }

    /// <summary>Creates one non-standard force for a player.</summary>
    /// <param name="player">The owning player's production state.</param>
    /// <param name="startPosition">The assigned map position.</param>
    /// <param name="profile">The requested non-standard profile.</param>
    private void CreateSpecialStartingForce(
        PlayerProductionState player,
        StartPosition startPosition,
        HeadlessStartingForce profile)
    {
        IReadOnlyList<StartingForceMember> standard = StartingForceLayout.GetMembers(player.Faction);
        switch (profile)
        {
            case HeadlessStartingForce.DeployedBase:
                AddStartingStructure(
                    player,
                    BuildingDefinitionCatalog.GetByDeploymentVehicleId(standard[0].DefinitionId).Id,
                    GetStartingEntityPosition(startPosition, 0, 0),
                    entityIndex: 1);
                AddStartingUnit(player, standard[1].DefinitionId,
                    GetStartingEntityPosition(startPosition, 3, 0), entityIndex: 2);
                AddStartingUnit(player, standard[2].DefinitionId,
                    GetStartingEntityPosition(startPosition, -2, 3), entityIndex: 3);
                AddStartingUnit(player, standard[3].DefinitionId,
                    GetStartingEntityPosition(startPosition, 2, 3), entityIndex: 4);
                break;
            case HeadlessStartingForce.ProducersWithoutHeadquarters:
                AddStartingStructure(player, GetFactionDefinitionId(player.Faction, 75),
                    GetStartingEntityPosition(startPosition, -4, 0), entityIndex: 1);
                AddStartingStructure(player, GetFactionDefinitionId(player.Faction, 78),
                    GetStartingEntityPosition(startPosition, 4, 0), entityIndex: 2);
                AddStartingUnit(player, standard[2].DefinitionId,
                    GetStartingEntityPosition(startPosition, -2, 4), entityIndex: 3);
                AddStartingUnit(player, standard[3].DefinitionId,
                    GetStartingEntityPosition(startPosition, 2, 4), entityIndex: 4);
                break;
            case HeadlessStartingForce.UnitsWithoutProducers:
                AddStartingUnit(player, standard[2].DefinitionId,
                    GetStartingEntityPosition(startPosition, -2, 0), entityIndex: 1);
                AddStartingUnit(player, standard[3].DefinitionId,
                    GetStartingEntityPosition(startPosition, 2, 0), entityIndex: 2);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(profile));
        }
    }

    /// <summary>Creates one completed operational structure with a stable identity.</summary>
    /// <param name="player">The owning player.</param>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="position">The requested position.</param>
    /// <param name="entityIndex">The stable force-local index.</param>
    private void AddStartingStructure(
        PlayerProductionState player,
        int definitionId,
        FixedVector2 position,
        int entityIndex)
    {
        StructureEntity structure = StructureFactory.Create(
            BuildingDefinitionCatalog.Get(definitionId),
            position,
            player.PlayerId);
        structure.RestorePersistentState(CreateStartingEntityId(player.PlayerId, entityIndex));
        Map.AddEntity(structure);
    }

    /// <summary>Maps the first faction's interleaved building identifier to one faction.</summary>
    /// <param name="faction">The playable faction.</param>
    /// <param name="remnantDefinitionId">The Remnant definition in an interleaved triplet.</param>
    /// <returns>The matching faction-specific definition identifier.</returns>
    private static int GetFactionDefinitionId(
        GameSpriteFaction faction,
        int remnantDefinitionId) => faction switch
        {
            GameSpriteFaction.Remnants => remnantDefinitionId,
            GameSpriteFaction.Ashborn => remnantDefinitionId + 1,
            GameSpriteFaction.Mechanoids => remnantDefinitionId + 2,
            _ => throw new ArgumentOutOfRangeException(nameof(faction)),
        };

    /// <summary>
    /// Creates one mobile headquarters, one mobile oil extractor, and two basic infantry units.
    /// </summary>
    /// <param name="player">The owning player's production state.</param>
    /// <param name="startPosition">The assigned map start position.</param>
    private void CreateStartingForce(PlayerProductionState player, StartPosition startPosition)
    {
        IReadOnlyList<StartingForceMember> members = StartingForceLayout.GetMembers(player.Faction);
        for (int index = 0; index < members.Count; index++)
        {
            StartingForceMember member = members[index];
            AddStartingUnit(
                player,
                member.DefinitionId,
                GetStartingEntityPosition(
                    startPosition,
                    member.OffsetXInTiles,
                    member.OffsetYInTiles),
                entityIndex: index + 1);
        }
    }

    /// <summary>
    /// Creates one completed starting unit at a deterministic position and with a deterministic identity.
    /// </summary>
    /// <param name="player">The owning player's production state.</param>
    /// <param name="definitionId">The unit definition to instantiate.</param>
    /// <param name="position">The unit's initial map position.</param>
    /// <param name="entityIndex">The unit's stable index inside the starting force.</param>
    private void AddStartingUnit(
        PlayerProductionState player,
        int definitionId,
        FixedVector2 position,
        int entityIndex)
    {
        MobileEntity unit = UnitFactory.Create(
            UnitDefinitionCatalog.Get(definitionId),
            position,
            player.PlayerId,
            CreateStartingEntityId(player.PlayerId, entityIndex),
            armorUpgradeLevel: 0);
        Map.AddEntity(unit);
    }

    /// <summary>
    /// Snaps an offset start position to the map grid and keeps it inside map bounds.
    /// </summary>
    /// <param name="startPosition">The assigned player start position.</param>
    /// <param name="offsetXInTiles">The horizontal formation offset in tiles.</param>
    /// <param name="offsetYInTiles">The vertical formation offset in tiles.</param>
    /// <returns>The clamped deterministic entity position.</returns>
    private FixedVector2 GetStartingEntityPosition(
        StartPosition startPosition,
        int offsetXInTiles,
        int offsetYInTiles)
    {
        int snappedX = startPosition.PosX / MapTile.WidthInPixels * MapTile.WidthInPixels;
        int snappedY = startPosition.PosY / MapTile.HeightInPixels * MapTile.HeightInPixels;
        int x = Math.Clamp(
            snappedX + offsetXInTiles * MapTile.WidthInPixels,
            0,
            Math.Max(0, Map.WidthInPixels - MapTile.WidthInPixels));
        int y = Math.Clamp(
            snappedY + offsetYInTiles * MapTile.HeightInPixels,
            0,
            Math.Max(0, Map.HeightInPixels - MapTile.HeightInPixels));
        return FixedVector2.FromPixels(x, y);
    }

    /// <summary>
    /// Creates a stable multiplayer starting-entity identifier.
    /// </summary>
    /// <param name="playerId">The owning player identifier.</param>
    /// <param name="entityIndex">The entity's index inside the player's starting force.</param>
    /// <returns>The deterministic runtime identifier.</returns>
    private static Guid CreateStartingEntityId(int playerId, int entityIndex)
    {
        Span<byte> bytes = stackalloc byte[16];
        bytes.Clear();
        BitConverter.TryWriteBytes(bytes, playerId);
        BitConverter.TryWriteBytes(bytes[4..], entityIndex);
        bytes[8] = 0x53;
        bytes[9] = 0x54;
        bytes[10] = 0x41;
        bytes[11] = 0x52;
        bytes[12] = 0x54;
        bytes[15] = 0x01;
        return new Guid(bytes);
    }
}
