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

using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameHeadlessApp.Tests;

/// <summary>Verifies deterministic match execution and result classification.</summary>
public sealed class HeadlessMatchRunnerTests
{
    /// <summary>Verifies that implicit start positions are shuffled reproducibly from the seed.</summary>
    [Fact]
    public void StartPositionsAreShuffledReproducibly()
    {
        GameLevel level = CreateLevel();
        HeadlessCommandLineOptions firstOptions = ParseOptions(seed: 4711);
        HeadlessCommandLineOptions secondOptions = ParseOptions(seed: 4711);

        IReadOnlyDictionary<int, int> first =
            HeadlessMatchRunner.ResolveStartPositionIndices(level, firstOptions);
        IReadOnlyDictionary<int, int> second =
            HeadlessMatchRunner.ResolveStartPositionIndices(level, secondOptions);

        Assert.Equal(first.OrderBy(entry => entry.Key), second.OrderBy(entry => entry.Key));
        Assert.NotEqual([0, 1], first.OrderBy(entry => entry.Key).Select(entry => entry.Value));
    }

    /// <summary>Verifies that an undecided run returns its dedicated non-success exit code.</summary>
    [Fact]
    public void TickLimitProducesUndecidedResult()
    {
        HeadlessMatch match = CreatePassiveMatch();

        HeadlessMatchResult result = HeadlessMatchRunner.RunPreparedMatch(
            match,
            maximumTicks: 3,
            reportIntervalTicks: 1);

        Assert.Equal(HeadlessMatchOutcome.Undecided, result.Outcome);
        Assert.Equal(3, result.CompletedTicks);
        Assert.Equal(HeadlessExitCode.Undecided, HeadlessExitCode.FromResult(result));
        Assert.Null(result.WinningTeamId);
        Assert.Contains("\"outcome\":\"undecided\"", HeadlessResultJson.Serialize(result));
    }

    /// <summary>Verifies that a decided run remains a successful process result.</summary>
    [Fact]
    public void DecisionProducesSuccessfulResult()
    {
        HeadlessMatch match = CreatePassiveMatch();
        match.State.Map.RemoveEntities(entity => entity.OwnerId == 2);

        HeadlessMatchResult result = HeadlessMatchRunner.RunPreparedMatch(
            match,
            maximumTicks: 3,
            reportIntervalTicks: 1);

        Assert.Equal(HeadlessMatchOutcome.Decided, result.Outcome);
        Assert.Equal(HeadlessExitCode.Decided, HeadlessExitCode.FromResult(result));
        Assert.Equal(1, result.WinningTeamId);
        Assert.Equal([1], result.WinningPlayerIds);
    }

    /// <summary>Verifies that the JSON report carries the score table and the rerun data.</summary>
    [Fact]
    public void JsonReportContainsStatisticsAndReproductionMetadata()
    {
        // What the counters report is covered where the simulation can be driven directly; this
        // verifies that the CLI hands the whole score table and the rerun data to a caller.
        string json = HeadlessResultJson.Serialize(HeadlessMatchRunner.RunPreparedMatch(
            CreatePassiveMatch(),
            maximumTicks: 2,
            reportIntervalTicks: 1));

        Assert.Contains("\"kills\":0", json, StringComparison.Ordinal);
        Assert.Contains("\"losses\":0", json, StringComparison.Ordinal);
        Assert.Contains("\"crushedLosses\":0", json, StringComparison.Ordinal);
        Assert.Contains("\"metadata\":{", json, StringComparison.Ordinal);
        Assert.Contains("\"mapHash\":", json, StringComparison.Ordinal);
        Assert.Contains("\"randomSeed\":0", json, StringComparison.Ordinal);
        Assert.Contains("\"startPositionIndex\":0", json, StringComparison.Ordinal);
        Assert.Contains("\"aiFactoryId\":null", json, StringComparison.Ordinal);
    }

    /// <summary>Creates a passive match that cannot change without test intervention.</summary>
    /// <returns>The prepared match.</returns>
    private static HeadlessMatch CreatePassiveMatch() =>
        HeadlessMatch.Create(new HeadlessMatchSetup(
            CreateLevel(),
            [
                new HeadlessPlayerSetup(
                    1,
                    GameSpriteFaction.Remnants,
                    teamId: 1,
                    aiSelection: null),
                new HeadlessPlayerSetup(
                    2,
                    GameSpriteFaction.Ashborn,
                    teamId: 2,
                    aiSelection: null),
            ]));

    /// <summary>Creates a level with all multiplayer start positions.</summary>
    /// <returns>The prepared level.</returns>
    private static GameLevel CreateLevel()
    {
        var level = new GameLevel(new GameMap(100, 100));
        for (int index = 0; index < GameCoreLib.GameRules.MaximumPlayerCount; index++)
        {
            level.AddStartPosition(new StartPosition
            {
                PosX = 320 + index * 320,
                PosY = 320,
            });
        }

        return level;
    }

    /// <summary>Parses a reproducible default two-player setup.</summary>
    /// <param name="seed">The requested match seed.</param>
    /// <returns>The parsed options.</returns>
    private static HeadlessCommandLineOptions ParseOptions(int seed) =>
        HeadlessCommandLineOptions.Parse(
            ["--kknd2-dir", "/unused/kknd2", "--seed", seed.ToString()]);
}
