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
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the read-only diagnostic hooks: match observers, simulation events, and AI diagnostics.
/// </summary>
public sealed class MatchDiagnosticsTests
{
    /// <summary>The Remnants technician, which cannot fire back.</summary>
    private const int UnarmedTechnicianDefinitionId = 21;

    /// <summary>Verifies that an observer sees the prepared match once and every applied tick.</summary>
    [Fact]
    public void ObserverSeesTheStartAndEveryTick()
    {
        var observer = new CollectingObserver();
        HeadlessMatch match = HeadlessMatch.Create(CreateSetup(seed: 11), observer);

        for (int tick = 0; tick < 25; tick++)
        {
            match.AdvanceTick();
        }

        Assert.Equal(1, observer.StartCount);
        Assert.Equal(Enumerable.Range(1, 25), observer.AppliedTicks);
        Assert.Equal(2, match.StartPositions.Count);
    }

    /// <summary>Verifies that observing a match, its events, and its AI cannot change the outcome.</summary>
    [Fact]
    public void ObservedMatchReachesTheSameStateHash()
    {
        HeadlessMatch observed = HeadlessMatch.Create(CreateSetup(seed: 12), new CollectingObserver());
        HeadlessMatch unobserved = HeadlessMatch.Create(CreateSetup(seed: 12));

        for (int tick = 0; tick < 300; tick++)
        {
            observed.AdvanceTick();
            unobserved.AdvanceTick();
        }

        Assert.Equal(GameStateHasher.Compute(unobserved.State), GameStateHasher.Compute(observed.State));
    }

