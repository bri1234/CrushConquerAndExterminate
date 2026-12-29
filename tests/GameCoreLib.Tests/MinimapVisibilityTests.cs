/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Production;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies which entities the minimap draws and what unlocks it.
/// </summary>
public sealed class MinimapVisibilityTests
{
    private const int WeaponsBuildingDefinitionId = 81;
    private const int PowerPlantDefinitionId = 84;

    /// <summary>
    /// Checks independent headquarters and weapons research.
    /// </summary>
    [Fact]
    public void HeadquartersUnlocksMapAndWeaponsResearchAddsRadar()
    {
        LockstepGameState state = CreateState();
        Building weapons = AiTestScenario.AddBuilding(
            state.Map, WeaponsBuildingDefinitionId, ownerId: 1, column: 8, row: 8, entityIndex: 1);

        Building headquarters = AiTestScenario.AddBuilding(
            state.Map, 72, ownerId: 1, column: 18, row: 18, entityIndex: 2);
        Assert.Equal(0, WeaponsBuildingLevel.Get(state.Map, 1));
        Assert.False(MinimapCapability.IsAvailable(state.Map, 1));
        Assert.False(MinimapCapability.ShowsEnemyContacts(state.Map, 1));

        weapons.IncreaseUpgradeLevel(state.Production.Players[1].MaximumTechnologyLevel);
        Assert.False(MinimapCapability.IsAvailable(state.Map, 1));
        headquarters.IncreaseUpgradeLevel(state.Production.Players[1].MaximumTechnologyLevel);
        Assert.True(MinimapCapability.IsAvailable(state.Map, 1));
        Assert.False(MinimapCapability.ShowsEnemyContacts(state.Map, 1));

        weapons.IncreaseUpgradeLevel(state.Production.Players[1].MaximumTechnologyLevel);
        Assert.True(MinimapCapability.IsAvailable(state.Map, 1));
        Assert.True(MinimapCapability.ShowsEnemyContacts(state.Map, 1));
    }

    /// <summary>
    /// Leaves the minimap locked for a player who has no production state at all.
    /// </summary>
    [Fact]
    public void MissingHeadquartersLeavesTheMinimapLocked()
    {
        LockstepGameState state = CreateState();
        Assert.False(MinimapCapability.IsAvailable(state.Map, 1));
        Assert.False(MinimapCapability.ShowsEnemyContacts(state.Map, 1));
    }

    /// <summary>
    /// Draws own units unconditionally and neutral map objects never.
    /// </summary>
    [Fact]
    public void OwnUnitsAreDrawnAndNeutralObjectsAreNot()
    {
        LockstepGameState state = CreateState();
        Infantry own = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 1,
            column: 8,
            row: 8,
            entityIndex: 1);
        OilPatch neutral = AiTestScenario.AddOilPatch(state.Map, column: 9, row: 8, entityIndex: 2);
        state.FogOfWar.Update(state.Map, state.Match);

