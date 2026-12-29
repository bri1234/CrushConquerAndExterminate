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
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Tests;

/// <summary>
/// Builds the small match situations the computer-player tests decide in.
/// </summary>
internal static class AiTestScenario
{
    /// <summary>The Remnants mobile-headquarters unit definition.</summary>
    internal const int MobileHeadquartersDefinitionId = 42;

    /// <summary>The Remnants mobile oil-extractor unit definition.</summary>
    internal const int MobileOilExtractorDefinitionId = 45;

    /// <summary>The Remnants basic infantry unit definition.</summary>
    internal const int InfantryDefinitionId = 6;

    /// <summary>The Remnants oil tanker unit definition.</summary>
    internal const int TankerDefinitionId = 48;

    /// <summary>
    /// Creates an empty match state with the requested number of Remnants players.
    /// </summary>
    /// <param name="playerCount">The number of participating players.</param>
    /// <returns>The initial state on an empty sixty-four tile map.</returns>
    internal static LockstepGameState CreateState(int playerCount = 2) =>
        LockstepGameState.CreateInitialState(playerCount, randomSeed: 42);

    /// <summary>
    /// Adds one vehicle with a stable identifier to the map.
    /// </summary>
    /// <param name="map">The map receiving the vehicle.</param>
    /// <param name="definitionId">The unit definition to instantiate.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="column">The zero-based cell column.</param>
    /// <param name="row">The zero-based cell row.</param>
    /// <param name="entityIndex">The index making the identifier unique.</param>
    /// <returns>The added vehicle.</returns>
    internal static Vehicle AddVehicle(
        GameMap map,
        int definitionId,
        int ownerId,
        int column,
        int row,
        int entityIndex)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        var vehicle = new Vehicle(
            CellPosition(column, row),
            definition.MaximumHitPoints,
            ownerId,
            definition.DefinitionId,
            definition.SpriteId);
        vehicle.RestorePersistentState(CreateEntityId(0xA1, entityIndex));
        map.AddEntity(vehicle);
        return vehicle;
    }

    /// <summary>
    /// Adds one infantry unit with a stable identifier to the map.
    /// </summary>
    /// <param name="map">The map receiving the unit.</param>
    /// <param name="definitionId">The unit definition to instantiate.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="column">The zero-based cell column.</param>
    /// <param name="row">The zero-based cell row.</param>
    /// <param name="entityIndex">The index making the identifier unique.</param>
    /// <returns>The added infantry unit.</returns>
    internal static Infantry AddInfantry(
        GameMap map,
        int definitionId,
        int ownerId,
        int column,
        int row,
        int entityIndex)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        var infantry = new Infantry(
            CellPosition(column, row),
            definition.MaximumHitPoints,
            ownerId,
            definition.DefinitionId,
            definition.SpriteId);
        infantry.RestorePersistentState(CreateEntityId(0xB1, entityIndex));
        map.AddEntity(infantry);
        return infantry;
    }

    /// <summary>
    /// Adds one operational building with a stable identifier to the map.
    /// </summary>
    /// <param name="map">The map receiving the building.</param>
    /// <param name="definitionId">The building definition to instantiate.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="column">The zero-based anchor cell column.</param>
    /// <param name="row">The zero-based anchor cell row.</param>
    /// <param name="entityIndex">The index making the identifier unique.</param>
    /// <returns>The added building.</returns>
    internal static Building AddBuilding(
        GameMap map,
        int definitionId,
        int ownerId,
        int column,
        int row,
        int entityIndex)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        var building = new Building(
            CellPosition(column, row),
            definition.MaximumHitPoints,
            ownerId,
            definition.Id,
            definition.SpriteId);
        building.RestorePersistentState(CreateEntityId(0xC1, entityIndex));
        map.AddEntity(building);
        return building;
    }

    /// <summary>
    /// Adds one unoccupied oil source with a stable identifier to the map.
    /// </summary>
    /// <param name="map">The map receiving the oil source.</param>
    /// <param name="column">The zero-based cell column.</param>
    /// <param name="row">The zero-based cell row.</param>
    /// <param name="entityIndex">The index making the identifier unique.</param>
    /// <returns>The added oil source.</returns>
    internal static OilPatch AddOilPatch(GameMap map, int column, int row, int entityIndex)
    {
        var oilPatch = new OilPatch(
            FixedVector2.FromPixels(
                column * MapTile.WidthInPixels + MapTile.WidthInPixels - 8,
                row * MapTile.HeightInPixels + MapTile.HeightInPixels - 8),
            ownerId: 0,
            spriteId: 16);
        oilPatch.RestorePersistentState(CreateEntityId(0x01, entityIndex));
        map.AddEntity(oilPatch);
        return oilPatch;
    }

    /// <summary>
    /// Creates the setup of one computer-controlled slot.
    /// </summary>
    /// <param name="playerId">The controlled player slot.</param>
    /// <param name="skill">The lobby skill setting.</param>
    /// <param name="startPositions">The start positions of all participating slots.</param>
    /// <returns>The computer-player setup.</returns>
    internal static AiPlayerSetup CreateSetup(
        int playerId = 1,
        MultiplayerAiSkill skill = MultiplayerAiSkill.Normal,
        IReadOnlyDictionary<int, StartPosition>? startPositions = null) =>
        new(
            playerId,
            GameSpriteFaction.Remnants,
            skill,
            new StartPosition { PosX = 0, PosY = 0 },
            randomSeed: 42,
            startPositions);

    /// <summary>
    /// Creates the start position of one map cell.
    /// </summary>
    /// <param name="column">The zero-based cell column.</param>
    /// <param name="row">The zero-based cell row.</param>
    /// <returns>The start position in pixels.</returns>
    internal static StartPosition StartPositionAt(int column, int row) => new()
    {
        PosX = column * MapTile.WidthInPixels,
        PosY = row * MapTile.HeightInPixels,
    };

    /// <summary>
    /// Creates the read-only situation of one player.
    /// </summary>
    /// <param name="state">The current state.</param>
    /// <param name="playerId">The observing player slot.</param>
    /// <returns>The collected world view.</returns>
    internal static AiWorldView CreateWorldView(LockstepGameState state, int playerId) =>
        new(state, state.Production.Players[playerId], new AiDecisionScope());

    /// <summary>
    /// Creates a command sink that records everything it accepts.
    /// </summary>
    /// <param name="state">The state used for validation.</param>
    /// <param name="playerId">The issuing player slot.</param>
    /// <param name="commandBudget">The budget of the simulated decision.</param>
    /// <param name="sequences">An optional shared sequence source.</param>
    /// <returns>The command sink and the list it records into.</returns>
    internal static (AiCommandIssuer Issuer, List<GameCommand> Accepted) CreateIssuer(
        LockstepGameState state,
        int playerId = 1,
        int commandBudget = 8,
        AiCommandSequenceSource? sequences = null)
    {
        List<GameCommand> accepted = [];
        var issuer = new AiCommandIssuer(
            state,
            playerId,
            sequences ?? new AiCommandSequenceSource(),
            command =>
            {
                accepted.Add(command);
                return true;
            },
            commandBudget,
            new AiDecisionScope());
        return (issuer, accepted);
    }

    /// <summary>
    /// Converts one navigation cell to its exact world position.
    /// </summary>
    /// <param name="column">The zero-based cell column.</param>
    /// <param name="row">The zero-based cell row.</param>
    /// <returns>The cell's world position.</returns>
    internal static FixedVector2 CellPosition(int column, int row) =>
        FixedVector2.FromPixels(column * MapTile.WidthInPixels, row * MapTile.HeightInPixels);

    /// <summary>
    /// Creates a stable test entity identifier.
    /// </summary>
    /// <param name="kind">The byte separating entity kinds.</param>
    /// <param name="entityIndex">The index making the identifier unique.</param>
    /// <returns>The deterministic identifier.</returns>
    private static Guid CreateEntityId(byte kind, int entityIndex)
    {
        Span<byte> bytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(bytes, entityIndex);
        bytes[8] = kind;
        return new Guid(bytes);
    }
}
