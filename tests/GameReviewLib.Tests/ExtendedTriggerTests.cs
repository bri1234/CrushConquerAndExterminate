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
using GameCoreLib.Multiplayer.Lobby;
using GameRecordingLib.Records;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameReviewLib.Tests;

/// <summary>Verifies the extended checks Scouting, Trickling and Trades on small synthetic recordings.</summary>
public sealed class ExtendedTriggerTests : IDisposable
{
    /// <summary>The start of the enemy player 2 in the fixture.</summary>
    private static readonly Point EnemyStart = new(55, 55);

    private readonly RecordingFixture _fixture = new();

    /// <summary>Removes the synthetic recording.</summary>
    public void Dispose() => _fixture.Dispose();

    /// <summary>
    /// Verifies that an enemy start unknown after 3 min fires, as a major finding when it stays unknown beyond 6 min,
    /// and that a start found in time does not.
    /// </summary>
    /// <param name="knownTick">The tick from which the start is known, or -1 for never.</param>
    /// <param name="expected">The expected severity, or null for no finding.</param>
    [Theory]
    [InlineData(2000, null)]
    [InlineData(4000, TriggerSeverity.Minor)]
    [InlineData(-1, TriggerSeverity.Major)]
    public void ScoutingFiresForAStartUnknownAfterThreeMinutes(int knownTick, TriggerSeverity? expected)
    {
        _fixture.FogOfWarMode = MultiplayerFogOfWarMode.LineOfSight;
        _fixture.LastTick = 9000;
        _fixture.AddEmptySamples();
        foreach (int tick in _fixture.Samples.Keys)
        {
            bool isKnown = knownTick >= 0 && tick >= knownTick;
            _fixture.AiStates[tick] = [EnemyStartEntry(isKnown ? "Occupied" : "Unknown", isKnown ? tick : null)];
        }

        TriggerFinding[] findings = Findings("Scouting");

        Assert.Equal(expected, findings.SingleOrDefault()?.Severity);
    }

    /// <summary>Verifies that an attack approved on a start last seen more than 2 min before fires.</summary>
    /// <param name="approvalTick">The tick of the approval; the start was last seen at tick 1000.</param>
    /// <param name="fires">Whether the trigger is expected to fire.</param>
    [Theory]
    [InlineData(5000, true)]
    [InlineData(2000, false)]
    public void ScoutingFiresForAnAttackOnStaleInformation(int approvalTick, bool fires)
    {
        _fixture.FogOfWarMode = MultiplayerFogOfWarMode.LineOfSight;
        _fixture.LastTick = 6000;
        _fixture.AddEmptySamples();
        foreach (int tick in _fixture.Samples.Keys)
        {
            _fixture.AiStates[tick] = [EnemyStartEntry("Occupied", 1000)];
        }

        _fixture.AiLines.Add(new AiDecisionLine(approvalTick, 1, "StrategyManager", "ApproveAttack", "superior",
            null, null, new Dictionary<string, object?> { ["target"] = EnemyStart + new Point(3, 0) }));

        Assert.Equal(fires, Findings("Scouting").Any());
    }

    /// <summary>Verifies that the check does not run without fog of war.</summary>
    [Fact]
    public void ScoutingIsNotAssessedWithoutFog()
    {
        _fixture.AddEmptySamples();

        CheckResult result = Evaluate().Players.Single().Checks.Single(check => check.Check == "Scouting");

        Assert.False(result.Assessed);
    }

    /// <summary>
    /// Verifies that members reaching a stronger force spread over more than 10 s fire, as a major finding when most of
    /// them are destroyed, and that a close arrival does not.
    /// </summary>
    /// <param name="lastArrival">The first damage tick of the last member; the fight starts at tick 1000.</param>
    /// <param name="destroyedMembers">How many members are destroyed during the fight.</param>
    /// <param name="expected">The expected severity, or null for no finding.</param>
    [Theory]
    [InlineData(1150, 0, null)]
    [InlineData(1400, 0, TriggerSeverity.Minor)]
    [InlineData(1400, 2, TriggerSeverity.Major)]
    public void TricklingFiresForASpreadArrivalAtAStrongerForce(int lastArrival, int destroyedMembers,
        TriggerSeverity? expected)
    {
        Guid[] members = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        Guid enemy = Guid.NewGuid();
        _fixture.AddEmptySamples();
        _fixture.AiLines.Add(SquadState(1000, "Advancing", "Fighting", members, ownPower: 3000, enemyPower: 5000));
        int[] arrivals = [1010, 1100, lastArrival];
        for (int index = 0; index < members.Length; index++)
        {
            _fixture.Events.Add(new DamageEvent(arrivals[index] + 5, arrivals[index], members[index], 1,
                RecordingFixture.DirtBikeId, enemy, 2, RecordingFixture.DirtBikeId, 20, 1));
        }

        for (int index = 0; index < destroyedMembers; index++)
        {
            _fixture.Events.Add(Destroyed(1600, members[index], 1, enemy));
        }

        Assert.Equal(expected, Findings("Trickling").SingleOrDefault()?.Severity);
    }

