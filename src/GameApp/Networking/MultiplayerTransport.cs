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

using LiteNetLib;
using LiteNetLib.Utils;
using System.Net;

namespace GameApp.Networking;

/// <summary>
/// Provides one reliable ordered LiteNetLib connection for a multiplayer session.
/// </summary>
internal sealed class MultiplayerTransport : IDisposable
{
    private readonly EventBasedLiteNetListener _listener = new();
    private readonly LiteNetManager _networkManager;
    private readonly bool _isHost;
    private readonly string _connectionKey;
    private readonly Func<bool> _canAcceptConnection;
    private readonly string? _advertisedHostName;
    private readonly Guid _lanDiscoveryId = Guid.NewGuid();
    private LiteNetPeer? _remotePeer;
    private bool _isDisposed;

    /// <summary>Raised after the single remote peer connects.</summary>
    internal event Action? Connected;

    /// <summary>Raised after the remote peer disconnects.</summary>
    internal event Action<string>? Disconnected;

    /// <summary>Raised for one reliable ordered application packet.</summary>
    internal event Action<byte[]>? PacketReceived;

    /// <summary>Raised when LiteNetLib reports a socket error.</summary>
    internal event Action<string>? NetworkError;

    /// <summary>Gets the latest measured round-trip time.</summary>
    internal int RoundTripTime => _remotePeer?.RoundTripTime ?? 0;

    /// <summary>
    /// Creates a host or client transport.
    /// </summary>
    /// <param name="isHost">Whether connection requests may be accepted.</param>
    /// <param name="connectionKey">The compatibility key required during connection.</param>
    /// <param name="canAcceptConnection">Determines whether the session currently accepts a client.</param>
    /// <param name="advertisedHostName">The host player name advertised for LAN discovery.</param>
    internal MultiplayerTransport(
        bool isHost,
        string connectionKey,
        Func<bool> canAcceptConnection,
        string? advertisedHostName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionKey);
        ArgumentNullException.ThrowIfNull(canAcceptConnection);

        _isHost = isHost;
        _connectionKey = connectionKey;
        _canAcceptConnection = canAcceptConnection;
        _advertisedHostName = advertisedHostName;
        if (_isHost && !LockstepNetworkProtocol.IsValidPlayerName(_advertisedHostName ?? string.Empty))
        {
            throw new ArgumentException("The advertised host name is invalid.", nameof(advertisedHostName));
        }

