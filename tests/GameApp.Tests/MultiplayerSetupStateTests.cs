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
using GameApp.Multiplayer;
using GameApp.Networking;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies input, validation, and host selection shared by multiplayer setup screens.
/// </summary>
public sealed class MultiplayerSetupStateTests
{
    /// <summary>
    /// Applies pasted text using the rules and length limit of the focused field.
    /// </summary>
    [Fact]
    public void PastedTextUsesFocusedFieldRules()
    {
        var state = new MultiplayerSetupState();

        state.Focus(MultiplayerSetupInputField.Port);
        state.Port.SelectAll();
        state.ApplyText("12x3456");
        Assert.Equal("12345", state.Port.Value);

        state.Focus(MultiplayerSetupInputField.PlayerName);
        state.PlayerName.SelectAll();
        state.ApplyText("Player! One_1");
        Assert.Equal("Player One_1", state.PlayerName.Value);
    }

    /// <summary>
    /// Copies a selected local host into the existing manual address and port fields.
    /// </summary>
    [Fact]
    public void DiscoveredHostSelectionPopulatesConnectionFields()
    {
        var state = new MultiplayerSetupState();
        state.SetDiscoveredHosts(
        [
            new LanGameHost("First Host", Guid.NewGuid(), IPAddress.Parse("192.168.1.20"), 9050),
            new LanGameHost("Second Host", Guid.NewGuid(), IPAddress.Parse("192.168.1.21"), 9100),
        ]);

        state.SelectDiscoveredHost(1);

        Assert.Equal(1, state.SelectedHostIndex);
        Assert.Equal("192.168.1.21", state.Host.Value);
        Assert.Equal("9100", state.Port.Value);
    }

    /// <summary>Clears a discovered-host selection when its copied endpoint is edited manually.</summary>
    [Fact]
    public void ManualEndpointEditClearsDiscoveredHostSelection()
    {
        var state = new MultiplayerSetupState();
        state.SetDiscoveredHosts(
        [
            new LanGameHost("Local Host", Guid.NewGuid(), IPAddress.Parse("192.168.1.20"), 9050),
        ]);
        state.SelectDiscoveredHost(0);
        state.Focus(MultiplayerSetupInputField.Host);

        state.ApplyCharacter('\b');

        Assert.Equal(-1, state.SelectedHostIndex);
    }

    /// <summary>Validates player settings without requiring a remote host.</summary>
    [Fact]
    public void PlayerSettingsDoNotRequireJoinTarget()
    {
        var state = new MultiplayerSetupState();

        bool valid = state.TryGetPlayerSettings(out int port, out string playerName);

        Assert.True(valid);
        Assert.Equal(MultiplayerSession.DefaultPort, port);
        Assert.Equal("Player", playerName);
        Assert.Empty(state.Host.Value);
    }

    /// <summary>Requires either a selected or manually entered host before joining.</summary>
    [Fact]
    public void JoinConnectionRequiresRemoteHost()
    {
        var state = new MultiplayerSetupState();

        bool valid = state.TryGetJoinConnection(out string host, out _, out _);

        Assert.False(valid);
        Assert.Empty(host);
        Assert.False(state.HasJoinTarget);
        Assert.Equal("Select a local game or enter a host address", state.Status);

        state.Host.SetValue("192.168.1.30");
        Assert.True(state.HasJoinTarget);
        Assert.True(state.TryGetJoinConnection(out host, out int port, out string playerName));
        Assert.Equal("192.168.1.30", host);
        Assert.Equal(MultiplayerSession.DefaultPort, port);
        Assert.Equal("Player", playerName);
    }
}
