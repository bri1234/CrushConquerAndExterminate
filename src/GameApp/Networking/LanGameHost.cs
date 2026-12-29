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

namespace GameApp.Networking;

/// <summary>
/// Describes one compatible multiplayer host discovered on the local network.
/// </summary>
internal sealed class LanGameHost
{
    /// <summary>Gets the player name advertised by the host.</summary>
    internal string HostName
    {
        get;
    }

    /// <summary>Gets the identifier shared by replies from all interfaces of one host session.</summary>
    internal Guid DiscoveryId
    {
        get;
    }

    /// <summary>Gets the address from which the discovery response arrived.</summary>
    internal IPAddress Address
    {
        get;
    }

    /// <summary>Gets the UDP port of the hosted game.</summary>
    internal int Port
    {
        get;
    }

    /// <summary>Gets the address and port formatted for display.</summary>
    internal string DisplayAddress => Address.AddressFamily == AddressFamily.InterNetworkV6
        ? $"[{Address}]:{Port}"
        : $"{Address}:{Port}";

    /// <summary>
    /// Creates a discovered-host description.
    /// </summary>
    /// <param name="hostName">The advertised player name.</param>
    /// <param name="discoveryId">The host session's LAN discovery identifier.</param>
    /// <param name="address">The responding network address.</param>
    /// <param name="port">The hosted game's UDP port.</param>
    internal LanGameHost(string hostName, Guid discoveryId, IPAddress address, int port)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hostName);
        if (discoveryId == Guid.Empty)
        {
            throw new ArgumentException("The discovery identifier cannot be empty.", nameof(discoveryId));
        }

        ArgumentNullException.ThrowIfNull(address);
        ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, ushort.MaxValue);

        HostName = hostName;
        DiscoveryId = discoveryId;
        Address = address;
        Port = port;
    }

    /// <summary>
    /// Determines whether this description belongs to the supplied host session.
    /// </summary>
    /// <param name="discoveryId">The discovery identifier to compare.</param>
    /// <returns>Whether the identifiers match.</returns>
    internal bool Matches(Guid discoveryId) => DiscoveryId == discoveryId;
}
