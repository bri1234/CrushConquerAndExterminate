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

using GameApp.Networking;
using GameApp.UI;

namespace GameApp.Multiplayer;

/// <summary>
/// Identifies one navigation operation for a focused text field.
/// </summary>
internal enum TextInputNavigation
{
    /// <summary>Moves one character left.</summary>
    Left,

    /// <summary>Moves one character right.</summary>
    Right,

    /// <summary>Moves to the start.</summary>
    Home,

    /// <summary>Moves to the end.</summary>
    End,

    /// <summary>Deletes at the caret.</summary>
    Delete,
}

/// <summary>
/// Owns editable values and validation shared by the multiplayer setup and join screens.
/// </summary>
internal sealed class MultiplayerSetupState
{
    /// <summary>The number of discovered hosts that fit into the join screen.</summary>
    internal const int MaximumVisibleHostCount = 6;

    private IReadOnlyList<LanGameHost> _discoveredHosts = [];

    /// <summary>Gets the editable host value.</summary>
    internal TextInputBuffer Host { get; } = new(string.Empty);

    /// <summary>Gets the editable port value.</summary>
    internal TextInputBuffer Port { get; } = new(Networking.MultiplayerSession.DefaultPort.ToString());

    /// <summary>Gets the editable player-name value.</summary>
    internal TextInputBuffer PlayerName { get; } = new("Player");

    /// <summary>Gets the focused input field.</summary>
    internal MultiplayerSetupInputField FocusedInput
    {
        get; private set;
    }

    /// <summary>Gets the user-facing setup status.</summary>
    internal string Status { get; private set; } = "Enter a player name and network port";

    /// <summary>Gets the discovered compatible hosts shown in the local-games list.</summary>
    internal IReadOnlyList<LanGameHost> DiscoveredHosts => _discoveredHosts;

    /// <summary>Gets the selected discovered-host index, or minus one.</summary>
    internal int SelectedHostIndex { get; private set; } = -1;

    /// <summary>
    /// Focuses an input field and moves its caret to the end.
    /// </summary>
    /// <param name="input">The input to focus.</param>
    internal void Focus(MultiplayerSetupInputField input)
    {
        FocusedInput = input;
        GetFocusedBuffer()?.MoveEnd();
    }

    /// <summary>Clears input focus.</summary>
    internal void ClearFocus() => FocusedInput = MultiplayerSetupInputField.None;

    /// <summary>
    /// Changes the user-facing setup status.
    /// </summary>
    /// <param name="status">The new status.</param>
    internal void SetStatus(string status)
    {
        ArgumentNullException.ThrowIfNull(status);
        Status = status;
    }

    /// <summary>
    /// Replaces the discovered-host list while preserving a still-present selection.
    /// </summary>
    /// <param name="hosts">The latest responding hosts in display order.</param>
    internal void SetDiscoveredHosts(IReadOnlyList<LanGameHost> hosts)
    {
        ArgumentNullException.ThrowIfNull(hosts);
        LanGameHost? selected = SelectedHostIndex >= 0 &&
            SelectedHostIndex < _discoveredHosts.Count
                ? _discoveredHosts[SelectedHostIndex]
                : null;
        LanGameHost[] visibleHosts = hosts.Take(MaximumVisibleHostCount).ToArray();
        _discoveredHosts = visibleHosts;
        SelectedHostIndex = selected is null
            ? -1
            : Array.FindIndex(
                visibleHosts,
                host => host.DiscoveryId == selected.DiscoveryId);
    }

