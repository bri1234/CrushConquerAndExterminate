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

using System.Net;
using System.Net.Sockets;
using GameApp.Networking;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies that a host session actually drives its computer-controlled lobby slots.
/// </summary>
public sealed class MultiplayerAiSessionTests
{
    /// <summary>
    /// The match time after which a computer player in the source-free fixture has deployed its headquarters.
    /// </summary>
    /// <remarks>
    /// Argon holds its headquarters back for at most 600 ticks (30 s) while its mobile extractor stands next to the
    /// site, so that a passing extractor does not end up in a gap of the footprint. Without a source the extractor
    /// never leaves; the headquarters stood after 31 s, and the remaining time is a margin.
    /// </remarks>
    private const int HeadquartersDeploymentSeconds = 45;

    /// <summary>Initializes economy factors from the selected bot while keeping the human slot at normal values.</summary>
    [Theory]
    [MemberData(nameof(AiSkillIntegrationTests.ProductionCases), MemberType = typeof(AiSkillIntegrationTests))]
    public void MatchUsesSelectedFactoryProductionFactors(string factoryId, MultiplayerAiSkill skill,
        int costPercent, int timePercent)
    {
        using MultiplayerSession host = MultiplayerSession.StartHost(
            ReserveUdpPort(), "Debug Player", ["MLTI_01"]);
        host.CycleLobbyValue(2, MultiplayerLobbyField.Control, 1);
        host.SetAiSelection(2, new PlayerAiSelection(factoryId));
        for (int step = 0; host.MatchOptions.AiSkill != skill && step < 5; step++)
        {
            host.ChangeMatchOption(MultiplayerMatchOption.AiSkill, 1);
        }
        Assert.Equal(skill, host.MatchOptions.AiSkill);
        host.StartGame();

        Assert.Equal(costPercent, host.State!.Production.Players[2].ProductionCostPercent);
        Assert.Equal(timePercent, host.State.Production.Players[2].ProductionTimePercent);
        Assert.Equal(100, host.State.Production.Players[host.LocalPlayerId].ProductionCostPercent);
        Assert.Equal(100, host.State.Production.Players[host.LocalPlayerId].ProductionTimePercent);
    }