    /// <summary>
    /// Verifies that a sortie losing more than 1.5 times the value it destroys fires, and that a fair trade does not.
    /// </summary>
    /// <param name="enemyDefinitionId">The definition of the enemy entity the squad destroys.</param>
    /// <param name="expected">The expected severity, or null for no finding.</param>
    [Theory]
    [InlineData(RecordingFixture.DirtBikeId, TriggerSeverity.Major)]
    [InlineData(RecordingFixture.MachineShopId, null)]
    public void TradesComparesTheValueLostAndDestroyed(int enemyDefinitionId, TriggerSeverity? expected)
    {
        Guid[] members = [Guid.NewGuid(), Guid.NewGuid()];
        _fixture.AddEmptySamples();
        foreach (Guid member in members)
        {
            _fixture.Events.Add(new EntityCreatedEvent(100, member, "Vehicle", 1, RecordingFixture.DirtBikeId, null,
                new Point(6, 6)));
        }

        _fixture.AiLines.Add(SquadState(1000, "Gathering", "Advancing", members, ownPower: 3000, enemyPower: 0));
        _fixture.Events.Add(Destroyed(1400, Guid.NewGuid(), 2, members[0], enemyDefinitionId,
            enemyDefinitionId == RecordingFixture.MachineShopId ? "Building" : "Vehicle"));
        _fixture.Events.Add(Destroyed(1500, members[0], 1, Guid.NewGuid()));
        _fixture.Events.Add(Destroyed(1500, members[1], 1, Guid.NewGuid()));
        _fixture.AiLines.Add(SquadState(1800, "Returning", "Gathering", [], ownPower: 0, enemyPower: 0));

        Assert.Equal(expected, Findings("Trades").SingleOrDefault()?.Severity);
    }

    /// <summary>Creates the published status of the enemy start.</summary>
    private static AiStateEntry EnemyStartEntry(string status, int? lastSeenTick) =>
        new("WorldModel", "EnemyStart", new Dictionary<string, object?>
        {
            ["playerId"] = 2,
            ["tile"] = EnemyStart,
            ["status"] = status,
            ["lastSeenTick"] = lastSeenTick,
        });

    /// <summary>Creates a squad state change of player 1.</summary>
    private static AiDecisionLine SquadState(int tick, string from, string to, Guid[] members, int ownPower,
        int enemyPower) =>
        new(tick, 1, "CombatManager", "SquadState", "changed", null, null, new Dictionary<string, object?>
        {
            ["from"] = from,
            ["to"] = to,
            ["members"] = members.Length,
            ["memberIds"] = members,
            ["ownPower"] = ownPower,
            ["enemyPower"] = enemyPower,
        });

    /// <summary>Creates the destruction of an entity by a killer.</summary>
    private static DestroyedEvent Destroyed(int tick, Guid id, int owner, Guid killer,
        int definitionId = RecordingFixture.DirtBikeId, string kind = "Vehicle") =>
        new(tick, id, kind, owner, definitionId, null, new Point(30, 30), EntityDeathCause.Normal, killer, 3 - owner,
            RecordingFixture.DirtBikeId);

    /// <summary>Evaluates the fixture.</summary>
    private ReviewReport Evaluate() => TriggerEvaluator.Evaluate(_fixture.Load(), ReviewThresholds.Default);

    /// <summary>Evaluates the fixture and returns the findings of one check.</summary>
    private TriggerFinding[] Findings(string check) =>
        Evaluate().Players.Single().Findings.Where(finding => finding.Check == check).ToArray();
}
