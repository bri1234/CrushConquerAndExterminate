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
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Enums;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies that a headless match runs on its own and repeats exactly from its seed.
/// </summary>
public sealed class HeadlessMatchTests
{
    /// <summary>
    /// Verifies that a result carries the metadata a rerun of the same match needs.
    /// </summary>
    [Fact]
    public void ResultCarriesReproductionMetadata()
    {
        GameLevel level = CreateLevel();
        var setup = new HeadlessMatchSetup(
            level,
            [
                new HeadlessPlayerSetup(
                    1,
                    GameSpriteFaction.Remnants,
                    teamId: 1,
                    MultiplayerAiSkill.High,
                    new PlayerAiSelection(HeadquartersTestAiFactory.FactoryId)),
                new HeadlessPlayerSetup(2, GameSpriteFaction.Ashborn, teamId: 2),
            ])
        {
            MapName = "MLTI_07",
            RandomSeed = 90210,
            Resources = 7500,
            MaximumTechLevel = 3,
            VictoryMode = MultiplayerVictoryMode.DeathMatch,
            OilDeposits = MultiplayerOilDeposits.High,
            FlowFieldsEnabled = false,
            BuildingSpeedMultiplier = 4,
            StartPositionIndices = new Dictionary<int, int> { [1] = 3, [2] = 5 },
        };

        HeadlessMatchMetadata metadata = HeadlessMatch.Create(setup).CreateResult().Metadata;

        Assert.Equal("MLTI_07", metadata.MapName);
        Assert.Equal(GameLevelHasher.Compute(level), metadata.MapHash);
        Assert.Equal(90210, metadata.RandomSeed);
        Assert.Equal(7500, metadata.Resources);
        Assert.Equal(3, metadata.MaximumTechLevel);
        Assert.Equal(MultiplayerOilDeposits.High, metadata.OilDeposits);
        Assert.False(metadata.FlowFieldsEnabled);
        Assert.Equal(4, metadata.BuildingSpeedMultiplier);

        HeadlessPlayerMetadata first = metadata.Players[0];
        Assert.Equal(HeadquartersTestAiFactory.FactoryId, first.AiFactoryId);
        Assert.Null(first.AiConfigurationId);
        Assert.Equal(MultiplayerAiSkill.High, first.Skill);
        Assert.Equal(3, first.StartPositionIndex);
        Assert.Null(metadata.Players[1].AiFactoryId);
        Assert.Equal(5, metadata.Players[1].StartPositionIndex);
    }

    /// <summary>
    /// Verifies that the result reports the decision, the state hash, and the score table.
    /// </summary>
    [Fact]
    public void ResultReportsOutcomeStatisticsAndStateHash()
    {
        HeadlessMatch match = CreateMatch(seed: 4711);
        match.State.Production.Players[1].RecordKill(isFriendlyFire: false);
        match.State.Production.Players[1].RecordKill(isFriendlyFire: true);
        match.State.Production.Players[2].RecordLoss(wasCrushed: true);

        HeadlessMatchResult running = match.CreateResult();
        match.State.Map.RemoveEntities(entity => entity.OwnerId == 2);
        AdvanceTicks(match, 1);
        HeadlessMatchResult decided = match.CreateResult();

        Assert.Equal(HeadlessMatchOutcome.Undecided, running.Outcome);
        Assert.Null(running.WinningTeamId);
        Assert.Equal(GameStateHasher.Compute(match.State), decided.StateHash);
        Assert.Equal(HeadlessMatchOutcome.Decided, decided.Outcome);
        Assert.Equal(1, decided.WinningTeamId);
        Assert.Equal([1], decided.WinningPlayerIds);

        MatchPlayerStatistics scorer = running.Players.Single(player => player.PlayerId == 1);
        MatchPlayerStatistics victim = running.Players.Single(player => player.PlayerId == 2);
        Assert.Equal(1, scorer.Kills);
        Assert.Equal(1, scorer.FriendlyFireKills);
        Assert.Equal(1, victim.Losses);
        Assert.Equal(1, victim.CrushedLosses);
        Assert.Equal(0, victim.Kills);
        Assert.True(victim.UnitCount > 0);
    }

