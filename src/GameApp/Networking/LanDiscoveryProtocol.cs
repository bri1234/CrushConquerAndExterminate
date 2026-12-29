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

using System.Buffers.Binary;
using System.Net;
using System.Text;

namespace GameApp.Networking;

/// <summary>
/// Encodes and validates the small unconnected packets used for local-game discovery.
/// </summary>
internal static class LanDiscoveryProtocol
{
    private const byte QueryMessageType = 1;
    private const byte ResponseMessageType = 2;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>Gets the discovery protocol marker including its compatibility version.</summary>
    private static ReadOnlySpan<byte> Magic => "CCE-LAN-1"u8;

    /// <summary>
    /// Creates the fixed packet sent as a local-network broadcast.
    /// </summary>
    /// <returns>The discovery query.</returns>
    internal static byte[] CreateQuery()
    {
        byte[] packet = new byte[Magic.Length + 1];
        Magic.CopyTo(packet);
        packet[^1] = QueryMessageType;
        return packet;
    }

    /// <summary>
    /// Determines whether an untrusted packet is a complete compatible discovery query.
    /// </summary>
    /// <param name="packet">The received packet.</param>
    /// <returns>Whether the packet is a query this version understands.</returns>
    internal static bool IsQuery(ReadOnlySpan<byte> packet) =>
        packet.Length == Magic.Length + 1 &&
        packet[..Magic.Length].SequenceEqual(Magic) &&
        packet[^1] == QueryMessageType;

    /// <summary>
    /// Creates a response advertising one open host lobby.
    /// </summary>
    /// <param name="hostName">The validated local player name.</param>
    /// <param name="discoveryId">The host session's LAN discovery identifier.</param>
    /// <param name="port">The hosted game's UDP port.</param>
    /// <returns>The encoded response.</returns>
    internal static byte[] CreateResponse(string hostName, Guid discoveryId, int port)
    {
        if (!LockstepNetworkProtocol.IsValidPlayerName(hostName))
        {
            throw new ArgumentException("The host name is invalid.", nameof(hostName));
        }

        if (discoveryId == Guid.Empty)
        {
            throw new ArgumentException("The discovery identifier cannot be empty.", nameof(discoveryId));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, ushort.MaxValue);
        byte[] name = StrictUtf8.GetBytes(hostName);
        if (name.Length > byte.MaxValue)
        {
            throw new ArgumentException("The encoded host name is too long.", nameof(hostName));
        }

        byte[] packet = new byte[Magic.Length + 20 + name.Length];
        Magic.CopyTo(packet);
        int offset = Magic.Length;
        packet[offset++] = ResponseMessageType;
        discoveryId.TryWriteBytes(packet.AsSpan(offset, 16));
        offset += 16;
        BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(offset, 2), (ushort)port);
        offset += 2;
        packet[offset++] = (byte)name.Length;
        name.CopyTo(packet, offset);
        return packet;
    }

    /// <summary>
    /// Validates and decodes an untrusted host response.
    /// </summary>
    /// <param name="packet">The received packet.</param>
    /// <param name="address">The address from which the packet arrived.</param>
    /// <param name="host">Receives the discovered host when the packet is valid.</param>
    /// <returns>Whether the packet contained a complete compatible response.</returns>
    internal static bool TryReadResponse(
        ReadOnlySpan<byte> packet,
        IPAddress address,
        out LanGameHost? host)
    {
        ArgumentNullException.ThrowIfNull(address);
        host = null;
        int headerLength = Magic.Length + 20;
        if (packet.Length < headerLength ||
            !packet[..Magic.Length].SequenceEqual(Magic))
        {
            return false;
        }

        int offset = Magic.Length;
        if (packet[offset++] != ResponseMessageType)
        {
            return false;
        }

        Guid discoveryId = new(packet.Slice(offset, 16));
        offset += 16;
        int port = BinaryPrimitives.ReadUInt16LittleEndian(packet.Slice(offset, 2));
        offset += 2;
        int nameLength = packet[offset++];
        if (discoveryId == Guid.Empty ||
            port == 0 ||
            nameLength == 0 ||
            packet.Length != offset + nameLength)
        {
            return false;
        }

        string hostName;
        try
        {
            hostName = StrictUtf8.GetString(packet.Slice(offset, nameLength));
        }
        catch (DecoderFallbackException)
        {
            return false;
        }

        if (!LockstepNetworkProtocol.IsValidPlayerName(hostName))
        {
            return false;
        }

        host = new LanGameHost(hostName, discoveryId, address, port);
        return true;
    }
}
