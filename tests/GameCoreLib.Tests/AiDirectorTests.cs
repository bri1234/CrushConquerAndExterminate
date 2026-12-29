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
using GameCoreLib.Multiplayer.Lobby;
using Xunit;

// The deprecated live gameplay lists stay covered while GameAi.Basic still reads them.
#pragma warning disable CCEAI001

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies scheduling and situation handling of the host-side computer-player driver.
/// </summary>
public sealed class AiDirectorTests
{
    /// <summary>
    /// Verifies that a computer player decides at its profile rate rather than every tick.
    /// </summary>
    [Fact]
    public void DecisionsFollowTheProfileInterval()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        var player = new RecordingPlayerAi(1, new AiSkillProfile(MultiplayerAiSkill.Normal, 20, 8));
        var director = new AiDirector([player]);

        List<int> decisionTicks = [];
        for (int tick = 1; tick <= 45; tick++)
        {
            int before = player.ThinkCount;
            director.Advance(state, tick, _ => true);
            if (player.ThinkCount > before)
            {
                decisionTicks.Add(tick);
            }
        }

        Assert.Equal(new[] { 1, 21, 41 }, decisionTicks);
    }

    /// <summary>
    /// Verifies that two slots at the same skill never decide in the same tick.
    /// </summary>
    [Fact]
    public void SlotsAreSpreadAcrossTicks()
    {
        LockstepGameState state = AiTestScenario.CreateState(3);
        var first = new RecordingPlayerAi(1, new AiSkillProfile(MultiplayerAiSkill.Normal, 20, 8));
        var second = new RecordingPlayerAi(2, new AiSkillProfile(MultiplayerAiSkill.Normal, 20, 8));
        var director = new AiDirector([second, first]);

        for (int tick = 1; tick <= 20; tick++)
        {
            int firstBefore = first.ThinkCount;
            int secondBefore = second.ThinkCount;
            director.Advance(state, tick, _ => true);
            Assert.False(
                first.ThinkCount > firstBefore && second.ThinkCount > secondBefore,
                $"Both slots decided in tick {tick}.");
        }

        Assert.Equal(1, first.ThinkCount);
        Assert.Equal(1, second.ThinkCount);
    }

    /// <summary>
    /// Verifies that all eight slots share the five Extreme offsets as evenly as possible.
    /// </summary>
    [Fact]
    public void ExtremeSlotsAreSpreadAsEvenlyAsPossible()
    {
        LockstepGameState state = AiTestScenario.CreateState(GameRules.MaximumPlayerCount);
        AiSkillProfile profile = AiSkillProfile.FromSkill(MultiplayerAiSkill.Extreme);
        RecordingPlayerAi[] players = Enumerable.Range(1, GameRules.MaximumPlayerCount)
            .Select(playerId => new RecordingPlayerAi(playerId, profile))
            .ToArray();
        var director = new AiDirector(players.Reverse());
        var decisionsByTick = new int[profile.ThinkIntervalTicks];

        for (int tick = 1; tick <= profile.ThinkIntervalTicks; tick++)
        {
            int decisionsBefore = players.Sum(player => player.ThinkCount);
            director.Advance(state, tick, _ => true);
            decisionsByTick[tick - 1] = players.Sum(player => player.ThinkCount) - decisionsBefore;
        }

        Assert.All(players, player => Assert.Equal(1, player.ThinkCount));
        Assert.Equal(GameRules.MaximumPlayerCount, decisionsByTick.Sum());
        Assert.Equal(2, decisionsByTick.Max());
        Assert.Equal(1, decisionsByTick.Min());
    }

    /// <summary>
    /// Verifies that an eliminated slot stops deciding while the match continues.
    /// </summary>
    [Fact]
    public void EliminatedSlotStopsDeciding()
    {
        LockstepGameState state = AiTestScenario.CreateState(3);
        AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 2, 4, 4, 1);
        AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 3, 12, 12, 2);
        state.ApplyTick(1, []);
        var eliminated = new RecordingPlayerAi(1, new AiSkillProfile(MultiplayerAiSkill.Normal, 1, 8));
        var surviving = new RecordingPlayerAi(2, new AiSkillProfile(MultiplayerAiSkill.Normal, 1, 8));
        var director = new AiDirector([eliminated, surviving]);

        Assert.True(state.Match.IsEliminated(1));
        Assert.False(state.Match.IsComplete);

        director.Advance(state, 2, _ => true);

        Assert.Equal(0, eliminated.ThinkCount);
        Assert.Equal(1, surviving.ThinkCount);
    }

    /// <summary>
    /// Verifies that a decided match stops every computer player.
    /// </summary>
    [Fact]
    public void CompletedMatchStopsEveryDecision()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 2, 4, 4, 1);
        state.ApplyTick(1, []);
        var player = new RecordingPlayerAi(2, new AiSkillProfile(MultiplayerAiSkill.Normal, 1, 8));
        var director = new AiDirector([player]);

        Assert.True(state.Match.IsComplete);

        director.Advance(state, 2, _ => true);

        Assert.Equal(0, player.ThinkCount);
    }

    /// <summary>
    /// Verifies that the situation handed to a computer player is its own.
    /// </summary>
    [Fact]
    public void DecisionReceivesTheOwnSituation()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Vehicle own = AiTestScenario.AddVehicle(
            state.Map,
            AiTestScenario.MobileHeadquartersDefinitionId,
            1,
            6,
            6,
            1);
        AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 2, 12, 12, 2);
        var player = new RecordingPlayerAi(1, new AiSkillProfile(MultiplayerAiSkill.Normal, 1, 8));
        var director = new AiDirector([player]);

        director.Advance(state, 1, _ => true);

        AiWorldView world = Assert.IsType<AiWorldView>(player.LastWorld);
        Assert.Equal(1, world.PlayerId);
        Assert.Equal(own.Id, Assert.Single(world.OwnUnitObservations).Id);
        Assert.Single(world.VisibleEnemyUnitObservations);
    }

    /// <summary>
    /// Verifies that the commands of a resumed match continue after the sequences the saved state applied.
    /// </summary>
    /// <remarks>
    /// Production orders and construction sites take their identifiers from the sequence. A new director that started
    /// again at one repeated the identifiers of the first orders, and their products collided with living units.
    /// </remarks>
    [Fact]
    public void ResumedDirectorContinuesTheCommandSequences()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Vehicle unit = AiTestScenario.AddVehicle(
            state.Map,
            AiTestScenario.MobileHeadquartersDefinitionId,
            1,
            6,
            6,
            1);
        var profile = new AiSkillProfile(MultiplayerAiSkill.Normal, 1, 8);
        AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 2, 12, 12, 2);
        void Move(AiWorldView world, AiCommandIssuer commands) =>
            commands.Move(unit.Id, AiTestScenario.CellPosition(7, 6));
        var director = new AiDirector([new RecordingPlayerAi(1, profile, Move)]);
        var first = new List<GameCommand>();
        director.Prepare(state);
        director.Advance(state, 1, command =>
        {
            first.Add(command);
            return true;
        });
        state.ApplyTick(1, first);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state));
        var resumed = new AiDirector([new RecordingPlayerAi(1, profile, Move)]);
        var later = new List<GameCommand>();
        resumed.Prepare(restored);
        resumed.Advance(restored, 2, command =>
        {
            later.Add(command);
            return true;
        });

        uint saved = Assert.Single(first).Sequence;
        Assert.Equal(saved, restored.Match.Players[1].LastCommandSequence);
        Assert.Equal(saved + 1, Assert.Single(later).Sequence);
    }

    /// <summary>Verifies that retained live services stop working after their decision returns.</summary>
    [Fact]
    public void LiveDecisionServicesExpireAfterThink()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Vehicle unit = AiTestScenario.AddVehicle(
            state.Map,
            AiTestScenario.MobileHeadquartersDefinitionId,
            1,
            6,
            6,
            1);
        AiCommandIssuer? retainedCommands = null;
        var player = new RecordingPlayerAi(
            1,
            new AiSkillProfile(MultiplayerAiSkill.Normal, 1, 8),
            (_, commands) => retainedCommands = commands);
        var director = new AiDirector([player]);

        director.Advance(state, 1, _ => true);

        AiWorldView retainedWorld = Assert.IsType<AiWorldView>(player.LastWorld);
        Assert.Throws<InvalidOperationException>(() => retainedWorld.Spatial.IsTerrainPassable(
            AiTestScenario.MobileHeadquartersDefinitionId,
            new Microsoft.Xna.Framework.Point(6, 6)));
        Assert.Throws<InvalidOperationException>(() => retainedCommands!.Move(
            unit.Id,
            AiTestScenario.CellPosition(7, 6)));
    }

    /// <summary>
    /// Verifies that preparation hands every player its own situation once, without a decision,
    /// and that the prepared view expires afterwards.
    /// </summary>
    [Fact]
    public void PreparationReachesEveryPlayerOnceWithoutDeciding()
    {
        LockstepGameState state = AiTestScenario.CreateState(3);
        var first = new RecordingPlayerAi(1, new AiSkillProfile(MultiplayerAiSkill.Normal, 1, 8));
        var second = new RecordingPlayerAi(2, new AiSkillProfile(MultiplayerAiSkill.Normal, 1, 8));
        var director = new AiDirector([second, first]);

        director.Prepare(state);

        foreach (RecordingPlayerAi player in new[] { first, second })
        {
            Assert.Equal(1, player.PrepareCount);
            Assert.Equal(0, player.ThinkCount);
            AiWorldView world = Assert.IsType<AiWorldView>(player.PreparedWorld);
            Assert.Equal(player.PlayerId, world.PlayerId);
            Assert.Throws<InvalidOperationException>(() => world.Spatial.IsTerrainPassable(
                AiTestScenario.MobileHeadquartersDefinitionId,
                new Microsoft.Xna.Framework.Point(6, 6)));
        }
    }

    /// <summary>
    /// Verifies that a failed preparation is reported at the current tick, does not stop another
    /// player's preparation, and counts toward disabling like a failed decision.
    /// </summary>
    [Fact]
    public void PreparationFailureIsReportedAndCounted()
    {
        LockstepGameState state = AiTestScenario.CreateState(3);
        var faulty = new ThrowingPlayerAi(1);
        var healthy = new RecordingPlayerAi(2, new AiSkillProfile(MultiplayerAiSkill.Normal, 1, 8));
        var failures = new List<PlayerAiFailure>();
        var director = new AiDirector([faulty, healthy], failures.Add);

        director.Prepare(state);

        PlayerAiFailure failure = Assert.Single(failures);
        Assert.Equal(1, failure.PlayerId);
        Assert.Equal(state.CurrentTick, failure.Tick);
        Assert.Equal(1, healthy.PrepareCount);

        for (int tick = 1; tick <= AiDirector.MaximumConsecutiveFailures; tick++)
        {
            director.Advance(state, tick, _ => true);
        }

        Assert.Equal(AiDirector.MaximumConsecutiveFailures - 1, faulty.ThinkCount);
        Assert.Contains(1, director.DisabledPlayerIds);
    }

    /// <summary>
    /// Verifies that two computer players cannot share one slot.
    /// </summary>
    [Fact]
    public void SlotsMustBeDistinct()
    {
        AiSkillProfile profile = AiSkillProfile.FromSkill(MultiplayerAiSkill.Normal);

        Assert.Throws<ArgumentException>(() => new AiDirector(
            [new RecordingPlayerAi(1, profile), new RecordingPlayerAi(1, profile)]));
    }

    /// <summary>
    /// Verifies that a null computer player is rejected with the documented argument error.
    /// </summary>
    [Fact]
    public void PlayersMustNotContainNull()
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => new AiDirector([null!]));

        Assert.Equal("players", exception.ParamName);
    }

    /// <summary>
    /// Verifies that one faulty implementation cannot prevent another player from deciding.
    /// </summary>
    [Fact]
    public void RecoverablePlayerFailureIsReportedAndContained()
    {
        LockstepGameState state = AiTestScenario.CreateState(3);
        var faulty = new ThrowingPlayerAi(1);
        var healthy = new RecordingPlayerAi(
            2,
            new AiSkillProfile(MultiplayerAiSkill.Normal, 1, 8));
        var failures = new List<PlayerAiFailure>();
        var director = new AiDirector([faulty, healthy], failures.Add);

        director.Advance(state, 1, _ => true);

        PlayerAiFailure failure = Assert.Single(failures);
        Assert.Equal(1, failure.PlayerId);
        Assert.Equal(1, failure.Tick);
        Assert.IsType<InvalidOperationException>(failure.Exception);
        Assert.Equal(1, failure.ConsecutiveFailureCount);
        Assert.False(failure.IsDisabled);
        Assert.Equal(1, healthy.ThinkCount);
    }

    /// <summary>Verifies that an implementation which keeps failing is no longer invoked.</summary>
    [Fact]
    public void RepeatedPlayerFailureDisablesOnlyThatPlayer()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        var faulty = new ThrowingPlayerAi(1);
        var failures = new List<PlayerAiFailure>();
        var director = new AiDirector([faulty], failures.Add);

        for (int tick = 1; tick <= AiDirector.MaximumConsecutiveFailures + 2; tick++)
        {
            director.Advance(state, tick, _ => true);
        }

        Assert.Equal(AiDirector.MaximumConsecutiveFailures, faulty.ThinkCount);
        Assert.Equal(AiDirector.MaximumConsecutiveFailures, failures.Count);
        Assert.True(failures[^1].IsDisabled);
        Assert.Contains(1, director.DisabledPlayerIds);
    }

    /// <summary>A deterministic test player which fails every preparation and decision.</summary>
    private sealed class ThrowingPlayerAi : IPlayerAi
    {
        /// <inheritdoc/>
        public int PlayerId
        {
            get;
        }

        /// <inheritdoc/>
        public AiSkillProfile Profile { get; } = new(MultiplayerAiSkill.Normal, 1, 8);

        /// <summary>Gets how often the director invoked this player.</summary>
        internal int ThinkCount
        {
            get; private set;
        }

        /// <summary>Creates the failing player for one slot.</summary>
        internal ThrowingPlayerAi(int playerId) => PlayerId = playerId;

        /// <inheritdoc/>
        public void Prepare(AiWorldView world) =>
            throw new InvalidOperationException("Expected test failure.");

        /// <inheritdoc/>
        public void Think(AiWorldView world, AiCommandIssuer commands)
        {
            ThinkCount++;
            throw new InvalidOperationException("Expected test failure.");
        }
    }
}