    /// <summary>
    /// Verifies that the level hash separates maps a name alone would not.
    /// </summary>
    [Fact]
    public void LevelHashCoversTerrainAndStartPositions()
    {
        GameLevel level = CreateLevel();
        GameLevel identical = CreateLevel();
        GameLevel changedTerrain = CreateLevel();
        changedTerrain.Map.Tiles[10, 10].Terrain = TerrainAttribute.DeepWater;
        GameLevel movedStart = CreateLevel();
        movedStart.AddStartPosition(new StartPosition { PosX = 64, PosY = 64 });

        ulong hash = GameLevelHasher.Compute(level);

        Assert.Equal(hash, GameLevelHasher.Compute(identical));
        Assert.NotEqual(hash, GameLevelHasher.Compute(changedTerrain));
        Assert.NotEqual(hash, GameLevelHasher.Compute(movedStart));
    }

    /// <summary>The number of ticks the deterministic comparison covers.</summary>
    private const int ComparedTicks = GameRules.TicksPerSecond * 30;

    /// <summary>
    /// Verifies that the same seed produces the same state at every compared tick.
    /// </summary>
    /// <remarks>
    /// This is the guarantee every later change to the simulation is measured against: a
    /// headless run is only usable for training and regression testing while repeating it
    /// reproduces it exactly.
    /// </remarks>
    [Fact]
    public void SameSeedProducesTheSameStateHashSequence()
    {
        ulong[] first = RunAndCollectHashes(seed: 4711);
        ulong[] second = RunAndCollectHashes(seed: 4711);

        Assert.Equal(first, second);
    }

    /// <summary>
    /// Verifies that a resume restores the whole state and creates new computer players.
    /// </summary>
    /// <remarks>
    /// The scripted players keep no memory, so the match goes on exactly as without the resume. A state the
    /// save-game codec lost would show as a different hash.
    /// </remarks>
    [Fact]
    public void ResumedMatchContinuesWithTheSameStateAndNewPlayers()
    {
        HeadlessMatch uninterrupted = CreateMatch(seed: 4711);
        HeadlessMatch resumed = HeadlessMatch.Create(new HeadlessMatchSetup(
            CreateLevel(),
            [
                new HeadlessPlayerSetup(1, GameSpriteFaction.Remnants, teamId: 1,
                    aiSelection: new PlayerAiSelection(HeadquartersTestAiFactory.FactoryId)),
                new HeadlessPlayerSetup(2, GameSpriteFaction.Ashborn, teamId: 2,
                    aiSelection: new PlayerAiSelection(HeadquartersTestAiFactory.FactoryId)),
            ])
        {
            RandomSeed = 4711,
            ResumeTicks = [40, 10],
        });
        IPlayerAi firstPlayer = resumed.ComputerPlayers[0];

        for (int index = 0; index < ComparedTicks; index++)
        {
            uninterrupted.AdvanceTick();
            resumed.AdvanceTick();
            Assert.Equal(GameStateHasher.Compute(uninterrupted.State), GameStateHasher.Compute(resumed.State));
        }

        Assert.NotSame(firstPlayer, resumed.ComputerPlayers[0]);
        Assert.Equal([10, 40], resumed.CreateResult().Metadata.ResumeTicks);
        Assert.Empty(resumed.CreateResult().AiFailures);
    }

    /// <summary>
    /// Verifies that creating matches leaves the reusable level template untouched.
    /// </summary>
    [Fact]
    public void ReusingLevelCreatesIndependentMatches()
    {
        GameLevel level = CreateLevel();
        var sourceOilPatch = new OilPatch(
            FixedVector2.FromPixels(1600, 1600),
            ownerId: 0,
            spriteId: 16);
        level.Map.AddEntity(sourceOilPatch);
        var setup = new HeadlessMatchSetup(
            level,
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
            ])
        {
            RandomSeed = 4711,
        };

