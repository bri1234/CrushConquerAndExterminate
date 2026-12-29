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

namespace GameCoreLib.Combat;

/// <summary>
/// Produces the reproducible random numbers of the combat simulation.
/// </summary>
public struct DeterministicRandom
{
    /// <summary>The state substituted for zero, which xorshift cannot leave.</summary>
    private const uint ZeroReplacement = 0x9E3779B9;

    private uint _state;

    /// <summary>Gets the current generator state, which is never zero.</summary>
    public readonly uint State => _state;

    /// <summary>
    /// Creates a generator from a raw state word.
    /// </summary>
    /// <param name="state">The state to continue from; zero starts a fresh stream.</param>
    public DeterministicRandom(uint state) => _state = state == 0 ? ZeroReplacement : state;

    /// <summary>
    /// Derives the start state of one entity's stream.
    /// </summary>
    /// <param name="matchSeed">The random seed of the running match.</param>
    /// <param name="entityId">The deterministic identifier of the entity.</param>
    /// <returns>A start state that is never zero.</returns>
    /// <remarks>
    /// The identifier bytes are folded with a multiplicative hash so that entities created
    /// in sequence, whose identifiers differ in few bits, still receive unrelated streams.
    /// </remarks>
    public static uint CreateSeed(int matchSeed, Guid entityId)
    {
        Span<byte> bytes = stackalloc byte[16];
        if (!entityId.TryWriteBytes(bytes))
        {
            throw new ArgumentException("The entity identifier could not be read.", nameof(entityId));
        }

        uint hash = unchecked((uint)matchSeed) ^ ZeroReplacement;
        foreach (byte value in bytes)
        {
            hash = unchecked((hash ^ value) * 16777619);
        }

        // One xorshift round spreads the low bits of the final multiply over the whole word.
        hash ^= hash << 13;
        hash ^= hash >> 17;
        hash ^= hash << 5;
        return hash == 0 ? ZeroReplacement : hash;
    }

    /// <summary>
    /// Advances the generator and returns the next state.
    /// </summary>
    /// <returns>The next non-zero state word.</returns>
    public uint Next()
    {
        _state ^= _state << 13;
        _state ^= _state >> 17;
        _state ^= _state << 5;
        return _state;
    }

    /// <summary>
    /// Returns a value uniformly distributed over a half-open range starting at zero.
    /// </summary>
    /// <param name="bound">The positive exclusive upper bound.</param>
    /// <returns>A value from zero through <paramref name="bound"/> minus one.</returns>
    /// <remarks>
    /// The multiply-shift form avoids the bias a modulo would introduce for bounds that do
    /// not divide the generator range.
    /// </remarks>
    public int NextBelow(int bound)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bound);
        return (int)((ulong)Next() * (ulong)bound >> 32);
    }

    /// <summary>
    /// Returns a value uniformly distributed over a range centred on zero.
    /// </summary>
    /// <param name="magnitude">The non-negative largest absolute value.</param>
    /// <returns>A value from minus <paramref name="magnitude"/> through it.</returns>
    public int NextSigned(int magnitude)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(magnitude);
        return magnitude == 0 ? 0 : NextBelow(2 * magnitude + 1) - magnitude;
    }

    /// <summary>
    /// Decides one event with a given chance in percent.
    /// </summary>
    /// <param name="chancePercent">The chance from zero through one hundred.</param>
    /// <returns>Whether the event occurs.</returns>
    public bool NextChance(int chancePercent)
    {
        if (chancePercent is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(chancePercent));
        }

        return NextBelow(100) < chancePercent;
    }
}
