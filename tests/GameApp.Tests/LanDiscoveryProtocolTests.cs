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
using System.Diagnostics;
using GameApp.Networking;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies validation and round trips of untrusted LAN discovery packets.
/// </summary>
public sealed class LanDiscoveryProtocolTests
{
    /// <summary>Recognizes only the complete compatible query marker.</summary>
    [Fact]
    public void QueryRequiresExactCompatiblePacket()
    {
        byte[] query = LanDiscoveryProtocol.CreateQuery();

        Assert.True(LanDiscoveryProtocol.IsQuery(query));
        Assert.False(LanDiscoveryProtocol.IsQuery(query.AsSpan(0, query.Length - 1)));
        Assert.False(LanDiscoveryProtocol.IsQuery([.. query, 0]));

        query[0] ^= byte.MaxValue;
        Assert.False(LanDiscoveryProtocol.IsQuery(query));
    }

    /// <summary>Round-trips an advertised host name, address, and UDP port.</summary>
    [Fact]
    public void ResponseRoundTripsDiscoveredHost()
    {
        IPAddress address = IPAddress.Parse("192.168.7.12");
        Guid discoveryId = Guid.NewGuid();
        byte[] response = LanDiscoveryProtocol.CreateResponse("Local Host", discoveryId, 9050);

        bool valid = LanDiscoveryProtocol.TryReadResponse(response, address, out LanGameHost? host);

        Assert.True(valid);
        Assert.NotNull(host);
        Assert.Equal("Local Host", host.HostName);
        Assert.Equal(discoveryId, host.DiscoveryId);
        Assert.Equal(address, host.Address);
        Assert.Equal(9050, host.Port);
        Assert.Equal("192.168.7.12:9050", host.DisplayAddress);
    }

    /// <summary>Rejects truncated, extended, and invalidly encoded responses.</summary>
    [Fact]
    public void ResponseRejectsMalformedPackets()
    {
        byte[] response = LanDiscoveryProtocol.CreateResponse("Host", Guid.NewGuid(), 9050);
        byte[] invalidUtf8 = (byte[])response.Clone();
        invalidUtf8[^1] = 0xff;

        Assert.False(LanDiscoveryProtocol.TryReadResponse(
            response.AsSpan(0, response.Length - 1),
            IPAddress.Loopback,
            out _));
        Assert.False(LanDiscoveryProtocol.TryReadResponse(
            [.. response, 0],
            IPAddress.Loopback,
            out _));
        Assert.False(LanDiscoveryProtocol.TryReadResponse(
            invalidUtf8,
            IPAddress.Loopback,
            out _));
    }

    /// <summary>
    /// Finds an open LiteNetLib host through an actual local-network broadcast and response.
    /// </summary>
    [Fact]
    public void DiscoveryFindsOpenHost()
    {
        int port = ReserveUdpPort();
        using MultiplayerSession host = MultiplayerSession.StartHost(port, "Network Host");
        using var discovery = new LanGameDiscovery(port);
        Assert.True(discovery.Start());
        var timeout = Stopwatch.StartNew();

        while (discovery.Hosts.Count == 0 && timeout.Elapsed < TimeSpan.FromSeconds(5))
        {
            host.Update(TimeSpan.Zero);
            discovery.Update(TimeSpan.FromMilliseconds(10));
            Thread.Sleep(2);
        }

        LanGameHost found = Assert.Single(discovery.Hosts);
        Assert.Equal("Network Host", found.HostName);
        Assert.Equal(port, found.Port);
    }

    /// <summary>
    /// Reserves and releases an ephemeral UDP port for a discovery test host.
    /// </summary>
    /// <returns>The available UDP port.</returns>
    private static int ReserveUdpPort()
    {
        using var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.Client.LocalEndPoint!).Port;
    }
}
