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
using GameCoreLib.Actions;
using GameCoreLib.Buildings;
using GameCoreLib.Enums;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.LevelFiles;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Runs long computer-versus-computer matches and holds them to the state invariants.
/// </summary>
/// <remarks>
/// This is the test that is supposed to meet the next crash before a player does. The
/// simulation no longer aborts a match over a broken invariant, which is right for the running
/// game and would be wrong here: an inconsistency that nobody notices is one that stays. So the
/// same check that the game now repairs quietly is applied here as an assertion, over matches
/// long enough for construction, combat, destruction, and recycling to overlap.
/// </remarks>
public sealed class MatchSoakTests
{
    /// <summary>The simulated duration of one soak match.</summary>
    private const int SoakTicks = GameRules.TicksPerSecond * 150;

    /// <summary>The tick distance between two invariant checks.</summary>
    private const int InvariantIntervalTicks = GameRules.TicksPerSecond * 5;

    /// <summary>
    /// Verifies that a long four-player match never fails and never breaks its invariants.
    /// </summary>
    /// <param name="seed">The match seed.</param>
    [Theory]
    [Trait("Category", "LongRunning")]
    [InlineData(4711)]
    [InlineData(20_260_829)]
    [InlineData(int.MaxValue)]
    public void LongMatchKeepsRunningAndStaysConsistent(int seed)
    {
        HeadlessMatch match = CreateCrowdedMatch(seed);
        PrepareActiveSimulation(match);

        for (int tick = 1; tick <= SoakTicks && !match.IsComplete; tick++)
        {
            match.AdvanceTick();
            if (tick % InvariantIntervalTicks == 0)
            {
                AssertEntityReferencesAreIntact(match.State, tick);
            }
        }

        AssertEntityReferencesAreIntact(match.State, match.CurrentTick);
        Assert.Equal(SoakTicks, match.CurrentTick);
        Assert.Empty(match.CreateResult().AiFailures);
        Assert.True(match.CreateResult().Players.Sum(player => player.Losses) > 0);
        // Persistent AI goals may still produce; only the fixture's finite purchase must have ended.
        Assert.DoesNotContain(match.State.Production.Orders, order =>
            order.Id == new Guid("00000000-0000-0000-0000-000000000101"));
        Assert.Contains(match.State.Map.Entities.OfType<Building>(), building =>
            building.Id == new Guid("00000000-0000-0000-0000-000000000102") &&
            building.State == StructureState.Operational);
        Assert.DoesNotContain(match.State.Map.Entities, entity =>
            entity.Id == new Guid("00000000-0000-0000-0000-000000000103"));
    }

    /// <summary>Starts finite fixture production and combat alongside the computer players' headquarters deployment.</summary>
    /// <remarks>The test exercises changing state even before the bots finish establishing their camps.</remarks>
    private static void PrepareActiveSimulation(HeadlessMatch match)
    {
        GameMap map = match.State.Map;
        Building barracks = AiTestScenario.AddBuilding(map, 75, 1, 8, 55, 100);
        match.State.Production.StartProduct(
            new Guid("00000000-0000-0000-0000-000000000101"), 1, barracks.Id, 6, quantity: 4);
        var buildings = new BuildingSystem(map);
        buildings.StartDirectConstruction(new Guid("00000000-0000-0000-0000-000000000102"),
            75, AiTestScenario.CellPosition(15, 55), 1);
        Building recycled = AiTestScenario.AddBuilding(map, 75, 1, 22, 55, 103);
        map.RemoveEntity(recycled);
        recycled.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000103"));
        map.AddEntity(recycled);
        buildings.StartRecycling(recycled.Id);
        AiTestScenario.AddBuilding(map, 87, 1, 12, 65, 104);
        AiTestScenario.AddBuilding(map, 84, 1, 20, 65, 105);
        AiTestScenario.AddVehicle(map, 48, 1, 12, 70, 106);
        for (int index = 0; index < 4; index++)
        {
            Infantry first = AiTestScenario.AddInfantry(map, 6, 1, 30, 45 + index, 110 + index);
            Infantry second = AiTestScenario.AddInfantry(map, 6, 2, 34, 45 + index, 120 + index);
            first.AssignAction(UnitActionKind.Attack, second.Id, second.Position);
            second.AssignAction(UnitActionKind.Attack, first.Id, first.Position);
        }
    }

    /// <summary>
    /// Verifies that a state hash never fails over an inconsistency the simulation produced.
    /// </summary>
    /// <remarks>
    /// Hashing serializes the complete state, and it used to validate it on the way. That put a
    /// strict archive check on the host's hot path, where a single stale reference ended the
    /// match once a second. Hashing has to be a read-only operation that always succeeds.
    /// </remarks>
    [Fact]
    public void StateHashSurvivesAStaleReference()
    {
        HeadlessMatch match = CreateCrowdedMatch(seed: 4711);
        AdvanceTicks(match, GameRules.TicksPerSecond * 20);
        MobileEntity unit = match.State.Map.Entities.OfType<MobileEntity>().First();
        unit.RestorePendingAction(Actions.UnitActionKind.Attack, Guid.NewGuid());

        ulong hash = GameStateHasher.Compute(match.State);
        byte[] snapshot = GameStateSnapshotCodec.Serialize(match.State);

        Assert.NotEqual(0UL, hash);
        Assert.NotEmpty(snapshot);
    }

