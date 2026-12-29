/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameCoreLib.Numerics;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies how Helium detects recent hits and unit velocities between two decisions.</summary>
public sealed class DamageMemoryTests
{
    private static readonly Guid UnitId = Guid.NewGuid();

    /// <summary>Counts a hit-point loss as a hit for four seconds.</summary>
    [Fact]
    public void AHitPointLossCountsAsRecentForFourSeconds()
    {
        var memory = new DamageMemory();
        memory.Update([(UnitId, FixedVector2.FromPixels(0, 0), 500)], currentTick: 100);
        Assert.False(memory.WasRecentlyHit(UnitId, 100));

        memory.Update([(UnitId, FixedVector2.FromPixels(0, 0), 450)], currentTick: 110);

        Assert.True(memory.WasRecentlyHit(UnitId, 110));
        Assert.True(memory.WasRecentlyHit(UnitId, 110 + DamageMemory.RecentHitTicks));
        Assert.False(memory.WasRecentlyHit(UnitId, 111 + DamageMemory.RecentHitTicks));
    }

    /// <summary>Does not count healing as a hit.</summary>
    [Fact]
    public void RepairIsNoHit()
    {
        var memory = new DamageMemory();
        memory.Update([(UnitId, FixedVector2.FromPixels(0, 0), 450)], currentTick: 100);
        memory.Update([(UnitId, FixedVector2.FromPixels(0, 0), 500)], currentTick: 110);

        Assert.False(memory.WasRecentlyHit(UnitId, 110));
    }

    /// <summary>Measures velocity in world units per 30 Hz step, 8192 per tile at 30 steps per second.</summary>
    [Fact]
    public void VelocityUsesTheUnitOfTheOriginal()
    {
        var memory = new DamageMemory();
        memory.Update([(UnitId, FixedVector2.FromPixels(100, 100), 500)], currentTick: 0);
        Assert.Equal(default, memory.GetVelocity(UnitId));

        // One tile to the east and half a tile to the north in one second.
        memory.Update([(UnitId, FixedVector2.FromPixels(132, 84), 500)], currentTick: 20);

        Assert.Equal(new Velocity(8192 / 30, -4096 / 30), memory.GetVelocity(UnitId));
    }

    /// <summary>Forgets an object once it is no longer on the map.</summary>
    [Fact]
    public void AVanishedObjectIsForgotten()
    {
        var memory = new DamageMemory();
        memory.Update([(UnitId, FixedVector2.FromPixels(0, 0), 500)], currentTick: 0);
        memory.Update([(UnitId, FixedVector2.FromPixels(0, 0), 400)], currentTick: 10);
        memory.Update([], currentTick: 20);
        memory.Update([(UnitId, FixedVector2.FromPixels(64, 0), 400)], currentTick: 30);

        Assert.False(memory.WasRecentlyHit(UnitId, 30));
        Assert.Equal(default, memory.GetVelocity(UnitId));
    }
}