        HeadlessMatch first = HeadlessMatch.Create(setup);
        HeadlessMatch second = HeadlessMatch.Create(setup);

        Assert.Same(sourceOilPatch, Assert.Single(level.Map.Entities));
        Assert.Equal(OilPatch.MaximumOilContent, sourceOilPatch.OilContent);
        Assert.NotSame(level.Map, first.State.Map);
        Assert.NotSame(first.State.Map, second.State.Map);
        Assert.NotSame(
            sourceOilPatch,
            first.State.Map.Entities.Single(entity => entity.Id == sourceOilPatch.Id));
        Assert.Equal(
            OilPatch.NormalOilContent,
            first.State.Map.Entities.OfType<OilPatch>().Single().OilContent);
        Assert.Equal(GameStateHasher.Compute(first.State), GameStateHasher.Compute(second.State));

        first.AdvanceTick();

        Assert.Equal(0, second.CurrentTick);
        Assert.NotEqual(GameStateHasher.Compute(first.State), GameStateHasher.Compute(second.State));
    }

    /// <summary>Finite exercise stocks override only named sources and remain detached from caller-owned maps/dictionaries.</summary>
    [Fact]
    public void DepletionExerciseStocksAreRecordedAndIsolated()
    {
        var level = CreateLevel();
        var first = new OilPatch(FixedVector2.FromPixels(640, 320), 0, 16);
        var second = new OilPatch(FixedVector2.FromPixels(640, 640), 0, 16);
        level.Map.AddEntity(first);
        level.Map.AddEntity(second);
        var contents = new Dictionary<Guid, int> { [first.Id] = 240 };
        var setup = new HeadlessMatchSetup(level,
            [new HeadlessPlayerSetup(1, GameSpriteFaction.Remnants, 1), new HeadlessPlayerSetup(2, GameSpriteFaction.Ashborn, 2)])
        { InitialOilContents = contents, OilDeposits = MultiplayerOilDeposits.Unlimited };
        contents[first.Id] = 0;
        var match = HeadlessMatch.Create(setup);
        var patches = match.State.Map.Entities.OfType<OilPatch>().ToDictionary(source => source.Id);
        Assert.Equal(240, patches[first.Id].OilContent);
        Assert.False(patches[first.Id].IsOilUnlimited);
        Assert.True(patches[second.Id].IsOilUnlimited);
        Assert.Equal(240, match.Metadata.InitialOilContents[first.Id]);
        Assert.Equal(OilPatch.MaximumOilContent, first.OilContent);
        Assert.Throws<ArgumentException>(() => new HeadlessMatchSetup(level, setup.Players)
        { InitialOilContents = new Dictionary<Guid, int> { [Guid.NewGuid()] = 240 } });
        Assert.Throws<ArgumentException>(() => new HeadlessMatchSetup(level, setup.Players)
        { InitialOilContents = new Dictionary<Guid, int> { [first.Id] = -1 } });
    }

    /// <summary>
    /// Verifies that computer-player seed derivation remains stable across processes and hosts.
    /// </summary>
    [Fact]
    public void ComputerPlayerSeedHasStableKnownValue()
    {
        Assert.Equal(1_870_269, AiSeed.Create(matchSeed: 4711, playerId: 2));
    }

    /// <summary>
    /// Verifies the complete state against a value that is stable across process boundaries.
    /// </summary>
    /// <remarks>
    /// The value changes whenever the simulation itself changes, which is exactly what it is
    /// there to catch. The canonical snapshot also includes each player's witnessed deaths, declared alliances, and
    /// the last command sequence the simulation applied for each player, as well as their production cost and time
    /// factors.
    /// This baseline uses the scripted headquarters player and the deterministic headless scenario below.
    /// </remarks>
    [Fact]
    public void KnownSetupProducesStableStateHash()
    {
        HeadlessMatch match = CreateMatch(seed: 4711);
        AdvanceTicks(match, GameRules.TicksPerSecond * 30);

        Assert.Equal(12_239_225_676_390_623_796UL, GameStateHasher.Compute(match.State));
    }

    /// <summary>
    /// Verifies that invalid rule values are rejected while the setup is constructed.
    /// </summary>
    [Fact]
    public void InvalidRuleValuesAreRejectedBySetup()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateSetup(resources: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateSetup(maximumTechLevel: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateSetup(maximumTechLevel: 6));
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateSetup(buildingSpeedMultiplier: 0));
    }

    /// <summary>
    /// Verifies that the computer players actually act during headless ticks.
    /// </summary>
    /// <remarks>
    /// Nothing in this test issues a command. A deployed headquarters can therefore only come
    /// from the computer player the match created, which makes it the check that the headless
    /// pipeline is wired up the same way the networked host is.
    /// </remarks>
    [Fact]
    public void ComputerPlayersActWithoutAnyExternalCommand()
    {
        HeadlessMatch match = CreateMatch(seed: 1234);
        Assert.Empty(match.State.Map.Entities.OfType<Building>());

        AdvanceTicks(match, GameRules.TicksPerSecond * 30);

        Assert.Contains(
            match.State.Map.Entities.OfType<Building>(),
            building => building.OwnerId == 1);
        Assert.Contains(
            match.State.Map.Entities.OfType<Building>(),
            building => building.OwnerId == 2);
    }

    /// <summary>
    /// Verifies that a passive slot keeps its starting force but never acts.
    /// </summary>
    [Fact]
    public void PassiveSlotIssuesNoCommands()
    {
        HeadlessMatch match = HeadlessMatch.Create(new HeadlessMatchSetup(
            CreateLevel(),
            [
                new HeadlessPlayerSetup(
                    1,
                    GameSpriteFaction.Remnants,
                    teamId: 1,
                    aiSelection: new PlayerAiSelection(HeadquartersTestAiFactory.FactoryId)),
                new HeadlessPlayerSetup(2, GameSpriteFaction.Ashborn, teamId: 2, aiSelection: null),
            ])
        {
            RandomSeed = 99,
        });

        AdvanceTicks(match, GameRules.TicksPerSecond * 30);

        Assert.Contains(
            match.State.Map.Entities.OfType<Building>(),
            building => building.OwnerId == 1);
        Assert.DoesNotContain(
            match.State.Map.Entities.OfType<Building>(),
            building => building.OwnerId == 2);
        Assert.Contains(
            match.State.Map.Entities.OfType<Vehicle>(),
            vehicle => vehicle.OwnerId == 2);
    }

    /// <summary>
    /// Verifies that an explicit start-position assignment places every player where it asks.
    /// </summary>
    /// <remarks>
    /// Varying the start positions between otherwise identical runs is what keeps a training
    /// batch from being the same match repeated, so the assignment has to be honoured exactly.
    /// </remarks>
    [Fact]
    public void ExplicitStartPositionsPlaceEveryPlayer()
    {
        GameLevel level = CreateLevel();
        HeadlessMatch match = HeadlessMatch.Create(new HeadlessMatchSetup(
            level,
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
            ])
        {
            RandomSeed = 21,
            StartPositionIndices = new Dictionary<int, int> { [1] = 5, [2] = 3 },
        });

        Assert.Equal(
            level.StartPositions[5].PosX,
            ClosestStartingUnitX(match, playerId: 1, level));
        Assert.Equal(
            level.StartPositions[3].PosX,
            ClosestStartingUnitX(match, playerId: 2, level));
    }

    /// <summary>
    /// Verifies that an assignment reusing one start position is rejected.
    /// </summary>
    [Fact]
    public void DuplicateStartPositionsAreRejected()
    {
        var setup = new HeadlessMatchSetup(
            CreateLevel(),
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
            ])
        {
            StartPositionIndices = new Dictionary<int, int> { [1] = 2, [2] = 2 },
        };

        Assert.Throws<InvalidOperationException>(() => HeadlessMatch.Create(setup));
    }

    /// <summary>
    /// Verifies that a decided match refuses to advance instead of looping forever.
    /// </summary>
    [Fact]
    public void DecidedMatchRejectsFurtherTicks()
    {
        HeadlessMatch match = CreateMatch(seed: 7);
        match.State.Map.RemoveEntities(entity => entity.OwnerId == 2);
        match.AdvanceTick();

        Assert.True(match.IsComplete);
        Assert.Throws<InvalidOperationException>(match.AdvanceTick);
    }

    /// <summary>
    /// Runs one match and records the state hash of every compared tick.
    /// </summary>
    /// <param name="seed">The match seed.</param>
    /// <returns>The state hash after every tick.</returns>
    private static ulong[] RunAndCollectHashes(int seed)
    {
        HeadlessMatch match = CreateMatch(seed);
        var hashes = new ulong[ComparedTicks];
        for (int index = 0; index < hashes.Length; index++)
        {
            match.AdvanceTick();
            hashes[index] = GameStateHasher.Compute(match.State);
        }

        Assert.Empty(match.CreateResult().AiFailures);

        return hashes;
    }

    /// <summary>
    /// Creates a two-player computer match on a plain map.
    /// </summary>
    /// <param name="seed">The match seed.</param>
    /// <returns>The prepared match.</returns>
    private static HeadlessMatch CreateMatch(int seed) =>
        HeadlessMatch.Create(new HeadlessMatchSetup(
            CreateLevel(),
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
            ])
        {
            RandomSeed = seed,
        });

    /// <summary>
    /// Creates a setup with independently selectable rule values.
    /// </summary>
    /// <param name="resources">The starting resource count.</param>
    /// <param name="maximumTechLevel">The maximum technology level.</param>
    /// <param name="buildingSpeedMultiplier">The building speed multiplier.</param>
    /// <returns>The validated setup.</returns>
    private static HeadlessMatchSetup CreateSetup(
        int resources = HeadlessMatchSetup.DefaultResources,
        int maximumTechLevel = HeadlessMatchSetup.DefaultMaximumTechLevel,
        int buildingSpeedMultiplier = 1) =>
        new(
            CreateLevel(),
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
            ])
        {
            Resources = resources,
            MaximumTechLevel = maximumTechLevel,
            BuildingSpeedMultiplier = buildingSpeedMultiplier,
        };

    /// <summary>
    /// Gets the start-position column one player's starting force was placed around.
    /// </summary>
    /// <param name="match">The prepared match.</param>
    /// <param name="playerId">The player whose starting force is inspected.</param>
    /// <param name="level">The level holding the candidate start positions.</param>
    /// <returns>The column of the nearest level start position.</returns>
    private static int ClosestStartingUnitX(HeadlessMatch match, int playerId, GameLevel level)
    {
        float unitX = match.State.Map.Entities
            .OfType<MobileEntity>()
            .First(unit => unit.OwnerId == playerId)
            .Position.X.ToSingle();
        return level.StartPositions
            .Select(position => position.PosX)
            .OrderBy(positionX => Math.Abs(positionX - unitX))
            .First();
    }

    /// <summary>
    /// Creates a plain level with one start position per player slot.
    /// </summary>
    /// <returns>The prepared level.</returns>
    private static GameLevel CreateLevel()
    {
        var map = new GameMap(100, 100);
        var level = new GameLevel(map);
        for (int index = 0; index < GameRules.MaximumPlayerCount; index++)
        {
            level.AddStartPosition(new StartPosition
            {
                PosX = 320 + index % 4 * 640,
                PosY = 320 + index / 4 * 1280,
            });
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

        Assert.Empty(match.CreateResult().AiFailures);
    }
}
