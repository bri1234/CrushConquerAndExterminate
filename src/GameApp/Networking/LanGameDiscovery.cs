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
using LiteNetLib;
using LiteNetLib.Utils;

namespace GameApp.Networking;

/// <summary>
/// Searches for compatible open game lobbies on the local IPv4 network.
/// </summary>
internal sealed class LanGameDiscovery : IDisposable
{
    private static readonly TimeSpan AutomaticRefreshInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan HostExpiration = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan SearchDuration = TimeSpan.FromSeconds(1);

    private readonly EventBasedLiteNetListener _listener = new();
    private readonly LiteNetManager _networkManager;
    private readonly int _discoveryPort;
    private readonly List<LanGameHost> _hosts = [];
    private readonly Dictionary<Guid, TimeSpan> _lastSeen = [];
    private TimeSpan _elapsed;
    private TimeSpan _searchStartedAt;
    private TimeSpan _nextRefreshAt;
    private bool _isRunning;
    private bool _isDisposed;

    /// <summary>Gets the currently responding hosts in stable display order.</summary>
    internal IReadOnlyList<LanGameHost> Hosts => _hosts;

    /// <summary>Gets whether the most recent explicit search has had time to receive replies.</summary>
    internal bool IsSearchComplete =>
        _isRunning && _elapsed - _searchStartedAt >= SearchDuration;

    /// <summary>Gets the most recent socket error, or <see langword="null"/>.</summary>
    internal string? LastError
    {
        get; private set;
    }

    /// <summary>
    /// Creates a local-game search endpoint.
    /// </summary>
    /// <param name="discoveryPort">The known UDP port on which hosts receive discovery queries.</param>
    internal LanGameDiscovery(int discoveryPort = MultiplayerSession.DefaultPort)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(discoveryPort, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(discoveryPort, ushort.MaxValue);
        _discoveryPort = discoveryPort;
        _listener.NetworkReceiveUnconnectedEvent += OnNetworkReceiveUnconnected;
        _listener.NetworkErrorEvent += OnNetworkError;
        _networkManager = new LiteNetManager(_listener)
        {
            AutoRecycle = true,
            IPv6Enabled = true,
            UnconnectedMessagesEnabled = true,
        };
    }

    /// <summary>
    /// Binds an ephemeral local port and sends the first discovery query.
    /// </summary>
    /// <returns>Whether the local endpoint was started.</returns>
    internal bool Start()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        if (_isRunning)
        {
            return true;
        }

        if (!_networkManager.Start())
        {
            return false;
        }

        _isRunning = true;
        _elapsed = TimeSpan.Zero;
        if (!Refresh())
        {
            LastError = "Could not send the LAN discovery broadcast";
        }

        return true;
    }

    /// <summary>
    /// Clears stale results and immediately sends a new broadcast query.
    /// </summary>
    /// <returns>Whether LiteNetLib accepted the broadcast for sending.</returns>
    internal bool Refresh()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        if (!_isRunning)
        {
            return false;
        }

        ClearHosts();
        LastError = null;
        _searchStartedAt = _elapsed;
        _nextRefreshAt = _elapsed + AutomaticRefreshInterval;
        bool sent = SendQuery();
        if (!sent)
        {
            LastError = "Could not send the LAN discovery broadcast";
        }

        return sent;
    }

    /// <summary>
    /// Polls discovery replies, refreshes the query periodically, and removes vanished hosts.
    /// </summary>
    /// <param name="elapsed">The elapsed frame time.</param>
    internal void Update(TimeSpan elapsed)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        if (elapsed < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(elapsed));
        }

        if (!_isRunning)
        {
            return;
        }

        _elapsed += elapsed;
        _networkManager.PollEvents();
        RemoveExpiredHosts();
        if (_elapsed >= _nextRefreshAt)
        {
            SendQuery();
            _nextRefreshAt = _elapsed + AutomaticRefreshInterval;
        }
    }

    /// <summary>Stops the local discovery endpoint and clears its results.</summary>
    internal void Stop()
    {
        if (!_isRunning)
        {
            return;
        }

        _networkManager.Stop();
        _isRunning = false;
        ClearHosts();
    }

    /// <summary>Stops discovery and releases its network resources.</summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        Stop();
        _isDisposed = true;
    }

    /// <summary>
    /// Sends one query to the configured local-network broadcast port.
    /// </summary>
    /// <returns>Whether LiteNetLib accepted the broadcast for sending.</returns>
    private bool SendQuery() =>
        _networkManager.SendBroadcast(LanDiscoveryProtocol.CreateQuery(), _discoveryPort);

    /// <summary>
    /// Records a valid unconnected discovery response.
    /// </summary>
    /// <param name="remoteEndPoint">The endpoint that sent the response.</param>
    /// <param name="reader">The response payload.</param>
    /// <param name="messageType">The LiteNetLib unconnected-message kind.</param>
    private void OnNetworkReceiveUnconnected(
        IPEndPoint remoteEndPoint,
        NetPacketReader reader,
        UnconnectedMessageType messageType)
    {
        if (messageType != UnconnectedMessageType.BasicMessage ||
            !LanDiscoveryProtocol.TryReadResponse(
                reader.GetRemainingBytes(),
                remoteEndPoint.Address,
                out LanGameHost? host) ||
            host is null)
        {
            return;
        }

        _lastSeen[host.DiscoveryId] = _elapsed;
        int existingIndex = _hosts.FindIndex(candidate => candidate.Matches(host.DiscoveryId));
        if (existingIndex < 0)
        {
            _hosts.Add(host);
        }

        _hosts.Sort(CompareHosts);
    }

    /// <summary>
    /// Records a socket error without interrupting manual address entry.
    /// </summary>
    /// <param name="endPoint">The endpoint associated with the error.</param>
    /// <param name="error">The socket error.</param>
    private void OnNetworkError(IPEndPoint endPoint, SocketError error) =>
        LastError = $"LAN search UDP error for {endPoint}: {error}";

    /// <summary>Removes hosts that stopped answering periodic discovery queries.</summary>
    private void RemoveExpiredHosts()
    {
        for (int index = _hosts.Count - 1; index >= 0; index--)
        {
            LanGameHost host = _hosts[index];
            if (_lastSeen.TryGetValue(host.DiscoveryId, out TimeSpan lastSeen) &&
                _elapsed - lastSeen < HostExpiration)
            {
                continue;
            }

            _lastSeen.Remove(host.DiscoveryId);
            _hosts.RemoveAt(index);
        }
    }

    /// <summary>Clears all discovered-host observations.</summary>
    private void ClearHosts()
    {
        _lastSeen.Clear();
        _hosts.Clear();
    }

    /// <summary>
    /// Orders hosts by player name and then by endpoint for a stable interface.
    /// </summary>
    /// <param name="left">The first host.</param>
    /// <param name="right">The second host.</param>
    /// <returns>A standard comparison result.</returns>
    private static int CompareHosts(LanGameHost left, LanGameHost right)
    {
        int nameComparison = StringComparer.OrdinalIgnoreCase.Compare(left.HostName, right.HostName);
        return nameComparison != 0
            ? nameComparison
            : StringComparer.Ordinal.Compare(left.DisplayAddress, right.DisplayAddress);
    }
}
