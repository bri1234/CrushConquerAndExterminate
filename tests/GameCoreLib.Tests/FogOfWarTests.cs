/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

// The deprecated live gameplay lists stay covered while GameAi.Basic still reads them.
#pragma warning disable CCEAI001

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies deterministic fog-of-war exploration, entity visibility, and persistence.
/// </summary>
public sealed class FogOfWarTests
{
    /// <summary>
    /// Verifies that line-of-sight mode reveals a circular range and hides a distant enemy.
    /// </summary>
    [Fact]
    public void LineOfSightRevealsNearbyTilesAndEntities()
    {
        LockstepGameState state = CreateState(MultiplayerFogOfWarMode.LineOfSight);
        Infantry observer = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 1,
            column: 8,
            row: 8,
            entityIndex: 1);
        int range = SightRangeResolver.GetSightRangeInTiles(observer);
        Infantry visibleEnemy = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 2,
            column: 8 + range,
            row: 8,
            entityIndex: 2);
        Infantry hiddenEnemy = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 2,
            column: 9 + range,
            row: 8,
            entityIndex: 3);

        state.FogOfWar.Update(state.Map, state.Match);

        Assert.True(range > 0);
        Assert.Equal(FogOfWarTileState.Visible, state.FogOfWar.GetTileState(1, 8 + range, 8));
        Assert.Equal(FogOfWarTileState.Unexplored, state.FogOfWar.GetTileState(1, 9 + range, 8));
        Assert.True(state.FogOfWar.IsEntityVisible(1, visibleEnemy, state.Match));
        Assert.False(state.FogOfWar.IsEntityVisible(1, hiddenEnemy, state.Match));
    }

    /// <summary>
    /// Verifies that explored mode retains terrain and entity presentation after sight leaves it.
    /// </summary>
    [Fact]
    public void ExploredModeKeepsEntitiesOnPreviouslySeenTerrainVisible()
    {
        LockstepGameState state = CreateState(MultiplayerFogOfWarMode.Explored);
        Infantry observer = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 1,
            column: 12,
            row: 12,
            entityIndex: 1);
        Infantry enemy = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 2,
            column: 13,
            row: 12,
            entityIndex: 2);
        state.FogOfWar.Update(state.Map, state.Match);

        state.Map.RemoveEntities(entity => entity.Id == observer.Id);
        state.FogOfWar.Update(state.Map, state.Match);

        Assert.Equal(FogOfWarTileState.Explored, state.FogOfWar.GetTileState(1, 13, 12));
        Assert.True(state.FogOfWar.IsEntityVisible(1, enemy, state.Match));
    }

    /// <summary>
    /// Verifies that allies contribute to a single shared visibility field.
    /// </summary>
    [Fact]
    public void AlliedPlayersShareCurrentSight()
    {
        LockstepGameState state = CreateState(MultiplayerFogOfWarMode.LineOfSight, playerCount: 3);
        state.ConfigureMatch(
            new Dictionary<int, int> { [1] = 1, [2] = 1, [3] = 2 },
            MultiplayerVictoryMode.AllyWin);
        AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 2,
            column: 20,
            row: 20,
            entityIndex: 1);
        Infantry enemy = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 3,
            column: 21,
            row: 20,
            entityIndex: 2);

        state.FogOfWar.Update(state.Map, state.Match);

        Assert.True(state.FogOfWar.IsEntityVisible(1, enemy, state.Match));
        Assert.Equal(FogOfWarTileState.Visible, state.FogOfWar.GetTileState(1, 21, 20));
    }

    /// <summary>
    /// Verifies that a snapshot retains explored terrain while deriving current sight anew.
    /// </summary>
    [Fact]
    public void SnapshotRetainsExplorationButRebuildsCurrentSight()
    {
        LockstepGameState state = CreateState(MultiplayerFogOfWarMode.LineOfSight);
        Infantry observer = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 1,
            column: 16,
            row: 16,
            entityIndex: 1);
        state.FogOfWar.Update(state.Map, state.Match);
        state.Map.RemoveEntities(entity => entity.Id == observer.Id);
        state.FogOfWar.Update(state.Map, state.Match);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));

        Assert.Equal(MultiplayerFogOfWarMode.LineOfSight, restored.FogOfWar.Mode);
        Assert.Equal(FogOfWarTileState.Explored, restored.FogOfWar.GetTileState(1, 16, 16));
        Assert.NotEqual(FogOfWarTileState.Visible, restored.FogOfWar.GetTileState(1, 16, 16));
    }

    /// <summary>
    /// Verifies that the deterministic command boundary rejects attacks on hidden entities.
    /// </summary>
    [Fact]
    public void AttackCommandCannotTargetHiddenEnemy()
    {
        LockstepGameState state = CreateState(MultiplayerFogOfWarMode.LineOfSight);
        Infantry attacker = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 1,
            column: 4,
            row: 4,
            entityIndex: 1);
        Infantry enemy = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 2,
            column: 40,
            row: 40,
            entityIndex: 2);
        state.FogOfWar.Update(state.Map, state.Match);

        Assert.False(state.IsCommandValid(GameCommand.Attack(1, 1, attacker.Id, enemy.Id)));
    }

    /// <summary>
    /// Verifies that computer players do not receive hidden enemies, resources, or threat data.
    /// </summary>
    [Fact]
    public void ComputerPlayerWorldViewContainsOnlyVisibleKnowledge()
    {
        LockstepGameState state = CreateState(MultiplayerFogOfWarMode.LineOfSight);
        AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 1,
            column: 4,
            row: 4,
            entityIndex: 1);
        AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 2,
            column: 40,
            row: 40,
            entityIndex: 2);
        AiTestScenario.AddOilPatch(state.Map, column: 40, row: 41, entityIndex: 3);
        state.FogOfWar.Update(state.Map, state.Match);

        AiWorldView world = AiTestScenario.CreateWorldView(state, playerId: 1);

        Assert.Empty(world.VisibleEnemyUnitObservations);
        Assert.Empty(world.VisibleEnemyStructureObservations);
        Assert.Empty(world.VisibleOilPatchObservations);
        Assert.Equal(0, world.Spatial.GetKnownThreat(new Point(40, 40)));
    }

    /// <summary>
    /// Verifies that a prototype radar module supplies the centralized extended sight radius.
    /// </summary>
    [Fact]
    public void RadarPrototypeExtendsSightRange()
    {
        int definitionId = PrototypeChassisResolver.GetDefinitionId(
            GameSpriteFaction.Remnants,
            PrototypeChassisSize.Small);
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        var radar = new Vehicle(
            AiTestScenario.CellPosition(4, 4),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.DefinitionId,
            definition.SpriteId);
        radar.RestoreProductionState(
            armorUpgradeLevel: 0,
            new PrototypeConfiguration(PrototypeChassisSize.Small, weaponIndex: 9).ToConfigurationWord());

        Assert.Equal(
            SightRangeResolver.RadarSightRangeInTiles,
            SightRangeResolver.GetSightRangeInTiles(radar));
    }

    /// <summary>
    /// Creates an empty deterministic match with the selected visibility rule.
    /// </summary>
    /// <param name="mode">The fog-of-war mode.</param>
    /// <param name="playerCount">The number of active players.</param>
    /// <returns>The empty match state.</returns>
    private static LockstepGameState CreateState(
        MultiplayerFogOfWarMode mode,
        int playerCount = 2) =>
        LockstepGameState.CreateInitialState(
            playerCount,
            randomSeed: 42,
            fogOfWarMode: mode);
}
