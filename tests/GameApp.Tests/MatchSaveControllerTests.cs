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
using GameApp.Saves;
using GameCoreLib;
using GameCoreLib.Multiplayer;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GameApp.Tests;

/// <summary>Verifies save orchestration at the session, scheduler, and file-store boundaries.</summary>
public sealed class MatchSaveControllerTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "cce-match-save-tests-" + Guid.NewGuid().ToString("N"));

    /// <summary>Removes only this test instance's temporary save directory.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    /// <summary>Refuses manual saves without a running host and leaves autosave inactive.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrLobbySessionCannotSave(bool useLobby)
    {
        using MultiplayerSession? session = useLobby ? CreateHost() : null;
        var messages = new List<string>();
        var saves = CreateController(messages);

        saves.UpdateAutosave(session);
        Assert.False(saves.SaveMatch(session));

        Assert.Equal("Only the hosting player can save a running match", Assert.Single(messages));
        Assert.Empty(saves.Store.List());
    }

    /// <summary>Writes the requested label and current snapshot through the shared store.</summary>
    [Fact]
    public void ManualSaveWritesCurrentStateAndReportsSuccess()
    {
        using MultiplayerSession host = CreateHost(startMatch: true);
        var messages = new List<string>();
        var saves = CreateController(messages);
        AdvanceTicks(host, 27);

        Assert.True(saves.SaveMatch(host, "Before assault"));

        GameSaveEntry entry = Assert.Single(saves.Store.List());
        GameSaveDocument saved = GameSaveStore.Read(entry.Path);
        Assert.Equal(GameSaveKind.Manual, entry.Header.Kind);
        Assert.Equal(27, entry.Header.CurrentTick);
        Assert.Equal("Before assault", entry.Header.Label);
        Assert.Equal(GameStateHasher.Compute(host.State!), GameStateHasher.ComputeFromSnapshot(saved.Snapshot.Span));
        Assert.Equal("Saved as \"Before assault\"", Assert.Single(messages));
    }

    /// <summary>Reads interval changes during the match and reports no success message for automatic saves.</summary>
    [Fact]
    public void AutosaveUsesLiveIntervalAndDoesNotRepeatAtTheSameTick()
    {
        using MultiplayerSession host = CreateHost(startMatch: true);
        var messages = new List<string>();
        var saves = CreateController(messages);
        int intervalMinutes = 2;
        saves.ConfigureAutosave(() => intervalMinutes, messages.Add);
        saves.UpdateAutosave(host);
        AdvanceTicks(host, GameRules.TicksPerSecond * 60);
        saves.UpdateAutosave(host);
        Assert.Empty(saves.Store.List());

        intervalMinutes = 1;
        saves.UpdateAutosave(host);
        saves.UpdateAutosave(host);

        GameSaveEntry entry = Assert.Single(saves.Store.List());
        Assert.Equal(GameSaveKind.Autosave, entry.Header.Kind);
        Assert.Equal("MLTI_02 00:01:00", entry.Header.Label);
        Assert.Equal(host.State!.CurrentTick, entry.Header.CurrentTick);
        Assert.Empty(messages);
    }

    /// <summary>Starts a full new interval after stopping, even when the next match starts at a nonzero tick.</summary>
    [Fact]
    public void StopStartsANewAutosaveInterval()
    {
        using MultiplayerSession host = CreateHost(startMatch: true);
        var messages = new List<string>();
        var saves = CreateController(messages);
        saves.UpdateAutosave(host);
        AdvanceTicks(host, GameRules.TicksPerSecond * 30);

        saves.Stop();
        saves.UpdateAutosave(host);
        AdvanceTicks(host, GameRules.TicksPerSecond * 30);
        saves.UpdateAutosave(host);
        Assert.Empty(saves.Store.List());

        AdvanceTicks(host, GameRules.TicksPerSecond * 30);
        saves.UpdateAutosave(host);
        Assert.Equal("MLTI_02 00:01:30", Assert.Single(saves.Store.List()).Header.Label);
    }

    /// <summary>Reports write failures without interrupting the match or retrying an autosave every frame.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WriteFailureDoesNotInterruptTheMatch(bool automatic)
    {
        using MultiplayerSession host = CreateHost(startMatch: true);
        Directory.CreateDirectory(_directory);
        string blockedDirectory = Path.Combine(_directory, "not-a-directory");
        File.WriteAllText(blockedDirectory, "Blocks save directory creation.");
        var messages = new List<string>();
        var saves = new MatchSaveController(new GameSaveStore(blockedDirectory), NullLogger.Instance);
        saves.ConfigureAutosave(() => 1, messages.Add);

        if (automatic)
        {
            saves.UpdateAutosave(host);
            AdvanceTicks(host, GameRules.TicksPerSecond * 60);
            saves.UpdateAutosave(host);
            saves.UpdateAutosave(host);
        }
        else
        {
            Assert.False(saves.SaveMatch(host, "Blocked save"));
        }

        Assert.StartsWith(automatic ? "Autosave failed: " : "Saving failed: ", Assert.Single(messages));
        int previousTick = host.State!.CurrentTick;
        AdvanceTicks(host, 1);
        Assert.Equal(previousTick + 1, host.State.CurrentTick);
    }

    /// <summary>Creates save orchestration using an isolated store and a one-minute interval.</summary>
    private MatchSaveController CreateController(List<string> messages)
    {
        var saves = new MatchSaveController(new GameSaveStore(_directory), NullLogger.Instance);
        saves.ConfigureAutosave(() => 1, messages.Add);
        return saves;
    }

    /// <summary>Starts a local host, optionally entering a match without graphical assets.</summary>
    private static MultiplayerSession CreateHost(bool startMatch = false)
    {
        int port;
        using (var probe = new UdpClient(0, AddressFamily.InterNetwork))
        {
            port = ((IPEndPoint)probe.Client.LocalEndPoint!).Port;
        }

        MultiplayerSession host = MultiplayerSession.StartHost(port, "Host Player", ["MLTI_02"]);
        if (startMatch)
        {
            host.StartDebugMatchWithAi();
        }

        return host;
    }

    /// <summary>Advances exact simulation ticks without wall-clock waits.</summary>
    private static void AdvanceTicks(MultiplayerSession host, int count)
    {
        for (int tick = 0; tick < count; tick++)
        {
            host.Update(TimeSpan.FromSeconds(1d / GameRules.TicksPerSecond));
        }
    }
}
