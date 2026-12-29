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
using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;
using GameCoreLib.Production;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies that the computer-player upgrade oracle agrees with the command validation.
/// </summary>
/// <remarks>
/// The point of these tests is the agreement itself. A computer player plans its technology from
/// <see cref="AiWorldView.EvaluateUpgrade"/> and then issues the command the plan asked for, so
/// the two answering differently would show up as a command the host silently rejects rather
/// than as a failure anywhere near its cause.
/// </remarks>
public sealed class AiUpgradeEvaluationTests
{
    /// <summary>The Remnants research building, which can order another building's upgrade.</summary>
    private const int ResearchBuildingDefinitionId = 99;

    /// <summary>The Remnants weapons building, whose level is faction-wide player state.</summary>
    private const int WeaponsBuildingDefinitionId = 81;

    /// <summary>A second Remnants weapons building of the same faction-wide kind.</summary>
    private const int SecondWeaponsBuildingDefinitionId = 81;

    /// <summary>The Remnants power station, an ordinary per-building upgrade target.</summary>
    private const int PowerStationDefinitionId = 84;

    /// <summary>Verifies that an owned research and target building permit an upgrade.</summary>
    [Fact]
    public void AnOwnedResearchAndTargetBuildingPermitTheUpgrade()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Building research = AiTestScenario.AddBuilding(
            state.Map,
            ResearchBuildingDefinitionId,
            ownerId: 1,
            column: 4,
            row: 4,
            entityIndex: 1);
        Building target = AiTestScenario.AddBuilding(
            state.Map,
            PowerStationDefinitionId,
            ownerId: 1,
            column: 10,
            row: 4,
            entityIndex: 2);

        BuildingUpgradeAvailability availability = AiTestScenario
            .CreateWorldView(state, playerId: 1)
            .EvaluateUpgrade(research.Id, target.Id);

