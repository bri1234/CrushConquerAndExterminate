/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.Combat;
using GameAi.AiBotArgon.Managers.Maintenance;
using GameAi.AiBotArgon.Managers.Strategy;
using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Collects Argon's explained decisions in a headless match.</summary>
internal sealed class DecisionCollector : IMatchObserver, IAiDiagnosticsSink
{
    /// <summary>Gets every explained decision of Argon.</summary>
    internal List<AiDecisionRecord> Decisions { get; } = [];

    /// <inheritdoc />
    IAiDiagnosticsSink? IMatchObserver.AiDiagnostics => this;

    /// <summary>Gets the strategy's decisions of one kind, in order.</summary>
    /// <param name="decision">The name of the decision.</param>
    /// <returns>The decisions.</returns>
    internal IEnumerable<AiDecisionRecord> Strategy(string decision) => Of(nameof(StrategyManager), decision);

    /// <summary>Gets the combat manager's decisions of one kind, in order.</summary>
    /// <param name="decision">The name of the decision.</param>
    /// <returns>The decisions.</returns>
    internal IEnumerable<AiDecisionRecord> Combat(string decision) => Of(nameof(CombatManager), decision);

    /// <summary>Gets the maintenance manager's decisions of one kind, in order.</summary>
    /// <param name="decision">The name of the decision.</param>
    /// <returns>The decisions.</returns>
    internal IEnumerable<AiDecisionRecord> Maintenance(string decision) => Of(nameof(MaintenanceManager), decision);

    /// <inheritdoc />
    public void OnStarted(HeadlessMatch match)
    {
    }

    /// <inheritdoc />
    public void OnTickApplied(HeadlessMatch match, IReadOnlyList<GameCommand> commands)
    {
    }

    /// <inheritdoc />
    public void OnDecision(AiDecisionRecord record)
    {
        if (record.PlayerId == ArgonPlayerId)
        {
            Decisions.Add(record);
        }
    }

    /// <inheritdoc />
    public void OnThink(AiThinkRecord record)
    {
    }

    /// <summary>Gets the decisions of one manager and kind, in order.</summary>
    internal IEnumerable<AiDecisionRecord> Of(string source, string decision) =>
        Decisions.Where(record => record.Source == source && record.Decision == decision);
}
