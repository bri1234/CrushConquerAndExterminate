/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameCoreLib.Combat;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies combat profiles and the class-aware force comparison.</summary>
public sealed class ForceComparisonTests
{
    /// <summary>A unit that can only attack aircraft.</summary>
    private static readonly Effectiveness AntiAir = new(0, 0, 0, 0, 10);

    /// <summary>A unit that can only attack vehicles.</summary>
    private static readonly Effectiveness Rifle = new(0, 4, 0, 0, 0);

    /// <summary>Normalises the difference of two strengths to percent.</summary>
    /// <param name="own">The own damage against vehicles.</param>
    /// <param name="hostile">The hostile damage against vehicles.</param>
    /// <param name="expected">The expected balance.</param>
    [Theory]
    [InlineData(5, 5, 0)]
    [InlineData(3, 1, 40)]
    [InlineData(1, 3, -40)]
    public void BalanceNormalisesTheDifference(int own, int hostile, int expected)
    {
        Assert.Equal(expected, ForceComparison.Compare(
            Profile(new Effectiveness(0, own, 0, 0, 0)),
            Profile(new Effectiveness(0, hostile, 0, 0, 0)),
            100));
    }

    /// <summary>Ignores damage against classes the other side does not have.</summary>
    [Fact]
    public void ClassAwareBalanceIgnoresAbsentClasses()
    {
        CombatProfile tank = Profile(Rifle);

        Assert.Equal(0, ForceComparison.Compare(Profile(AntiAir, Rifle), tank, 100));
        Assert.Equal(-80, ForceComparison.Compare(Profile(AntiAir), tank, 100));
        Assert.Equal(28, ForceComparison.Compare(Profile(Rifle), tank, 50));
        Assert.Equal(100, ForceComparison.Compare(Profile(Rifle), new CombatProfile(), 100));
        Assert.Equal(-100, ForceComparison.Compare(new CombatProfile(), new CombatProfile(), 100));
    }

    /// <summary>Scales a hostile value above 100000 as <c>v / 100 · w</c>.</summary>
    [Fact]
    public void LargeHostileValuesAreScaledWithoutOverflow()
    {
        CombatProfile hostile = Profile(new Effectiveness(0, 100099, 0, 0, 0));
        CombatProfile own = Profile(new Effectiveness(0, 50000, 0, 0, 0));

        // 100099 / 100 · 50 = 50000, while 100099 · 50 / 100 would be 50049.
        Assert.Equal(0, ForceComparison.Compare(own, hostile, 50));
    }

    /// <summary>Lowers the enemy weight by ten percent per ally.</summary>
    /// <param name="allyCount">The number of allied players.</param>
    /// <param name="expected">The expected weight.</param>
    [Theory]
    [InlineData(0, 80)]
    [InlineData(2, 60)]
    [InlineData(9, 0)]
    public void EnemyWeightFallsWithAllies(int allyCount, int expected)
    {
        Assert.Equal(expected, ForceComparison.GetEnemyWeightPercent(allyCount));
    }

    /// <summary>Sums damage per class and hit points per hundred, rounded down per object.</summary>
    [Fact]
    public void ProfilesSumDamageAndRoundHitPointsPerObject()
    {
        var profile = new CombatProfile();
        profile.Add(new Effectiveness(1, 2, 3, 4, 5), DamageClass.Infantry, 150);
        profile.Add(new Effectiveness(10, 0, 0, 0, 0), DamageClass.Infantry, 150);
        profile.Add(Effectiveness.Unarmed, DamageClass.Building, 2000);

        Assert.Equal(12, profile.GetDamage(DamageClass.Infantry));
        Assert.Equal(6, profile.GetDamage(DamageClass.Aircraft));
        Assert.Equal(30, profile.DamageSum);
        Assert.Equal(2, profile.GetHitPoints(DamageClass.Infantry));
        Assert.Equal(20, profile.GetHitPoints(DamageClass.Building));
        Assert.Equal(22, profile.HitPointSum);
    }

    /// <summary>Scales the damage and the hit points of a profile each by their own maximum.</summary>
    [Fact]
    public void NormalisationScalesBothHalvesToTheirMaximum()
    {
        var profile = new CombatProfile();
        profile.Add(new Effectiveness(100, 50, 0, 0, 0), DamageClass.Vehicle, 900);

        CombatProfile normalized = profile.CreateNormalized();

        Assert.Equal(257, normalized.GetDamage(DamageClass.Infantry));
        Assert.Equal(129, normalized.GetDamage(DamageClass.Vehicle));
        Assert.Equal(1, normalized.GetDamage(DamageClass.Aircraft));
        Assert.Equal(257, normalized.GetHitPoints(DamageClass.Vehicle));
        Assert.Equal(26, normalized.GetHitPoints(DamageClass.Infantry));
        Assert.Equal(normalized.GetHitPoints(DamageClass.Vehicle) + (4 * 26), normalized.HitPointSum);
    }

    /// <summary>Creates a profile of objects with 100 hit points in the vehicle class.</summary>
    /// <param name="members">The effectiveness of each object.</param>
    /// <returns>The profile.</returns>
    private static CombatProfile Profile(params Effectiveness[] members)
    {
        var profile = new CombatProfile();
        foreach (Effectiveness member in members)
        {
            profile.Add(member, DamageClass.Vehicle, 100);
        }

        return profile;
    }
}
