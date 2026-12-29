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

using GameCoreLib.Combat;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the distribution and reproducibility of the combat random streams.
/// </summary>
public sealed class DeterministicRandomTests
{
    /// <summary>The sample size used for the distribution checks.</summary>
    private const int SampleCount = 100_000;

    /// <summary>
    /// Repeats the same sequence for the same start state and never yields zero.
    /// </summary>
    [Fact]
    public void SameStateProducesSameSequence()
    {
        var first = new DeterministicRandom(12345);
        var second = new DeterministicRandom(12345);

        for (int index = 0; index < 1000; index++)
        {
            uint value = first.Next();
            Assert.NotEqual(0u, value);
            Assert.Equal(value, second.Next());
        }

        Assert.Equal(first.State, second.State);
    }

    /// <summary>
    /// Leaves the absorbing zero state, which xorshift could never escape.
    /// </summary>
    [Fact]
    public void ZeroStateIsReplaced()
    {
        var random = new DeterministicRandom(0);

        Assert.NotEqual(0u, random.State);
        Assert.NotEqual(0u, random.Next());
    }

    /// <summary>
    /// Fills every bucket of a bound that does not divide the generator range evenly.
    /// </summary>
    [Fact]
    public void NextBelowIsUniform()
    {
        const int bound = 100;
        var random = new DeterministicRandom(DeterministicRandom.CreateSeed(7, Guid.NewGuid()));
        int[] buckets = new int[bound];

        for (int index = 0; index < SampleCount; index++)
        {
            int value = random.NextBelow(bound);
            Assert.InRange(value, 0, bound - 1);
            buckets[value]++;
        }

        int expected = SampleCount / bound;
        int tolerance = expected / 5;
        Assert.All(buckets, count => Assert.InRange(count, expected - tolerance, expected + tolerance));
    }

    /// <summary>
    /// Covers the full symmetric range and stays centred on zero.
    /// </summary>
    [Fact]
    public void NextSignedIsSymmetric()
    {
        const int magnitude = 8;
        var random = new DeterministicRandom(DeterministicRandom.CreateSeed(11, Guid.NewGuid()));
        long total = 0;
        var seen = new HashSet<int>();

        for (int index = 0; index < SampleCount; index++)
        {
            int value = random.NextSigned(magnitude);
            Assert.InRange(value, -magnitude, magnitude);
            total += value;
            seen.Add(value);
        }

        Assert.Equal(2 * magnitude + 1, seen.Count);
        Assert.InRange(Math.Abs(total) / (double)SampleCount, 0.0, 0.05);

        Assert.Equal(0, new DeterministicRandom(1).NextSigned(0));
    }

    /// <summary>
    /// Treats a chance of zero and one hundred percent as certainties.
    /// </summary>
    [Fact]
    public void NextChanceHonoursItsBounds()
    {
        var random = new DeterministicRandom(DeterministicRandom.CreateSeed(3, Guid.NewGuid()));
        int hits = 0;

        for (int index = 0; index < SampleCount; index++)
        {
            Assert.False(random.NextChance(0));
            Assert.True(random.NextChance(100));
            if (random.NextChance(60))
            {
                hits++;
            }
        }

        Assert.InRange(hits / (double)SampleCount, 0.58, 0.62);
    }

    /// <summary>
    /// Rejects bounds and magnitudes outside their supported range.
    /// </summary>
    [Fact]
    public void ArgumentsAreValidated()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DeterministicRandom(1).NextBelow(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DeterministicRandom(1).NextSigned(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DeterministicRandom(1).NextChance(101));
    }

    /// <summary>
    /// Gives entities with neighbouring identifiers unrelated streams.
    /// </summary>
    /// <remarks>
    /// Derived identifiers differ in only a few bits, so a weak mixing function would hand
    /// two projectiles of the same volley almost the same sequence.
    /// </remarks>
    [Fact]
    public void NeighbouringIdentifiersProduceUnrelatedStreams()
    {
        var parentId = new Guid("11111111-2222-3333-4444-555555555555");
        var firstValues = new List<uint>();
        var secondValues = new List<uint>();

        for (uint sequence = 0; sequence < 64; sequence++)
        {
            Guid id = DeterministicEntityId.Derive(
                parentId,
                sequence,
                DeterministicEntityId.ProjectileSalt);
            var random = new DeterministicRandom(DeterministicRandom.CreateSeed(99, id));
            firstValues.Add(random.Next());
            secondValues.Add(random.Next());
        }

        Assert.Equal(firstValues.Count, firstValues.Distinct().Count());
        Assert.Equal(secondValues.Count, secondValues.Distinct().Count());
    }

    /// <summary>
    /// Separates matches: the same entity rolls differently under a different match seed.
    /// </summary>
    [Fact]
    public void MatchSeedSeparatesStreams()
    {
        var entityId = new Guid("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

        uint first = DeterministicRandom.CreateSeed(1, entityId);
        uint second = DeterministicRandom.CreateSeed(2, entityId);

        Assert.NotEqual(first, second);
        Assert.Equal(first, DeterministicRandom.CreateSeed(1, entityId));
    }
}