    /// <summary>
    /// Selects a discovered host and copies its endpoint into the manual connection fields.
    /// </summary>
    /// <param name="index">The zero-based host-list index.</param>
    internal void SelectDiscoveredHost(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _discoveredHosts.Count);
        LanGameHost host = _discoveredHosts[index];
        SelectedHostIndex = index;
        Host.SetValue(host.Address.ToString());
        Port.SetValue(host.Port.ToString());
    }

    /// <summary>Clears the discovered-host list and its selection.</summary>
    internal void ClearDiscoveredHosts()
    {
        _discoveredHosts = [];
        SelectedHostIndex = -1;
    }

    /// <summary>
    /// Applies one typed character to the focused field.
    /// </summary>
    /// <param name="character">The typed character.</param>
    internal void ApplyCharacter(char character)
    {
        ClearHostSelectionForManualEndpointEdit();
        switch (FocusedInput)
        {
            case MultiplayerSetupInputField.Host:
                Host.ApplyCharacter(
                    character,
                    80,
                    value => char.IsLetterOrDigit(value) || value is '.' or '-' or ':' or '[' or ']');
                break;
            case MultiplayerSetupInputField.Port:
                Port.ApplyCharacter(character, 5, char.IsDigit);
                break;
            case MultiplayerSetupInputField.PlayerName:
                PlayerName.ApplyCharacter(
                    character,
                    24,
                    value => char.IsLetterOrDigit(value) || value is ' ' or '-' or '_');
                break;
        }
    }

    /// <summary>
    /// Applies pasted text to the focused field using its character and length constraints.
    /// </summary>
    /// <param name="text">The clipboard text to insert.</param>
    internal void ApplyText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ClearHostSelectionForManualEndpointEdit();
        switch (FocusedInput)
        {
            case MultiplayerSetupInputField.Host:
                Host.ApplyText(
                    text,
                    80,
                    value => char.IsLetterOrDigit(value) || value is '.' or '-' or ':' or '[' or ']');
                break;
            case MultiplayerSetupInputField.Port:
                Port.ApplyText(text, 5, char.IsDigit);
                break;
            case MultiplayerSetupInputField.PlayerName:
                PlayerName.ApplyText(
                    text,
                    24,
                    value => char.IsLetterOrDigit(value) || value is ' ' or '-' or '_');
                break;
        }
    }

    /// <summary>
    /// Applies one navigation operation to the focused field.
    /// </summary>
    /// <param name="navigation">The navigation operation.</param>
    /// <param name="extendSelection">Whether caret movement extends the selection.</param>
    internal void Navigate(TextInputNavigation navigation, bool extendSelection = false)
    {
        TextInputBuffer? buffer = GetFocusedBuffer();
        if (buffer is null)
        {
            return;
        }

        switch (navigation)
        {
            case TextInputNavigation.Left:
                buffer.MoveLeft(extendSelection);
                break;
            case TextInputNavigation.Right:
                buffer.MoveRight(extendSelection);
                break;
            case TextInputNavigation.Home:
                buffer.MoveHome(extendSelection);
                break;
            case TextInputNavigation.End:
                buffer.MoveEnd(extendSelection);
                break;
            case TextInputNavigation.Delete:
                buffer.Delete();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(navigation));
        }
    }

    /// <summary>
    /// Gets the text buffer that currently owns keyboard focus.
    /// </summary>
    /// <returns>The focused buffer, or <see langword="null"/>.</returns>
    internal TextInputBuffer? GetFocusedBuffer() => FocusedInput switch
    {
        MultiplayerSetupInputField.Host => Host,
        MultiplayerSetupInputField.Port => Port,
        MultiplayerSetupInputField.PlayerName => PlayerName,
        _ => null,
    };

    /// <summary>
    /// Validates and returns the player identity and shared network port.
    /// </summary>
    /// <param name="port">Receives the UDP port.</param>
    /// <param name="playerName">Receives the normalized player name.</param>
    /// <returns>Whether the player settings are valid.</returns>
    internal bool TryGetPlayerSettings(
        out int port,
        out string playerName)
    {
        playerName = PlayerName.Value.Trim();
        bool validPort = int.TryParse(Port.Value, out port) &&
            port is > 0 and <= ushort.MaxValue;
        if (!validPort)
        {
            Status = "Enter a valid UDP port";
            return false;
        }

        if (playerName.Length == 0)
        {
            Status = "Enter a player name";
            return false;
        }

        return true;
    }

    /// <summary>
    /// Validates and returns the manual or selected remote endpoint and player settings.
    /// </summary>
    /// <param name="host">Receives the normalized remote host.</param>
    /// <param name="port">Receives the UDP port.</param>
    /// <param name="playerName">Receives the normalized player name.</param>
    /// <returns>Whether the complete join connection is valid.</returns>
    internal bool TryGetJoinConnection(
        out string host,
        out int port,
        out string playerName)
    {
        host = Host.Value.Trim('[', ']', ' ');
        if (!TryGetPlayerSettings(out port, out playerName))
        {
            return false;
        }

        if (host.Length == 0)
        {
            Status = "Select a local game or enter a host address";
            return false;
        }

        return true;
    }

    /// <summary>Gets whether the join screen currently has a valid endpoint to connect to.</summary>
    internal bool HasJoinTarget =>
        Host.Value.Trim('[', ']', ' ').Length > 0 &&
        int.TryParse(Port.Value, out int port) &&
        port is > 0 and <= ushort.MaxValue;

    /// <summary>Clears the list selection before the user edits its copied endpoint.</summary>
    private void ClearHostSelectionForManualEndpointEdit()
    {
        if (FocusedInput is MultiplayerSetupInputField.Host or MultiplayerSetupInputField.Port)
        {
            SelectedHostIndex = -1;
        }
    }

}