    /// <summary>
    /// Verifies that a snapshot carrying a stale reference still restores into a usable state.
    /// </summary>
    [Fact]
    public void SnapshotWithStaleReferenceRestoresRepaired()
    {
        HeadlessMatch match = CreateCrowdedMatch(seed: 4711);
        AdvanceTicks(match, GameRules.TicksPerSecond * 20);
        MobileEntity unit = match.State.Map.Entities.OfType<MobileEntity>().First();
        unit.RestorePendingAction(Actions.UnitActionKind.Attack, Guid.NewGuid());

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(match.State));

        MobileEntity restoredUnit = Assert.IsAssignableFrom<MobileEntity>(
            restored.Map.Entities.Single(entity => entity.Id == unit.Id));
        Assert.Null(restoredUnit.TargetEntityId);
        Assert.Null(restoredUnit.PendingActionKind);
        AssertEntityReferencesAreIntact(restored, restored.CurrentTick);
    }

    /// <summary>
    /// Asserts that no entity of a state references an entity that does not exist.
    /// </summary>
    /// <param name="state">The state to check.</param>
    /// <param name="tick">The tick the check belongs to, used in the failure message.</param>
    private static void AssertEntityReferencesAreIntact(LockstepGameState state, int tick)
    {
        Exception? failure = Record.Exception(() => GameLevelArchiveData.ValidateEntityTargets(
            state.Map.Entities,
            state.Map.Entities.Select(entity => entity.Id).ToHashSet()));

        Assert.True(
            failure is null,
            $"The state broke an entity-reference invariant at tick {tick}: {failure?.Message}");
    }

    /// <summary>
    /// Creates a four-player match whose teams meet early on a small map.
    /// </summary>
    /// <param name="seed">The match seed.</param>
    /// <returns>The prepared match.</returns>
    /// <remarks>
    /// The map is deliberately tight. Structures, tankers, and units then compete for the same
    /// ground, which is where destruction and recycling overlap with references being held.
    /// </remarks>
    private static HeadlessMatch CreateCrowdedMatch(int seed) =>
        HeadlessMatch.Create(new HeadlessMatchSetup(
            CreateCrowdedLevel(),
            [
                new HeadlessPlayerSetup(
                    1,
                    GameSpriteFaction.Remnants,
                    teamId: 1,
                    aiSelection: new PlayerAiSelection(HeadquartersTestAiFactory.FactoryId)),
                new HeadlessPlayerSetup(
                    2,
                    GameSpriteFaction.Ashborn,
                    teamId: 2,
                    aiSelection: new PlayerAiSelection(HeadquartersTestAiFactory.FactoryId)),
                new HeadlessPlayerSetup(
                    3,
                    GameSpriteFaction.Mechanoids,
                    teamId: 3,
                    aiSelection: new PlayerAiSelection(HeadquartersTestAiFactory.FactoryId)),
                new HeadlessPlayerSetup(
                    4,
                    GameSpriteFaction.Remnants,
                    teamId: 4,
                    aiSelection: new PlayerAiSelection(HeadquartersTestAiFactory.FactoryId)),
            ])
        {
            RandomSeed = seed,
        });

    /// <summary>
    /// Creates a small level with oil sources between the start positions.
    /// </summary>
    /// <returns>The prepared level.</returns>
    private static GameLevel CreateCrowdedLevel()
    {
        var map = new GameMap(80, 80);
        var level = new GameLevel(map);
        for (int index = 0; index < GameRules.MaximumPlayerCount; index++)
        {
            level.AddStartPosition(new StartPosition
            {
                PosX = 320 + index % 4 * 480,
                PosY = 320 + index / 4 * 960,
            });
        }

        // Oil is what puts tankers on the map, and tankers are the units that hold the longest
        // lived references to structures that may be destroyed while they travel.
        for (int index = 0; index < 8; index++)
        {
            map.AddEntity(new OilPatch(
                Numerics.FixedVector2.FromPixels(480 + index % 4 * 480, 640 + index / 4 * 640),
                ownerId: 0,
                spriteId: 16));
        }

        return level;
    }

    /// <summary>
    /// Advances a match by a number of ticks.
    /// </summary>
    /// <param name="match">The running match.</param>
    /// <param name="ticks">The number of ticks to advance.</param>
    private static void AdvanceTicks(HeadlessMatch match, int ticks)
    {
        for (int tick = 0; tick < ticks && !match.IsComplete; tick++)
        {
            match.AdvanceTick();
        }
    }
}
