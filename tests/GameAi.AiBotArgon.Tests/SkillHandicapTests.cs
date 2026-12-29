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

using GameAi.AiBotArgon.Managers.Strategy;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer.Lobby;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies that the skill levels below Extreme leave out routes, upgrades, army units and tankers.</summary>
public sealed class SkillHandicapTests
{
    /// <summary>Preserves the existing strategic limits while reading them from the deployed JSON file.</summary>
    [Theory]
    [InlineData(MultiplayerAiSkill.Minimal, 1, 2, 15, 1, 15)]
    [InlineData(MultiplayerAiSkill.Low, 1, 2, 15, 1, 10)]
    [InlineData(MultiplayerAiSkill.Normal, 1, 3, 30, 1, 0)]
    [InlineData(MultiplayerAiSkill.High, 2, 3, 30, 2, 0)]
    [InlineData(MultiplayerAiSkill.Extreme, 999999, 5, 90, 999999, 0)]
    public void JsonPreservesStrategicLimits(MultiplayerAiSkill skill, int routes, int upgrades, int army,
        int tankers, int attackMinutes)
    {
        Assert.Equal(new SkillHandicap(routes, upgrades, army, tankers,
            attackMinutes * 60 * GameCoreLib.GameRules.TicksPerSecond), SkillHandicap.For(skill));
    }

    /// <summary>Rejects impossible strategic levels and overflowing attack deadlines before a match starts.</summary>
    [Theory]
    [InlineData(6, 0)]
    [InlineData(3, -1)]
    [InlineData(3, int.MaxValue)]
    public void InvalidStrategicLimitsAreRejected(int upgrade, int attackMinutes)
    {
        var settings = new ArgonSkillSettings
        {
            ThinkMs = 1000, Commands = 8, CostPercent = 100, TimePercent = 100,
            MaxOilRoutes = 1, MaxUpgradeLevel = upgrade, MaxArmyUnits = 30,
            MaxTankersPerRoute = 1, EarliestAttackMinutes = attackMinutes,
        };

        Assert.Throws<InvalidDataException>(settings.Validate);
    }

    /// <summary>
    /// Extreme has no handicap, and every lower level allows at most the routes, the upgrade level, the army and the
    /// tankers of the level above it and attacks no earlier, and differs from it in at least one.
    /// </summary>
    [Fact]
    public void HandicapsGrowFromExtremeToMinimal()
    {
        MultiplayerAiSkill[] levels =
        [
            MultiplayerAiSkill.Extreme, MultiplayerAiSkill.High, MultiplayerAiSkill.Normal, MultiplayerAiSkill.Low,
            MultiplayerAiSkill.Minimal,
        ];

        Assert.Equal(SkillHandicap.None, SkillHandicap.For(MultiplayerAiSkill.Extreme));
        for (int index = 1; index < levels.Length; index++)
        {
            SkillHandicap upper = SkillHandicap.For(levels[index - 1]);
            SkillHandicap lower = SkillHandicap.For(levels[index]);
            Assert.True(lower.MaximumOilRoutes <= upper.MaximumOilRoutes, $"{levels[index]} allows more routes.");
            Assert.True(lower.MaximumUpgradeLevel <= upper.MaximumUpgradeLevel, $"{levels[index]} upgrades higher.");
            Assert.True(lower.MaximumArmyUnits <= upper.MaximumArmyUnits, $"{levels[index]} allows a larger army.");
            Assert.True(lower.MaximumTankersPerRoute <= upper.MaximumTankersPerRoute,
                $"{levels[index]} allows more tankers.");
            Assert.True(lower.EarliestAttackTicks >= upper.EarliestAttackTicks, $"{levels[index]} attacks earlier.");
            Assert.True(lower != upper, $"{levels[index]} plays like {levels[index - 1]}.");
        }
    }
}
