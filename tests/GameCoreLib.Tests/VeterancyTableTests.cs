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
/// Verifies the veterancy and upgrade bonuses and the identifiers derived at run time.
/// </summary>
public sealed class VeterancyTableTests
{
    /// <summary>Applies both integer truncations before converting to simulation ticks.</summary>
    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(1, 2, 1)]
    [InlineData(5, 2, 2)]
    [InlineData(100, 0, 34)]
    [InlineData(100, 1, 29)]
    [InlineData(100, 2, 24)]
    [InlineData(105, 0, 35)]
    [InlineData(105, 1, 31)]
    [InlineData(105, 2, 25)]
    [InlineData(905, 2, 213)]
    public void OriginalDelayIsReducedBeforeConversion(int raw, int rank, int expected)
    {
        Assert.Equal(expected, VeterancyTables.GetOriginalDelayTicks(raw, rank));
    }

    /// <summary>Rejects invalid raw delays and ranks at the timing boundary.</summary>
    [Fact]
    public void OriginalDelayValidatesItsArguments()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => VeterancyTables.GetOriginalDelayTicks(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => VeterancyTables.GetOriginalDelayTicks(100, 3));
    }

    /// <summary>
    /// Grants no bonus at rank zero and rises with every rank.
    /// </summary>
    [Fact]
    public void BonusesRiseWithTheRank()
    {
        Assert.Equal(0, VeterancyTables.GetDamageBonusPercent(0));
        Assert.Equal(20, VeterancyTables.GetDamageBonusPercent(1));
        Assert.Equal(40, VeterancyTables.GetDamageBonusPercent(2));

        Assert.Equal(0, VeterancyTables.GetAccuracyBonusPercent(0));
        Assert.Equal(4, VeterancyTables.GetAccuracyBonusPercent(1));
        Assert.Equal(8, VeterancyTables.GetAccuracyBonusPercent(2));

        Assert.Equal(0, VeterancyTables.GetDelayReductionPercent(0));
        Assert.Equal(15, VeterancyTables.GetDelayReductionPercent(1));
        Assert.Equal(30, VeterancyTables.GetDelayReductionPercent(2));
    }

    /// <summary>
    /// Adds armour per upgrade level without ever reaching full immunity on its own.
    /// </summary>
    [Fact]
    public void ArmourUpgradesAddUpButDoNotImmunise()
    {
        Assert.Equal(0, VeterancyTables.GetArmorBonusPercent(0));
        Assert.Equal(30, VeterancyTables.GetArmorBonusPercent(VeterancyTables.MaximumArmorUpgradeLevel));

        for (int level = 1; level <= VeterancyTables.MaximumArmorUpgradeLevel; level++)
        {
            Assert.True(
                VeterancyTables.GetArmorBonusPercent(level) >
                VeterancyTables.GetArmorBonusPercent(level - 1));
            Assert.True(VeterancyTables.GetArmorBonusPercent(level) < VeterancyTables.MaximumArmorPercent);
        }
    }

    /// <summary>
    /// Shortens delays with the rank but never below a single tick.
    /// </summary>
    /// <remarks>
    /// The machine gunner's reload of thirty-four ticks is the reference case; a rank-two
    /// veteran reloads in twenty-four.
    /// </remarks>
    [Fact]
    public void DelaysShortenWithTheRank()
    {
        Assert.Equal(34, VeterancyTables.GetDelayTicks(34, 0));
        Assert.Equal(29, VeterancyTables.GetDelayTicks(34, 1));
        Assert.Equal(24, VeterancyTables.GetDelayTicks(34, 2));

        // Integer division floors the reduction away on very short delays, so a rank-two
        // veteran gains nothing below four ticks. The clamp only has to stop a zero.
        Assert.Equal(1, VeterancyTables.GetDelayTicks(1, 2));
        Assert.Equal(2, VeterancyTables.GetDelayTicks(2, 2));
        Assert.Equal(3, VeterancyTables.GetDelayTicks(4, 2));
    }

    /// <summary>
    /// Rejects ranks, levels, and delays outside their supported range.
    /// </summary>
    [Fact]
    public void ArgumentsAreValidated()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => VeterancyTables.GetDamageBonusPercent(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => VeterancyTables.GetAccuracyBonusPercent(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => VeterancyTables.GetArmorBonusPercent(6));
        Assert.Throws<ArgumentOutOfRangeException>(() => VeterancyTables.GetDelayTicks(0, 0));
    }

    /// <summary>
    /// Derives a stable, non-empty identifier for every child of one entity.
    /// </summary>
    [Fact]
    public void DerivedIdentifiersAreStableAndDistinct()
    {
        var parentId = new Guid("0f0e0d0c-0b0a-0908-0706-050403020100");

        Guid first = DeterministicEntityId.Derive(parentId, 0, DeterministicEntityId.ProjectileSalt);

        Assert.Equal(first, DeterministicEntityId.Derive(parentId, 0, DeterministicEntityId.ProjectileSalt));
        Assert.NotEqual(first, parentId);
        Assert.NotEqual(Guid.Empty, first);
        Assert.NotEqual(first, DeterministicEntityId.Derive(parentId, 1, DeterministicEntityId.ProjectileSalt));
        Assert.NotEqual(first, DeterministicEntityId.Derive(parentId, 0, DeterministicEntityId.EffectSalt));

        var identifiers = new HashSet<Guid>();
        for (uint sequence = 0; sequence < 4096; sequence++)
        {
            Assert.True(
                identifiers.Add(
                    DeterministicEntityId.Derive(parentId, sequence, DeterministicEntityId.ProjectileSalt)),
                $"Sequence {sequence} collided with an earlier identifier.");
        }
    }

    /// <summary>
    /// Rejects an empty parent, which would make the derived identifier unusable.
    /// </summary>
    [Fact]
    public void AnEmptyParentIdentifierIsRejected()
    {
        Assert.Throws<ArgumentException>(
            () => DeterministicEntityId.Derive(Guid.Empty, 0, DeterministicEntityId.ProjectileSalt));
    }
}
