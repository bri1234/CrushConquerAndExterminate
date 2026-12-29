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

/// <summary>Verifies muzzle positions for firing animations.</summary>
public sealed class MuzzleCatalogTests
{
    /// <summary>The Plasma Fortress, whose dome carries two barrels.</summary>
    private const int PlasmaFortressDefinitionId = 69;

    /// <summary>The Remnants Behemoth, whose rocket pod sits in the second channel.</summary>
    private const int BehemothDefinitionId = 57;

    /// <summary>The Remnants machine gunner, a single-barrelled infantry unit.</summary>
    private const int GunnerDefinitionId = 6;

    /// <summary>
    /// Reports both barrels of a twin-barrelled turret in every direction it can aim at.
    /// </summary>
    [Fact]
    public void ATwinBarrelledTurretHasTwoMuzzlesInEveryDirection()
    {
        for (int direction = 0; direction < MuzzleCatalog.DirectionCount; direction++)
        {
            IReadOnlyList<MuzzleOffset> muzzles = MuzzleCatalog.GetMuzzles(
                PlasmaFortressDefinitionId,
                channelIndex: 0,
                aimAngle: (byte)(direction * 16),
                groupIndex: 0);

            Assert.Equal(2, muzzles.Count);
            Assert.NotEqual(muzzles[0], muzzles[1]);
        }
    }

    /// <summary>
    /// Turns the barrels with the turret instead of keeping one fixed offset.
    /// </summary>
    [Fact]
    public void MuzzlesFollowTheAimDirection()
    {
        MuzzleOffset north = MuzzleCatalog
            .GetMuzzles(PlasmaFortressDefinitionId, 0, aimAngle: 0x00, groupIndex: 0)[0];
        MuzzleOffset east = MuzzleCatalog
            .GetMuzzles(PlasmaFortressDefinitionId, 0, aimAngle: 0x40, groupIndex: 0)[0];
        MuzzleOffset west = MuzzleCatalog
            .GetMuzzles(PlasmaFortressDefinitionId, 0, aimAngle: 0xC0, groupIndex: 0)[0];

        Assert.True(north.YInPixels < 0, "The northward barrel points up the screen.");
        Assert.True(east.XInPixels > 0, "The eastward barrel points right.");
        Assert.True(west.XInPixels < 0, "The westward barrel points left.");
    }

    /// <summary>
    /// Keeps a channel without a weapon out of the table, and reports nothing for it.
    /// </summary>
    [Fact]
    public void AChannelWithoutAWeaponHasNoMuzzles()
    {
        Assert.NotEmpty(MuzzleCatalog.GetMuzzles(GunnerDefinitionId, 0, 0x00, 0));
        Assert.Empty(MuzzleCatalog.GetMuzzles(GunnerDefinitionId, 1, 0x00, 0));
    }

    /// <summary>
    /// Places the second attack channel of a unit on its own pair of tubes.
    /// </summary>
    [Fact]
    public void ASecondAttackChannelHasItsOwnMuzzles()
    {
        IReadOnlyList<MuzzleOffset> gun = MuzzleCatalog
            .GetMuzzles(BehemothDefinitionId, 0, aimAngle: 0x40, groupIndex: 0);
        IReadOnlyList<MuzzleOffset> pod = MuzzleCatalog
            .GetMuzzles(BehemothDefinitionId, 1, aimAngle: 0x40, groupIndex: 0);

        Assert.Single(gun);
        Assert.Equal(2, pod.Count);
        Assert.DoesNotContain(gun[0], pod);
    }

    /// <summary>
    /// Walks through the tubes of a launcher and comes back to the first one.
    /// </summary>
    [Fact]
    public void MuzzleGroupsRepeatAfterAFullCycle()
    {
        const int rocketOrganDefinitionId = 55;
        var seen = new List<IReadOnlyList<MuzzleOffset>>();
        for (int groupIndex = 0; groupIndex < 6; groupIndex++)
        {
            seen.Add(MuzzleCatalog.GetMuzzles(
                rocketOrganDefinitionId,
                channelIndex: 0,
                aimAngle: 0x40,
                groupIndex));
        }

        Assert.Equal(3, seen.Take(3).Distinct().Count());
        Assert.Equal(seen[0], seen[3]);
        Assert.Equal(seen[1], seen[4]);
        Assert.Equal(seen[2], seen[5]);
    }

    /// <summary>
    /// Reports the length, the native speed and the single shot of an infantry firing animation.
    /// </summary>
    [Fact]
    public void AnInfantryAnimationUsesItsOwnSpeed()
    {
        FiringAnimation? animation = MuzzleCatalog.GetFiringAnimation(GunnerDefinitionId, 0);

        Assert.Equal(new FiringAnimation(2, 0x2AAAAAu * 512, 1), animation);
    }

    /// <summary>
    /// Takes the mount's firing rate for a turret and counts every tube of the channel.
    /// </summary>
    [Fact]
    public void ATurretAnimationUsesTheMountRateAndCountsEveryTube()
    {
        FiringAnimation? gun = MuzzleCatalog.GetFiringAnimation(BehemothDefinitionId, 0);
        FiringAnimation? pod = MuzzleCatalog.GetFiringAnimation(BehemothDefinitionId, 1);

        Assert.Equal(new FiringAnimation(9, 0x4AAAAA00, 3), gun);
        Assert.Equal(new FiringAnimation(9, 0x4AAAAA00, 2), pod);
    }

    /// <summary>
    /// Reports no animation for a channel without a weapon.
    /// </summary>
    [Fact]
    public void AChannelWithoutAWeaponHasNoAnimation()
    {
        Assert.Null(MuzzleCatalog.GetFiringAnimation(GunnerDefinitionId, 1));
    }

    /// <summary>
    /// Reports an animation with shots for a modular weapon on its own faction's chassis only.
    /// </summary>
    [Fact]
    public void APrototypeWeaponHasAnAnimationOnlyOnAFittingChassis()
    {
        Assert.Null(MuzzleCatalog.GetPrototypeFiringAnimation(133, 13));
        FiringAnimation animation = Assert.NotNull(MuzzleCatalog.GetPrototypeFiringAnimation(134, 13));
        Assert.True(animation.FrameCount > 0);
        Assert.True(animation.ShotCount > 0);
    }

    /// <summary>
    /// Rejects a negative group position instead of wrapping it into the table.
    /// </summary>
    [Fact]
    public void ANegativeGroupIndexIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MuzzleCatalog.GetMuzzles(PlasmaFortressDefinitionId, 0, 0x00, groupIndex: -1));
    }
}
