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

namespace GameCoreLib.Combat;

/// <summary>
/// Derives reproducible identifiers for entities that the simulation creates at run time.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Guid.NewGuid"/> must never reach the simulation: every peer of a lockstep
/// match has to arrive at the same identifier for the same projectile or effect, and the
/// identifier also seeds that entity's random stream.
/// </para>
/// <para>
/// The identifier is a hash of the parent, the sequence and the salt. An earlier version
/// combined them with XOR, which made the derivation linear: the effect of one produced unit
/// then equalled a sibling from the same production order whenever their copy numbers
/// differed by the salt, and a long-running order crashed the match.
/// </para>
/// </remarks>
public static class DeterministicEntityId
{
    /// <summary>Identifies an entity created as a transient visual effect.</summary>
    public const byte EffectSalt = 0x42;

    /// <summary>Identifies an entity created as a projectile.</summary>
    public const byte ProjectileSalt = 0x9D;

    /// <summary>Identifies an entity created as the bolt of a beam weapon.</summary>
    public const byte BeamSalt = 0x5C;

    /// <summary>Identifies an entity created as the jet of a flame weapon.</summary>
    public const byte FlameJetSalt = 0x71;

    /// <summary>Identifies an entity created as the ring of a wave weapon.</summary>
    public const byte WaveSalt = 0xA3;

    /// <summary>Identifies an entity created as a permanent ground mark.</summary>
    public const byte GroundDecalSalt = 0x2E;

    /// <summary>Identifies an impact crater a destroyed building leaves on a nearby tile.</summary>
    public const byte ImpactCraterSalt = 0xC3;

    /// <summary>Identifies a unit completed by a production order.</summary>
    public const byte ProducedUnitSalt = 0xA5;

    /// <summary>Identifies the free tanker that comes with a power station.</summary>
    public const byte TankerSalt = 0xB7;

    /// <summary>Identifies the namespace of the units a tech bunker releases.</summary>
    public const byte RewardSalt = 0xB6;

    /// <summary>
    /// Derives a child identifier from the entity that creates it.
    /// </summary>
    /// <param name="parentId">The non-empty identifier of the creating entity.</param>
    /// <param name="sequence">A counter that distinguishes children of the same parent.</param>
    /// <param name="salt">A constant that distinguishes the kinds of children.</param>
    /// <returns>A non-empty identifier that is stable across peers and replays.</returns>
    /// <remarks>
    /// A parent must not give two children that exist at the same time the same salt and the
    /// same sequence. Apart from that, two derived identifiers are equal only by a hash
    /// collision, which the 128 hash bits make practically impossible.
    /// </remarks>
    public static Guid Derive(Guid parentId, ulong sequence, byte salt)
    {
        if (parentId == Guid.Empty)
        {
            throw new ArgumentException("The parent identifier must not be empty.", nameof(parentId));
        }

        Span<byte> input = stackalloc byte[25];
        if (!parentId.TryWriteBytes(input))
        {
            throw new ArgumentException("The parent identifier could not be read.", nameof(parentId));
        }

        BinaryPrimitives.WriteUInt64LittleEndian(input[16..], sequence);
        input[24] = salt;

        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(input, hash);
        var derived = new Guid(hash[..16]);
        if (derived == Guid.Empty)
        {
            hash[1] ^= 0x01;
            derived = new Guid(hash[..16]);
        }

        return derived;
    }
}
