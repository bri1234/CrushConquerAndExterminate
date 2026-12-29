/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Collects actual tick commands and explained decisions without changing the simulation.</summary>
internal sealed class OpeningObserver : IMatchObserver, IAiDiagnosticsSink
{
    /// <summary>Gets all commands submitted by the opening.</summary>
    internal List<GameCommand> Commands { get; } = [];

    /// <summary>Gets the explained preparation and opening decisions.</summary>
    internal List<AiDecisionRecord> Decisions { get; } = [];

    /// <inheritdoc/>
    public IAiDiagnosticsSink? AiDiagnostics => this;

    /// <inheritdoc/>
    public void OnStarted(HeadlessMatch match)
    {
    }

    /// <inheritdoc/>
    public void OnTickApplied(HeadlessMatch match, IReadOnlyList<GameCommand> commands) => Commands.AddRange(commands);

    /// <inheritdoc/>
    public void OnDecision(AiDecisionRecord record) => Decisions.Add(record);

    /// <inheritdoc/>
    public void OnThink(AiThinkRecord record)
    {
    }
}