    /// <summary>Reports an unavailable factory with the affected slot and identifier.</summary>
    [Fact]
    public void MissingSelectedFactoryFailsClearly()
    {
        using MultiplayerSession host = MultiplayerSession.StartHost(
            ReserveUdpPort(),
            "Debug Player",
            ["MLTI_01"]);
        host.CycleLobbyValue(2, MultiplayerLobbyField.Control, 1);
        host.SetAiSelection(2, new PlayerAiSelection("missing-test-ai", "preset"));

        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(
            () => host.StartGame());

        Assert.Contains("slot 2", failure.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("missing-test-ai", failure.Message, StringComparison.Ordinal);
        Assert.Contains("not registered", failure.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Reports a configuration the selected factory rejects with its slot.</summary>
    [Fact]
    public void UnknownSelectedConfigurationFailsClearly()
    {
        using MultiplayerSession host = MultiplayerSession.StartHost(
            ReserveUdpPort(),
            "Debug Player",
            ["MLTI_01"]);
        host.CycleLobbyValue(2, MultiplayerLobbyField.Control, 1);
        host.SetAiSelection(
            2,
            new PlayerAiSelection(PresetPlayerAiFactory.FactoryId, "removed-preset"));
        host.StartGame();

        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(
            () => host.AttachGameplayLevel(CreateLevel()));

        Assert.Contains("slot 2", failure.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("removed-preset", failure.Message, StringComparison.Ordinal);
        Assert.IsType<ArgumentException>(failure.InnerException);
    }

    /// <summary>
    /// Verifies that the computer player slot continues to be simulated by the host.
    /// </summary>
    /// <remarks>
    /// This fixture has no oil source and therefore no viable first-camp layout. Argon then deploys its
    /// headquarters where it stands, which shows that the host keeps simulating the slot, while the
    /// human player's headquarters stays on wheels. The mobile extractor without a source stays next
    /// to that site, and Argon holds the headquarters back for that up to 30 s, so the match runs
    /// <see cref="HeadquartersDeploymentSeconds"/>.
    /// </remarks>
    [Fact]
    [Trait("Category", "LongRunning")]
    public void ComputerPlayerWithoutPlacementKeepsItsHeadquartersDuringHostTicks()
    {
        using MultiplayerSession host = StartDebugMatch();
        int aiPlayerId = host.LobbyPlayers.Single(
            player => player.PlayerType == MultiplayerLobbyPlayerType.Ai).SlotId;
        int humanPlayerId = host.LocalPlayerId;
        Guid aiHeadquartersId = host.State!.Map.Entities
            .OfType<Vehicle>()
            .Single(vehicle =>
                vehicle.OwnerId == aiPlayerId &&
                AiDeployableVehicles.IsMobileHeadquarters(vehicle))
            .Id;
        Guid humanHeadquartersId = host.State.Map.Entities
            .OfType<Vehicle>()
            .Single(vehicle =>
                vehicle.OwnerId == humanPlayerId &&
                AiDeployableVehicles.IsMobileHeadquarters(vehicle))
            .Id;

        AdvanceSeconds(host, HeadquartersDeploymentSeconds);

        Building headquarters = Assert.IsType<Building>(
            host.State.Map.Entities.Single(entity => entity.Id == aiHeadquartersId));
        Assert.Equal(aiPlayerId, headquarters.OwnerId);
        Assert.IsType<Vehicle>(host.State.Map.Entities.Single(entity => entity.Id == humanHeadquartersId));
    }

    /// <summary>
    /// Verifies that a lobby without a human participant is simulated by computer players alone.
    /// </summary>
    /// <remarks>
    /// The host slot is the one the local endpoint watches through. In this source-free fixture
    /// both computer players deploy their headquarters where they stand, which the observer sees
    /// in the advancing host state, after the wait for the mobile extractor described at
    /// <see cref="HeadquartersDeploymentSeconds"/>.
    /// </remarks>
    [Fact]
    [Trait("Category", "LongRunning")]
    public void ObservedHostSlotRemainsSimulatedByAComputerPlayer()
    {
        using MultiplayerSession host = StartObservedAiMatch();
        Guid[] headquartersIds = host.State!.Map.Entities
            .OfType<Vehicle>()
            .Where(AiDeployableVehicles.IsMobileHeadquarters)
            .Select(vehicle => vehicle.Id)
            .ToArray();

        Assert.Equal(2, headquartersIds.Length);
        Assert.Null(host.Commands);

        AdvanceSeconds(host, HeadquartersDeploymentSeconds);

        foreach (Guid headquartersId in headquartersIds)
        {
            Assert.IsType<Building>(host.State.Map.Entities.Single(entity => entity.Id == headquartersId));
        }
    }

    /// <summary>
    /// Verifies that the host records a computer player that fails its decisions.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The failure path end to end: the implementation throws, the director contains it, disables
    /// the slot after the third one in a row, and the host writes down which slot it was. Without
    /// the last step the containment is complete and silent — the slot stops doing anything for
    /// the rest of the match, which is indistinguishable from a computer player that legitimately
    /// has nothing to do, and no log anywhere says otherwise.
    /// </para>
    /// <para>
    /// The match keeps running, which is the other half of what containment is for. A broken
    /// computer player costs its own slot and nothing else.
    /// </para>
    /// </remarks>
    [Fact]
    public void HostRecordsAComputerPlayerThatFailsEveryDecision()
    {
        var logger = new CapturingLogger();
        using MultiplayerSession host = StartFailingAiMatch(logger);

        AdvanceSeconds(host, seconds: 5);

        Assert.Contains(
            logger.Entries,
            entry => entry.Level == LogLevel.Warning &&
                entry.Exception is ThrowingPlayerAiFactory.DecisionException);
        Assert.Contains(
            logger.Entries,
            entry => entry.Level == LogLevel.Error &&
                entry.Exception is ThrowingPlayerAiFactory.DecisionException &&
                entry.Message.Contains("disabled", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(host.State);
        Assert.True(host.State.CurrentTick > 0, "The match stopped along with the broken slot.");
    }

    /// <summary>
    /// Verifies that a broken slot is reported once rather than for every later tick.
    /// </summary>
    /// <remarks>
    /// The director stops invoking a disabled player, so the log holds exactly the decisions it
    /// took to reach that conclusion. A report per tick would bury the one entry that matters
    /// under a minute of identical ones.
    /// </remarks>
    [Fact]
    public void ABrokenSlotIsReportedOnlyUntilItIsDisabled()
    {
        var logger = new CapturingLogger();
        using MultiplayerSession host = StartFailingAiMatch(logger);

        AdvanceSeconds(host, seconds: 20);

        Assert.Equal(
            AiDirector.MaximumConsecutiveFailures,
            logger.Entries.Count(entry =>
                entry.Exception is ThrowingPlayerAiFactory.DecisionException));
    }

    /// <summary>
    /// Starts a debug match whose one computer slot fails every decision.
    /// </summary>
    /// <param name="logger">The logger the session writes its failures to.</param>
    /// <returns>The running host session.</returns>
    private static MultiplayerSession StartFailingAiMatch(ILogger<MultiplayerSession> logger)
    {
        MultiplayerSession host = MultiplayerSession.StartHost(
            ReserveUdpPort(),
            "Debug Player",
            ["MLTI_01", "MLTI_02", "MLTI_03"],
            logger);
        host.CycleLobbyValue(2, MultiplayerLobbyField.Control, 1);
        host.SetAiSelection(2, new PlayerAiSelection(ThrowingPlayerAiFactory.FactoryId));
        host.StartGame();
        host.AttachGameplayLevel(CreateLevel());
        return host;
    }

    /// <summary>Keeps every log entry one session wrote, for a test to read back.</summary>
    private sealed class CapturingLogger : ILogger<MultiplayerSession>
    {
        /// <summary>Gets the entries written so far, in order.</summary>
        public List<LogEntry> Entries { get; } = [];

        /// <inheritdoc/>
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        /// <inheritdoc/>
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc/>
        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            Entries.Add(new LogEntry(logLevel, formatter(state, exception), exception));
        }

        /// <summary>One written log entry.</summary>
        /// <param name="Level">The severity it was written at.</param>
        /// <param name="Message">The formatted message.</param>
        /// <param name="Exception">The failure it carried, if any.</param>
        public sealed record LogEntry(LogLevel Level, string Message, Exception? Exception);
    }

    /// <summary>
    /// Starts a match of two computer players that the host only watches.
    /// </summary>
    /// <returns>The running host session.</returns>
    private static MultiplayerSession StartObservedAiMatch()
    {
        MultiplayerSession host = MultiplayerSession.StartHost(
            ReserveUdpPort(),
            "Debug Player",
            ["MLTI_01", "MLTI_02", "MLTI_03"]);
        host.CycleLobbyValue(2, MultiplayerLobbyField.Control, 1);
        host.CycleLobbyValue(1, MultiplayerLobbyField.Control, 1);
        Assert.True(host.IsObserver);

        host.StartGame();
        host.AttachGameplayLevel(CreateLevel());
        return host;
    }

    /// <summary>
    /// Starts the command-line debug match and attaches a gameplay level.
    /// </summary>
    /// <returns>The running host session.</returns>
    private static MultiplayerSession StartDebugMatch()
    {
        MultiplayerSession host = MultiplayerSession.StartHost(
            ReserveUdpPort(),
            "Debug Player",
            ["MLTI_01", "MLTI_02", "MLTI_03"]);
        host.StartDebugMatchWithAi();
        host.AttachGameplayLevel(CreateLevel());
        return host;
    }

    /// <summary>
    /// Creates an empty level with one start position per player slot.
    /// </summary>
    /// <returns>The prepared level.</returns>
    private static GameLevel CreateLevel()
    {
        var level = new GameLevel(new GameMap(100, 100));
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
    /// Runs the host through the requested amount of simulated match time.
    /// </summary>
    /// <param name="host">The running host session.</param>
    /// <param name="seconds">The simulated match time to advance.</param>
    private static void AdvanceSeconds(MultiplayerSession host, int seconds)
    {
        var tickDuration = TimeSpan.FromSeconds(1d / GameRules.TicksPerSecond);
        for (int tick = 0; tick < seconds * GameRules.TicksPerSecond; tick++)
        {
            host.Update(tickDuration);
        }
    }

    /// <summary>
    /// Reserves a free localhost UDP port for one session.
    /// </summary>
    /// <returns>The reserved port number.</returns>
    private static int ReserveUdpPort()
    {
        using var probe = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        probe.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)probe.LocalEndPoint!).Port;
    }
}
