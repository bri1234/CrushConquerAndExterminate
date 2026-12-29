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

using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies that a headless match can be played under the visibility rules of a real one.
/// </summary>
/// <remarks>
/// Half of the computer-player contract only exists behind fog: the deferred answers of the
/// spatial queries, a remembered rather than currently seen enemy, an unexplored route. A
/// headless run is where those are exercised, so a headless run that is always fully lit leaves
/// them untested no matter how many fixtures are written against it.
/// </remarks>
public sealed class HeadlessFogOfWarTests
{
    /// <summary>Verifies that a run without a stated rule stays fully visible.</summary>
    [Fact]
    public void AMatchWithoutAStatedRuleIsFullyVisible()
    {
        HeadlessMatch match = CreateMatch(MultiplayerFogOfWarMode.Off);
        AiWorldView world = CreateWorldView(match);

        Assert.Equal(MultiplayerFogOfWarMode.Off, world.FogOfWarMode);
        Assert.Equal(FogOfWarTileState.Visible, world.MapView.GetVisibility(40, 40));
        Assert.Equal(MultiplayerFogOfWarMode.Off, match.CreateResult().Metadata.FogOfWarMode);
    }

    /// <summary>
    /// Verifies that a fogged run reaches the deferred answers of the spatial queries.
    /// </summary>
    /// <remarks>
    /// <see cref="AiBuildingPlacementStatus.Unknown"/> is a fog rule rather than a refusal: the
    /// query will not reveal whether an unexplored tile hides an oil source. A computer player
    /// has to defer such a candidate instead of rejecting it, and this is the run in which that
    /// distinction can be observed at all.
    /// </remarks>
    [Theory]
    [InlineData(MultiplayerFogOfWarMode.Explored)]
    [InlineData(MultiplayerFogOfWarMode.LineOfSight)]
    public void AFoggedMatchReachesTheDeferredSpatialAnswers(MultiplayerFogOfWarMode mode)
    {
        HeadlessMatch match = CreateMatch(mode);
        AiWorldView world = CreateWorldView(match);

        Assert.Equal(mode, world.FogOfWarMode);
        Assert.Equal(FogOfWarTileState.Unexplored, world.MapView.GetVisibility(40, 40));
        Assert.Equal(
            AiBuildingPlacementStatus.Unknown,
            world.Spatial.EvaluateBuildingPlacement(
                PowerStationDefinitionId,
                CellPosition(40, 40)));
        Assert.Equal(mode, match.CreateResult().Metadata.FogOfWarMode);
    }

    /// <summary>Verifies that the visibility rule is rejected rather than silently corrected.</summary>
    [Fact]
    public void AnUndefinedVisibilityRuleIsRejected() =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CreateSetup((MultiplayerFogOfWarMode)99));

    /// <summary>The Remnants power station, used as an ordinary placement candidate.</summary>
    private const int PowerStationDefinitionId = 84;

    /// <summary>Creates a two-player match played under one visibility rule.</summary>
    /// <param name="mode">The visibility rule of the run.</param>
    /// <returns>The prepared match.</returns>
    private static HeadlessMatch CreateMatch(MultiplayerFogOfWarMode mode) =>
        HeadlessMatch.Create(CreateSetup(mode));

    /// <summary>Creates the setup of a plain two-player match under one visibility rule.</summary>
    /// <param name="mode">The visibility rule of the run.</param>
    /// <returns>The prepared setup.</returns>
    private static HeadlessMatchSetup CreateSetup(MultiplayerFogOfWarMode mode)
    {
        var level = new GameLevel(new GameMap(80, 80));
        level.AddStartPosition(new StartPosition { PosX = 320, PosY = 320 });
        level.AddStartPosition(new StartPosition { PosX = 2200, PosY = 2200 });
        return new HeadlessMatchSetup(
            level,
            [
                new HeadlessPlayerSetup(1, GameSpriteFaction.Remnants, teamId: 1),
                new HeadlessPlayerSetup(2, GameSpriteFaction.Ashborn, teamId: 2),
            ])
        {
            RandomSeed = 1234,
            FogOfWarMode = mode,
        };
    }

    /// <summary>Collects the decision view of the first player.</summary>
    /// <param name="match">The prepared match.</param>
    /// <returns>The world view of player one.</returns>
    private static AiWorldView CreateWorldView(HeadlessMatch match) =>
        AiTestScenario.CreateWorldView(match.State, playerId: 1);

    /// <summary>Converts one cell to its exact world position.</summary>
    /// <param name="column">The zero-based cell column.</param>
    /// <param name="row">The zero-based cell row.</param>
    /// <returns>The cell's world position.</returns>
    private static FixedVector2 CellPosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels,
            row * MapTile.HeightInPixels);
}