        _listener.ConnectionRequestEvent += OnConnectionRequest;
        _listener.PeerConnectedEvent += OnPeerConnected;
        _listener.PeerDisconnectedEvent += OnPeerDisconnected;
        _listener.NetworkReceiveEvent += OnNetworkReceive;
        _listener.NetworkErrorEvent += OnNetworkError;
        _listener.NetworkReceiveUnconnectedEvent += OnNetworkReceiveUnconnected;
        _networkManager = new LiteNetManager(_listener)
        {
            AutoRecycle = true,
            BroadcastReceiveEnabled = isHost,
            EnableStatistics = true,
            IPv6Enabled = true,
        };
    }

    /// <summary>
    /// Starts a host endpoint on the specified UDP port.
    /// </summary>
    /// <param name="port">The UDP port to bind.</param>
    /// <returns>Whether the endpoint started.</returns>
    internal bool StartHost(int port) => _networkManager.Start(port);

    /// <summary>
    /// Starts a client endpoint and connects it to a host.
    /// </summary>
    /// <param name="host">The remote host name or address.</param>
    /// <param name="port">The remote UDP port.</param>
    /// <returns>Whether the local endpoint started.</returns>
    internal bool StartClient(string host, int port)
    {
        if (!_networkManager.Start())
        {
            return false;
        }

        _remotePeer = _networkManager.Connect(host, port, _connectionKey);
        return true;
    }

    /// <summary>
    /// Polls queued network events.
    /// </summary>
    internal void PollEvents()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        _networkManager.PollEvents();
    }

    /// <summary>
    /// Sends one reliable ordered packet when a peer is connected.
    /// </summary>
    /// <param name="message">The application message.</param>
    internal void Send(byte[] message)
    {
        ArgumentNullException.ThrowIfNull(message);
        _remotePeer?.Send(message, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>
    /// Disconnects the active peer.
    /// </summary>
    internal void Disconnect()
    {
        if (_remotePeer is not null)
        {
            _networkManager.DisconnectPeer(_remotePeer);
        }
    }

    /// <summary>
    /// Configures LiteNetLib's latency and packet-loss simulation.
    /// </summary>
    /// <param name="roundTripLatency">The simulated round-trip latency in milliseconds.</param>
    /// <param name="packetLossPercent">The simulated packet loss percentage.</param>
    internal void ConfigureSimulation(int roundTripLatency, int packetLossPercent)
    {
        _networkManager.SimulateLatency = roundTripLatency > 0;
        _networkManager.SimulationMinLatency = roundTripLatency;
        _networkManager.SimulationMaxLatency = roundTripLatency;
        _networkManager.SimulatePacketLoss = packetLossPercent > 0;
        _networkManager.SimulationPacketLossChance = packetLossPercent;
    }

    /// <summary>
    /// Stops the endpoint and releases its resources.
    /// </summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _networkManager.Stop();
    }

    /// <summary>
    /// Accepts one compatible connection when permitted by the session.
    /// </summary>
    /// <param name="request">The incoming connection request.</param>
    private void OnConnectionRequest(LiteConnectionRequest request)
    {
        if (!_isHost || _remotePeer is not null || !_canAcceptConnection())
        {
            request.Reject();
            return;
        }

        request.AcceptIfKey(_connectionKey);
    }

    /// <summary>
    /// Records the connected peer and notifies the session.
    /// </summary>
    /// <param name="peer">The connected peer.</param>
    private void OnPeerConnected(LiteNetPeer peer)
    {
        if (_remotePeer is not null && _remotePeer != peer)
        {
            peer.Disconnect();
            return;
        }

        _remotePeer = peer;
        Connected?.Invoke();
    }

    /// <summary>
    /// Clears the peer and notifies the session about its disconnect reason.
    /// </summary>
    /// <param name="peer">The disconnected peer.</param>
    /// <param name="disconnectInfo">The LiteNetLib disconnect details.</param>
    private void OnPeerDisconnected(LiteNetPeer peer, DisconnectInfo disconnectInfo)
    {
        if (peer != _remotePeer)
        {
            return;
        }

        _remotePeer = null;
        Disconnected?.Invoke(disconnectInfo.Reason.ToString());
    }

    /// <summary>
    /// Copies and forwards one reliable ordered application packet.
    /// </summary>
    /// <param name="peer">The sending peer.</param>
    /// <param name="reader">The packet reader.</param>
    /// <param name="deliveryMethod">The packet delivery method.</param>
    private void OnNetworkReceive(
        LiteNetPeer peer,
        NetPacketReader reader,
        DeliveryMethod deliveryMethod)
    {
        if (peer == _remotePeer && deliveryMethod == DeliveryMethod.ReliableOrdered)
        {
            PacketReceived?.Invoke(reader.GetRemainingBytes());
        }
    }

    /// <summary>
    /// Answers compatible LAN discovery broadcasts while the host lobby accepts a client.
    /// </summary>
    /// <param name="remoteEndPoint">The endpoint searching for local games.</param>
    /// <param name="reader">The untrusted discovery payload.</param>
    /// <param name="messageType">The LiteNetLib unconnected-message kind.</param>
    private void OnNetworkReceiveUnconnected(
        IPEndPoint remoteEndPoint,
        NetPacketReader reader,
        UnconnectedMessageType messageType)
    {
        if (!_isHost ||
            messageType != UnconnectedMessageType.Broadcast ||
            !_canAcceptConnection() ||
            !LanDiscoveryProtocol.IsQuery(reader.GetRemainingBytes()))
        {
            return;
        }

        _networkManager.SendUnconnectedMessage(
            LanDiscoveryProtocol.CreateResponse(
                _advertisedHostName!,
                _lanDiscoveryId,
                _networkManager.LocalPort),
            remoteEndPoint);
    }

    /// <summary>
    /// Formats and forwards a socket error.
    /// </summary>
    /// <param name="endPoint">The affected endpoint.</param>
    /// <param name="error">The socket error.</param>
    private void OnNetworkError(System.Net.IPEndPoint endPoint, System.Net.Sockets.SocketError error) =>
        NetworkError?.Invoke($"UDP error for {endPoint}: {error}");
}