        Assert.True(IsContactVisible(state, own, showsEnemyContacts: false));
        Assert.False(IsContactVisible(state, neutral, showsEnemyContacts: true));
    }

    /// <summary>
    /// Hides enemies below the second weapons level, outside sight, and while stealthed.
    /// </summary>
    /// <remarks>
    /// The stealth case is the only place in the game that reads
    /// <see cref="DamageableEntity.IsHiddenFromEnemyMinimap"/>, so it is the only place where
    /// the stealth module and the jammer assembly can be observed at all.
    /// </remarks>
    [Fact]
    public void EnemyContactsFollowResearchSightAndStealth()
    {
        LockstepGameState state = CreateState();
        AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 1,
            column: 8,
            row: 8,
            entityIndex: 1);
        Infantry nearEnemy = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 2,
            column: 9,
            row: 8,
            entityIndex: 2);
        Infantry farEnemy = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 2,
            column: 40,
            row: 40,
            entityIndex: 3);
        state.FogOfWar.Update(state.Map, state.Match);

        Assert.False(IsContactVisible(state, nearEnemy, showsEnemyContacts: false));
        Assert.True(IsContactVisible(state, nearEnemy, showsEnemyContacts: true));
        Assert.False(IsContactVisible(state, farEnemy, showsEnemyContacts: true));

        Assert.True(MinimapContactFilter.IsContactVisible(
            farEnemy, 1, true, state.FogOfWar, state.Match, hasLongRangeRadar: true));
        farEnemy.IsHiddenFromEnemyMinimap = true;
        Assert.False(MinimapContactFilter.IsContactVisible(
            farEnemy, 1, true, state.FogOfWar, state.Match, hasLongRangeRadar: true));

        nearEnemy.IsHiddenFromEnemyMinimap = true;
        Assert.False(IsContactVisible(state, nearEnemy, showsEnemyContacts: true));
    }

    /// <summary>
    /// Keeps an allied stealth carrier on the minimap of its own team.
    /// </summary>
    [Fact]
    public void StealthDoesNotHideAnEntityFromItsOwnPlayer()
    {
        LockstepGameState state = CreateState();
        Infantry own = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 1,
            column: 8,
            row: 8,
            entityIndex: 1);
        own.IsHiddenFromEnemyMinimap = true;
        state.FogOfWar.Update(state.Map, state.Match);

        Assert.True(IsContactVisible(state, own, showsEnemyContacts: true));
    }

    /// <summary>
    /// Raises the sight of a weapons building by twenty tiles on its third upgrade.
    /// </summary>
    [Fact]
    public void ThirdWeaponsUpgradeExtendsTheBuildingSight()
    {
        LockstepGameState state = CreateState();
        Building weapons = AiTestScenario.AddBuilding(
            state.Map,
            WeaponsBuildingDefinitionId,
            ownerId: 1,
            column: 8,
            row: 8,
            entityIndex: 1);
        Building powerPlant = AiTestScenario.AddBuilding(
            state.Map,
            PowerPlantDefinitionId,
            ownerId: 1,
            column: 20,
            row: 20,
            entityIndex: 2);
        int baseRange = SightRangeResolver.GetSightRangeInTiles(weapons);
        int powerPlantRange = SightRangeResolver.GetSightRangeInTiles(powerPlant);
        int maximumLevel = state.Production.Players[1].MaximumTechnologyLevel;

        for (int level = 1; level < SightRangeResolver.WeaponsBuildingSightUpgradeLevel; level++)
        {
            weapons.IncreaseUpgradeLevel(maximumLevel);
            powerPlant.IncreaseUpgradeLevel(maximumLevel);
            Assert.Equal(baseRange, SightRangeResolver.GetSightRangeInTiles(weapons));
        }

        weapons.IncreaseUpgradeLevel(maximumLevel);
        powerPlant.IncreaseUpgradeLevel(maximumLevel);

        Assert.Equal(
            baseRange + SightRangeResolver.WeaponsBuildingSightBonusInTiles,
            SightRangeResolver.GetSightRangeInTiles(weapons));
        Assert.Equal(powerPlantRange, SightRangeResolver.GetSightRangeInTiles(powerPlant));
    }

    /// <summary>
    /// Runs the minimap contact rule for the local player of one test state.
    /// </summary>
    /// <param name="state">The state the entity belongs to.</param>
    /// <param name="entity">The entity a dot is considered for.</param>
    /// <param name="showsEnemyContacts">Whether the observer's research shows enemies.</param>
    /// <returns>Whether the entity gets a dot.</returns>
    private static bool IsContactVisible(
        LockstepGameState state,
        GameEntity entity,
        bool showsEnemyContacts) =>
        MinimapContactFilter.IsContactVisible(
            entity,
            observerPlayerId: 1,
            showsEnemyContacts,
            state.FogOfWar,
            state.Match);

    /// <summary>
    /// Creates a two-player match with line-of-sight fog.
    /// </summary>
    /// <returns>The prepared game state.</returns>
    private static LockstepGameState CreateState() =>
        LockstepGameState.CreateInitialState(
            playerCount: 2,
            randomSeed: 42,
            fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
}
