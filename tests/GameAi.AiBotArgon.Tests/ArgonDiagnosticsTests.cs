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
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer;
using Xunit;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies that Argon explains its decisions and describes its state without changing play.</summary>
public sealed class ArgonDiagnosticsTests
{
    /// <summary>The ticks that cover the deployment and the first camp buildings.</summary>
    private const int Ticks = 3000;

    /// <summary>Verifies that the opening, production, and base decisions are explained.</summary>
    [Fact]
    public void ArgonExplainsItsOpeningDecisions()
    {
        var collector = new DecisionCollector();
        HeadlessMatch match = ArgonTestMatch.Create(observer: collector);
        Advance(match);

        Assert.Contains(collector.Decisions, decision => decision is
            { Source: "OpeningManager", Decision: "SelectSite", Reason: "best rated site" });
        Assert.Contains(collector.Decisions, decision => decision is
            { Source: "OpeningManager", Decision: "RequestBuildGoal" });
        Assert.Contains(collector.Decisions, decision => decision is
            { Source: "BaseManager", Decision: "SelectBuildingSite" });
        Assert.Contains(collector.Decisions, decision => decision is
            { Source: "ProductionManager", Decision: "ExecuteRequest" });
        Assert.All(collector.Decisions, decision => Assert.Equal(ArgonTestMatch.ArgonPlayerId, decision.PlayerId));
        Assert.Contains(collector.Thinks, think => think.Phase == AiThinkPhase.Think && think.AcceptedCommands > 0);
    }

    /// <summary>Verifies that every manager with state publishes it.</summary>
    [Fact]
    public void ArgonDescribesTheStateOfItsManagers()
    {
        HeadlessMatch match = ArgonTestMatch.Create();
        Advance(match);

        IReadOnlyList<AiStateEntry> state = ArgonTestMatch.Player(match).DescribeState();

        Assert.Contains(state, entry => entry is { Source: "StrategyManager", Name: "Strategy" });
        Assert.Contains(state, entry => entry is { Source: "OpeningManager", Name: "Opening" } &&
            entry.Values["deploymentComplete"] is true);
        Assert.Contains(state, entry => entry is { Source: "SupplyManager", Name: "Supply" });
        Assert.Contains(state, entry => entry is { Source: "CampDefenseManager", Name: "CampDefense" });
    }

    /// <summary>
    /// Verifies that a recorded match publishes the time of the world model and of every manager, and that an
    /// unrecorded one measures nothing.
    /// </summary>
    [Fact]
    public void RecordedMatchPublishesTheDecisionTimes()
    {
        HeadlessMatch observed = ArgonTestMatch.Create(observer: new DecisionCollector());
        HeadlessMatch plain = ArgonTestMatch.Create();
        Advance(observed);
        Advance(plain);

        AiStateEntry timing = Assert.Single(ArgonTestMatch.Player(observed).DescribeState(),
            entry => entry is { Source: "GameCommander", Name: "Timing" });
        Assert.True((int)timing.Values["decisions"]! > 0);
        var totals = Assert.IsType<Dictionary<string, long>>(timing.Values["totalMicroseconds"]);
        Assert.Equal(["WorldModel", "StrategyManager", "OpeningManager", "SupplyManager", "ProductionManager",
            "BaseManager", "MaintenanceManager", "ScoutManager", "CampDefenseManager", "CombatManager"], totals.Keys);
        Assert.DoesNotContain(ArgonTestMatch.Player(plain).DescribeState(),
            entry => entry.Source == "GameCommander");
    }

    /// <summary>Verifies that collecting Argon's diagnostics leaves the match unchanged.</summary>
    [Fact]
    public void DiagnosticsDoNotChangeArgonsPlay()
    {
        HeadlessMatch observed = ArgonTestMatch.Create(observer: new DecisionCollector());
        HeadlessMatch plain = ArgonTestMatch.Create();
        Advance(observed);
        Advance(plain);

        Assert.Equal(GameStateHasher.Compute(plain.State), GameStateHasher.Compute(observed.State));
    }

    /// <summary>Advances a match by the test duration.</summary>
    /// <param name="match">The match to advance.</param>
    private static void Advance(HeadlessMatch match)
    {
        for (int tick = 0; tick < Ticks && !match.IsComplete; tick++)
        {
            match.AdvanceTick();
        }

        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Collects the AI diagnostics of a match.</summary>
    private sealed class DecisionCollector : IMatchObserver, IAiDiagnosticsSink
    {
        /// <summary>Gets every explained decision.</summary>
        internal List<AiDecisionRecord> Decisions { get; } = [];

        /// <summary>Gets every measured AI call.</summary>
        internal List<AiThinkRecord> Thinks { get; } = [];

        /// <inheritdoc />
        IAiDiagnosticsSink? IMatchObserver.AiDiagnostics => this;

        /// <inheritdoc />
        public void OnStarted(HeadlessMatch match)
        {
        }

        /// <inheritdoc />
        public void OnTickApplied(HeadlessMatch match, IReadOnlyList<GameCommand> commands)
        {
        }

        /// <inheritdoc />
        public void OnDecision(AiDecisionRecord record) => Decisions.Add(record);

        /// <inheritdoc />
        public void OnThink(AiThinkRecord record) => Thinks.Add(record);
    }
}
