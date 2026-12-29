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

using GameAi.AiBotHelium;
using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameHeadlessApp.Tests;

/// <summary>Verifies that Helium can be selected and hosted for a headless match.</summary>
public sealed class HeliumIntegrationTests
{
    /// <summary>Creates a Helium player through the catalog and advances through its first decision.</summary>
    [Fact]
    public void HeliumRunsInHeadlessMatch()
    {
        PlayerAiCatalog.Register(new HeliumPlayerAiFactory());

        Assert.Contains(PlayerAiCatalog.CreateOptions(), option =>
            option.Selection.FactoryId == HeliumPlayerAiFactory.FactoryId &&
            option.DisplayName == "Helium");

        var level = new GameLevel(new GameMap(100, 100));
        level.AddStartPosition(new StartPosition { PosX = 320, PosY = 320 });
        level.AddStartPosition(new StartPosition { PosX = 640, PosY = 320 });

        HeadlessMatch match = HeadlessMatch.Create(new HeadlessMatchSetup(level,
        [
            new HeadlessPlayerSetup(1, GameSpriteFaction.Remnants, teamId: 1,
                aiSelection: new PlayerAiSelection(HeliumPlayerAiFactory.FactoryId)),
            new HeadlessPlayerSetup(2, GameSpriteFaction.Ashborn, teamId: 2),
        ]));

        HeliumPlayerAi helium = Assert.IsType<HeliumPlayerAi>(Assert.Single(match.ComputerPlayers));
        Assert.Equal(1, helium.PlayerId);

        HeadlessMatchResult result = HeadlessMatchRunner.RunPreparedMatch(
            match,
            maximumTicks: helium.Profile.ThinkIntervalTicks + 1,
            reportIntervalTicks: 1);

        Assert.Empty(result.AiFailures);
        Assert.Empty(result.DisabledPlayerIds);
    }
}