    /// <summary>Verifies that the sink learns which commands of a tick were valid.</summary>
    [Fact]
    public void SinkReceivesAcceptedAndRejectedCommands()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Infantry own = AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 1, 4, 4, 1);
        Infantry enemy = AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 2, 20, 20, 2);
        var sink = new CollectingObserver();
        state.EventSink = sink;

        state.ApplyTick(1,
        [
            new GameCommand(1, 1, own.Id, AiTestScenario.CellPosition(8, 4)),
            new GameCommand(1, 2, enemy.Id, AiTestScenario.CellPosition(8, 8)),
        ]);

        Assert.Equal([(1, own.Id, true), (1, enemy.Id, false)],
            sink.Commands.Select(command => (command.Tick, command.Command.UnitId, command.Accepted)));
    }

    /// <summary>Verifies that the sink receives every hit and the killer of a destroyed unit.</summary>
    [Fact]
    public void SinkReceivesDamageAndTheKiller()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Infantry attacker = AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 1, 5, 5, 1);
        Infantry victim = AiTestScenario.AddInfantry(state.Map, UnarmedTechnicianDefinitionId, 2, 7, 5, 2);
        attacker.AssignAction(UnitActionKind.Attack, victim.Id, victim.Position);
        var sink = new CollectingObserver();
        state.EventSink = sink;

        for (int tick = 1; tick <= 2000 && !victim.IsDestroyed; tick++)
        {
            state.ApplyTick(tick, []);
        }

        Assert.True(victim.IsDestroyed);
        (int Tick, Guid TargetId, int Amount, int? OwnerId, Guid? AttackerId)[] hits =
            [.. sink.Damage.Where(hit => hit.TargetId == victim.Id)];
        Assert.NotEmpty(hits);
        Assert.All(hits, hit => Assert.Equal(attacker.Id, hit.AttackerId));
        Assert.Equal(victim.MaximumHitPoints, hits.Sum(hit => hit.Amount));
        (int _, Guid victimId, int? killerOwnerId, Guid? killerId) = Assert.Single(sink.Destroyed);
        Assert.Equal((victim.Id, 1, attacker.Id), (victimId, killerOwnerId, killerId));
    }

    /// <summary>Verifies that the director forwards explained decisions and measures every call.</summary>
    [Fact]
    public void DirectorReportsDecisionsAndThinkMeasurements()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Infantry own = AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 1, 4, 4, 1);
        Infantry enemy = AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 2, 20, 20, 2);
        var player = new RecordingPlayerAi(1, new AiSkillProfile(MultiplayerAiSkill.Normal, 20, 8),
            (world, commands) =>
            {
                world.Decisions.Record("Test", "Move", "a test reason", own.Id,
                    values: new Dictionary<string, object?> { ["answer"] = 42 });
                commands.Move(own.Id, AiTestScenario.CellPosition(8, 4));
                commands.Move(enemy.Id, AiTestScenario.CellPosition(8, 8));
            });
        var sink = new CollectingObserver();
        var director = new AiDirector([player], diagnostics: sink);

        director.Prepare(state);
        director.Advance(state, 1, _ => true);

        AiDecisionRecord decision = Assert.Single(sink.Decisions);
        Assert.Equal((1, 1, "Test", "Move", own.Id), (decision.Tick, decision.PlayerId, decision.Source,
            decision.Decision, decision.SubjectId));
        Assert.Equal(42, decision.Values["answer"]);
        Assert.Equal([AiThinkPhase.Prepare, AiThinkPhase.Think], sink.Thinks.Select(think => think.Phase));
        AiThinkRecord think = sink.Thinks[1];
        Assert.Equal((1, 1, 1, 7, false), (think.AcceptedCommands, think.RejectedCommands, think.Tick,
            think.RemainingBudget, think.Failed));
    }

    /// <summary>Verifies that a decision without a diagnostics sink gets a disabled log.</summary>
    [Fact]
    public void DecisionLogIsDisabledWithoutSink()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        bool? isEnabled = null;
        var player = new RecordingPlayerAi(1, new AiSkillProfile(MultiplayerAiSkill.Normal, 20, 8),
            (world, _) => isEnabled = world.Decisions.IsEnabled);

        new AiDirector([player]).Advance(state, 1, _ => true);

        Assert.False(isEnabled);
    }

    /// <summary>Creates a two-player match whose players deploy their headquarters.</summary>
    /// <param name="seed">The match seed.</param>
    /// <returns>The setup.</returns>
    private static HeadlessMatchSetup CreateSetup(int seed)
    {
        var level = new GameLevel(new GameMap(64, 64));
        level.AddStartPosition(new StartPosition { PosX = 320, PosY = 320 });
        level.AddStartPosition(new StartPosition { PosX = 1600, PosY = 1600 });
        return new HeadlessMatchSetup(
            level,
            [
                new HeadlessPlayerSetup(1, GameSpriteFaction.Remnants, teamId: 1,
                    aiSelection: new PlayerAiSelection(HeadquartersTestAiFactory.FactoryId)),
                new HeadlessPlayerSetup(2, GameSpriteFaction.Ashborn, teamId: 2,
                    aiSelection: new PlayerAiSelection(HeadquartersTestAiFactory.FactoryId)),
            ])
        {
            RandomSeed = seed,
        };
    }

    /// <summary>Collects everything the diagnostic hooks report.</summary>
    private sealed class CollectingObserver : IMatchObserver, ISimulationEventSink, IAiDiagnosticsSink
    {
        /// <summary>Gets how often the match reported its start.</summary>
        internal int StartCount
        {
            get; private set;
        }

        /// <summary>Gets every applied tick.</summary>
        internal List<int> AppliedTicks { get; } = [];

        /// <summary>Gets every reported command.</summary>
        internal List<(int Tick, GameCommand Command, bool Accepted)> Commands { get; } = [];

        /// <summary>Gets every reported hit.</summary>
        internal List<(int Tick, Guid TargetId, int Amount, int? OwnerId, Guid? AttackerId)> Damage { get; } = [];

        /// <summary>Gets every reported death.</summary>
        internal List<(int Tick, Guid VictimId, int? KillerOwnerId, Guid? KillerId)> Destroyed { get; } = [];

        /// <summary>Gets every explained decision.</summary>
        internal List<AiDecisionRecord> Decisions { get; } = [];

        /// <summary>Gets every measured AI call.</summary>
        internal List<AiThinkRecord> Thinks { get; } = [];

        /// <inheritdoc />
        ISimulationEventSink? IMatchObserver.SimulationEvents => this;

        /// <inheritdoc />
        IAiDiagnosticsSink? IMatchObserver.AiDiagnostics => this;

        /// <inheritdoc />
        public void OnStarted(HeadlessMatch match) => StartCount++;

        /// <inheritdoc />
        public void OnTickApplied(HeadlessMatch match, IReadOnlyList<GameCommand> commands) =>
            AppliedTicks.Add(match.CurrentTick);

        /// <inheritdoc />
        public void OnCommandApplied(int tick, GameCommand command, bool accepted) =>
            Commands.Add((tick, command, accepted));

        /// <inheritdoc />
        public void OnDamage(int tick, DamageableEntity target, int amount, int? attackerOwnerId,
            DamageableEntity? attacker) =>
            Damage.Add((tick, target.Id, amount, attackerOwnerId, attacker?.Id));

        /// <inheritdoc />
        public void OnDestroyed(int tick, DamageableEntity victim, EntityDeathCause cause, int? killerOwnerId,
            DamageableEntity? killer) =>
            Destroyed.Add((tick, victim.Id, killerOwnerId, killer?.Id));

        /// <inheritdoc />
        public void OnDecision(AiDecisionRecord record) => Decisions.Add(record);

        /// <inheritdoc />
        public void OnThink(AiThinkRecord record) => Thinks.Add(record);
    }
}