        Assert.True(availability.CanStart);
        Assert.Equal(BuildingUpgradeBlockReason.None, availability.BlockReason);
        AssertAgreesWithCommandValidation(state, research.Id, target.Id, availability);
    }

    /// <summary>Verifies that a building without research capability is named as the blocker.</summary>
    [Fact]
    public void ABuildingThatCannotResearchIsReportedAsTheBlocker()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Building research = AiTestScenario.AddBuilding(
            state.Map,
            PowerStationDefinitionId,
            ownerId: 1,
            column: 4,
            row: 4,
            entityIndex: 1);
        Building target = AiTestScenario.AddBuilding(
            state.Map,
            WeaponsBuildingDefinitionId,
            ownerId: 1,
            column: 10,
            row: 4,
            entityIndex: 2);

        BuildingUpgradeAvailability availability = AiTestScenario
            .CreateWorldView(state, playerId: 1)
            .EvaluateUpgrade(research.Id, target.Id);

        Assert.Equal(
            BuildingUpgradeBlockReason.ResearchBuildingUnavailable,
            availability.BlockReason);
        AssertAgreesWithCommandValidation(state, research.Id, target.Id, availability);
    }

    /// <summary>Verifies that an unknown identifier is answered rather than thrown at.</summary>
    /// <remarks>
    /// A computer player works from derived candidate lists, so it reaches this query with an
    /// identifier that died a tick ago far more often than a user interface does.
    /// </remarks>
    [Fact]
    public void AnUnknownTargetIsReportedInsteadOfThrowing()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Building research = AiTestScenario.AddBuilding(
            state.Map,
            ResearchBuildingDefinitionId,
            ownerId: 1,
            column: 4,
            row: 4,
            entityIndex: 1);

        BuildingUpgradeAvailability availability = AiTestScenario
            .CreateWorldView(state, playerId: 1)
            .EvaluateUpgrade(research.Id, Guid.NewGuid());

        Assert.Equal(
            BuildingUpgradeBlockReason.TargetBuildingUnavailable,
            availability.BlockReason);
    }

    /// <summary>Verifies that a target without upgrade levels is distinguished from a missing one.</summary>
    [Fact]
    public void ATargetWithoutUpgradeLevelsIsDistinguishedFromAMissingOne()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Building research = AiTestScenario.AddBuilding(
            state.Map,
            ResearchBuildingDefinitionId,
            ownerId: 1,
            column: 4,
            row: 4,
            entityIndex: 1);
        Building target = AiTestScenario.AddBuilding(
            state.Map,
            RemnantsOilExtractorDefinitionId,
            ownerId: 1,
            column: 10,
            row: 4,
            entityIndex: 2);

        BuildingUpgradeAvailability availability = AiTestScenario
            .CreateWorldView(state, playerId: 1)
            .EvaluateUpgrade(research.Id, target.Id);

        Assert.Equal(BuildingUpgradeBlockReason.TargetNotUpgradeable, availability.BlockReason);
        AssertAgreesWithCommandValidation(state, research.Id, target.Id, availability);
    }

    /// <summary>Verifies that the match technology cap retires an upgrade goal.</summary>
    /// <remarks>
    /// A goal blocked by the cap is the one a computer player must retire permanently rather
    /// than cool down, so the cap has to be distinguishable from every temporary blocker.
    /// </remarks>
    [Fact]
    public void TheMatchTechnologyCapIsReportedSeparately()
    {
        LockstepGameState state = CreateStateWithTechnologyCap(maximumTechnologyLevel: 1);
        Building research = AiTestScenario.AddBuilding(
            state.Map,
            ResearchBuildingDefinitionId,
            ownerId: 1,
            column: 4,
            row: 4,
            entityIndex: 1);
        Building target = AiTestScenario.AddBuilding(
            state.Map,
            PowerStationDefinitionId,
            ownerId: 1,
            column: 10,
            row: 4,
            entityIndex: 2);
        target.RestoreUpgradeLevel(1);

        BuildingUpgradeAvailability availability = AiTestScenario
            .CreateWorldView(state, playerId: 1)
            .EvaluateUpgrade(research.Id, target.Id);

        Assert.Equal(BuildingUpgradeBlockReason.MatchTechnologyLimit, availability.BlockReason);
        AssertAgreesWithCommandValidation(state, research.Id, target.Id, availability);
    }

    /// <summary>Verifies that a running upgrade blocks a second one.</summary>
    [Fact]
    public void ARunningUpgradeBlocksASecondOne()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Building research = AiTestScenario.AddBuilding(
            state.Map,
            ResearchBuildingDefinitionId,
            ownerId: 1,
            column: 4,
            row: 4,
            entityIndex: 1);
        Building running = AiTestScenario.AddBuilding(
            state.Map,
            PowerStationDefinitionId,
            ownerId: 1,
            column: 10,
            row: 4,
            entityIndex: 2);
        Building second = AiTestScenario.AddBuilding(
            state.Map,
            WeaponsBuildingDefinitionId,
            ownerId: 1,
            column: 16,
            row: 4,
            entityIndex: 3);
        state.Production.StartBuildingUpgrade(Guid.NewGuid(), 1, research.Id, running.Id);

        BuildingUpgradeAvailability availability = AiTestScenario
            .CreateWorldView(state, playerId: 1)
            .EvaluateUpgrade(research.Id, second.Id);

        Assert.Equal(BuildingUpgradeBlockReason.UpgradeAlreadyRunning, availability.BlockReason);
        AssertAgreesWithCommandValidation(state, research.Id, second.Id, availability);
    }

    /// <summary>
    /// Verifies that a paused faction-wide weapons upgrade still blocks a second building.
    /// </summary>
    /// <remarks>
    /// This is the clause the plan expected every computer player to reconstruct from its own
    /// observations. Pausing an order looks like releasing it and does not, so a bot that stops
    /// at "no unpaused upgrade is running" concludes the opposite of what the host will do.
    /// </remarks>
    [Fact]
    public void APausedWeaponsUpgradeStillBlocksASecondWeaponsBuilding()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Building research = AiTestScenario.AddBuilding(
            state.Map,
            ResearchBuildingDefinitionId,
            ownerId: 1,
            column: 4,
            row: 4,
            entityIndex: 1);
        Building claimed = AiTestScenario.AddBuilding(
            state.Map,
            WeaponsBuildingDefinitionId,
            ownerId: 1,
            column: 10,
            row: 4,
            entityIndex: 2);
        Building other = AiTestScenario.AddBuilding(
            state.Map,
            SecondWeaponsBuildingDefinitionId,
            ownerId: 1,
            column: 16,
            row: 4,
            entityIndex: 3);
        var orderId = Guid.NewGuid();
        state.Production.StartBuildingUpgrade(orderId, 1, research.Id, claimed.Id);
        state.Production.PauseBuildingUpgrade(orderId, 1);

        BuildingUpgradeAvailability availability = AiTestScenario
            .CreateWorldView(state, playerId: 1)
            .EvaluateUpgrade(research.Id, other.Id);

        Assert.False(availability.CanStart);
        Assert.Equal(BuildingUpgradeBlockReason.WeaponsUpgradeConflict, availability.BlockReason);
        AssertAgreesWithCommandValidation(state, research.Id, other.Id, availability);
    }

    /// <summary>
    /// Verifies that the paused order's own building may resume without being blocked.
    /// </summary>
    [Fact]
    public void ThePausedUpgradesOwnBuildingMayStillResume()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Building research = AiTestScenario.AddBuilding(
            state.Map,
            ResearchBuildingDefinitionId,
            ownerId: 1,
            column: 4,
            row: 4,
            entityIndex: 1);
        Building claimed = AiTestScenario.AddBuilding(
            state.Map,
            WeaponsBuildingDefinitionId,
            ownerId: 1,
            column: 10,
            row: 4,
            entityIndex: 2);
        var orderId = Guid.NewGuid();
        state.Production.StartBuildingUpgrade(orderId, 1, research.Id, claimed.Id);
        state.Production.PauseBuildingUpgrade(orderId, 1);

        BuildingUpgradeAvailability availability = AiTestScenario
            .CreateWorldView(state, playerId: 1)
            .EvaluateUpgrade(research.Id, claimed.Id);

        Assert.True(availability.CanStart);
        AssertAgreesWithCommandValidation(state, research.Id, claimed.Id, availability);
    }

    /// <summary>Checks the same paused order through planning, validation and execution.</summary>
    [Theory]
    [InlineData(0, BuildingUpgradeBlockReason.None)]
    [InlineData(1, BuildingUpgradeBlockReason.MatchTechnologyLimit)]
    public void PausedOrdersRespectTheCurrentTechnologyCap(int level, BuildingUpgradeBlockReason expected)
    {
        LockstepGameState state = CreateStateWithTechnologyCap(maximumTechnologyLevel: 1);
        Building research = AiTestScenario.AddBuilding(state.Map, ResearchBuildingDefinitionId, 1, 4, 4, 1);
        Building target = AiTestScenario.AddBuilding(state.Map, PowerStationDefinitionId, 1, 10, 4, 2);
        var orderId = Guid.NewGuid();
        ProductionOrder original = state.Production.StartBuildingUpgrade(orderId, 1, research.Id, target.Id);
        state.Production.PauseBuildingUpgrade(orderId, 1);
        target.RestoreUpgradeLevel(level);
        var before = GameStateHasher.Compute(state);

        BuildingUpgradeAvailability availability = AiTestScenario.CreateWorldView(state, playerId: 1)
            .EvaluateUpgrade(research.Id, target.Id);
        Assert.Equal(expected, availability.BlockReason);
        Assert.Equal(level == 0, availability.CanStart);
        AssertAgreesWithCommandValidation(state, research.Id, target.Id, availability);

        if (availability.CanStart)
        {
            ProductionOrder resumed = state.Production.StartBuildingUpgrade(Guid.NewGuid(), 1, research.Id, target.Id);
            Assert.Same(original, resumed);
            Assert.False(original.IsPaused);
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() =>
                state.Production.StartBuildingUpgrade(Guid.NewGuid(), 1, research.Id, target.Id));
            Assert.True(original.IsPaused);
            Assert.Equal(before, GameStateHasher.Compute(state));
        }

        Assert.Same(original, Assert.Single(state.Production.Orders));
    }

    /// <summary>Verifies that a foreign player's buildings are never upgradeable.</summary>
    [Fact]
    public void AForeignBuildingIsNotUpgradeable()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Building research = AiTestScenario.AddBuilding(
            state.Map,
            ResearchBuildingDefinitionId,
            ownerId: 1,
            column: 4,
            row: 4,
            entityIndex: 1);
        Building foreign = AiTestScenario.AddBuilding(
            state.Map,
            PowerStationDefinitionId,
            ownerId: 2,
            column: 10,
            row: 4,
            entityIndex: 2);

        BuildingUpgradeAvailability availability = AiTestScenario
            .CreateWorldView(state, playerId: 1)
            .EvaluateUpgrade(research.Id, foreign.Id);

        Assert.Equal(
            BuildingUpgradeBlockReason.TargetBuildingUnavailable,
            availability.BlockReason);
        AssertAgreesWithCommandValidation(state, research.Id, foreign.Id, availability);
    }

    /// <summary>The Remnants oil extractor, which carries no upgrade levels.</summary>
    private const int RemnantsOilExtractorDefinitionId = 87;

    /// <summary>
    /// Creates a two-player state whose players share one technology cap.
    /// </summary>
    /// <param name="maximumTechnologyLevel">The cap every player obeys.</param>
    /// <returns>The prepared state.</returns>
    private static LockstepGameState CreateStateWithTechnologyCap(int maximumTechnologyLevel) =>
        LockstepGameState.CreateInitialState(
            [
                new PlayerProductionState(
                    1,
                    SpriteFiles.GameSpriteFaction.Remnants,
                    5000,
                    maximumTechnologyLevel),
                new PlayerProductionState(
                    2,
                    SpriteFiles.GameSpriteFaction.Remnants,
                    5000,
                    maximumTechnologyLevel),
            ],
            randomSeed: 42);

    /// <summary>
    /// Asserts that the host would accept exactly the upgrades the oracle permits.
    /// </summary>
    /// <param name="state">The state answering both questions.</param>
    /// <param name="researchBuildingId">The research building of the prospective upgrade.</param>
    /// <param name="targetBuildingId">The target of the prospective upgrade.</param>
    /// <param name="availability">The answer the computer-player query gave.</param>
    private static void AssertAgreesWithCommandValidation(
        LockstepGameState state,
        Guid researchBuildingId,
        Guid targetBuildingId,
        BuildingUpgradeAvailability availability) =>
        Assert.Equal(
            availability.CanStart,
            state.IsCommandValid(GameCommand.StartBuildingUpgrade(
                1,
                sequence: 1,
                researchBuildingId,
                targetBuildingId)));
}
