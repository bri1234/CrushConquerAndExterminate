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
using System.Security.Cryptography;

namespace GameCoreLib.Multiplayer;

/// <summary>
/// Calculates stable hashes over canonical deterministic game state snapshots.
/// </summary>
public static class GameStateHasher
{
    /// <summary>
    /// Calculates a compact SHA-256-derived hash for a complete game state.
    /// </summary>
    /// <param name="state">The state to hash.</param>
    /// <returns>The first 64 bits of the SHA-256 digest.</returns>
    public static ulong Compute(LockstepGameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return ComputeFromSnapshot(GameStateSnapshotCodec.Serialize(state));
    }

    /// <summary>
    /// Calculates the hash of an already serialized canonical snapshot.
    /// </summary>
    /// <param name="snapshot">The canonical snapshot bytes.</param>
    /// <returns>The first 64 bits of the SHA-256 digest.</returns>
    /// <remarks>
    /// A caller that keeps the snapshot for recovery uses this overload so that the state is
    /// serialized once instead of once for the hash and once for the stored copy.
    /// </remarks>
    public static ulong ComputeFromSnapshot(ReadOnlySpan<byte> snapshot)
    {
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(snapshot, digest);
        return BinaryPrimitives.ReadUInt64LittleEndian(digest);
    }
}
