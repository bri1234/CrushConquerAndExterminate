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
using GameRecordingLib;
using GameCoreLib.Combat;

namespace GameHeadlessApp;

/// <summary>
/// Runs one configured headless match and reports what happens.
/// </summary>
internal static class HeadlessMatchRunner
{
    /// <summary>
    /// Loads the selected map, plays the match, and writes the outcome.
    /// </summary>
    /// <param name="options">The options of this run.</param>
    /// <returns>The final result, the recording directory, and the determinism check.</returns>
    internal static HeadlessRun Run(HeadlessCommandLineOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        HeadlessMapCatalog maps = HeadlessMapCatalog.Open(options.InstallationDirectory);
        (string mapName, GameLevel level) = maps.Load(options.MapName);
        HeadlessMatchSetup setup = CreateSetup(mapName, level, options.Players, options.StartPositionIndices,
            options.RandomSeed, HeadlessMatchRules.From(options));

        using MatchRecorder? recorder = options.RecordDirectory is null
            ? null
            : new MatchRecorder(new MatchRecorderOptions
            {
                OutputDirectory = options.RecordDirectory,
                SampleIntervalTicks = options.SampleIntervalTicks,
                SnapshotTicks = options.SnapshotTicks,
                Revision = RecordingRevision.TryDetect(),
            });
        StateHashSampler? sampler = recorder is null && options.VerifyDeterminism
            ? new StateHashSampler(options.SampleIntervalTicks)
            : null;
        HeadlessMatch match = HeadlessMatch.Create(setup, (IMatchObserver?)recorder ?? sampler);
        MatchProgressReporter? reporter = options.JsonOutput ? null : new MatchProgressReporter();
        reporter?.WriteMatchStart(mapName, level, options);

        HeadlessMatchResult result = RunPreparedMatch(
            match,
            options.MaximumTicks,
            options.ReportIntervalTicks,
            reporter);
        recorder?.Complete(match);

        DeterminismCheck? determinism = options.VerifyDeterminism
            ? VerifyDeterminism(setup, options, recorder?.StateHashes ?? sampler!.Hashes)
            : null;
        return new HeadlessRun(result, options.RecordDirectory, determinism);
    }

    /// <summary>
    /// Creates the setup of one match.
    /// </summary>
    /// <param name="mapName">The map name.</param>
    /// <param name="level">The imported map.</param>
    /// <param name="players">The participants.</param>
    /// <param name="startPositionIndices">Explicit start positions, or <see langword="null"/> for the seed shuffle.</param>
    /// <param name="seed">The match seed.</param>
    /// <param name="rules">The rules of the match.</param>
    /// <returns>The setup.</returns>
    internal static HeadlessMatchSetup CreateSetup(string mapName, GameLevel level,
        IReadOnlyList<HeadlessPlayerSetup> players, IReadOnlyDictionary<int, int>? startPositionIndices, int seed,
        HeadlessMatchRules rules) =>
        new(level, players)
        {
            MapName = mapName,
            RandomSeed = seed,
            Resources = rules.Resources,
            MaximumTechLevel = rules.MaximumTechLevel,
            VictoryMode = rules.VictoryMode,
            OilDeposits = rules.OilDeposits,
            FogOfWarMode = rules.FogOfWarMode,
            FlowFieldsEnabled = rules.FlowFieldsEnabled,
            CombatBalance = rules.CombatBalancePath is null
                ? CombatBalance.Default
                : CombatBalanceFile.Load(rules.CombatBalancePath),
            ResumeTicks = rules.ResumeTicks ?? [],
            StartPositionIndices = startPositionIndices ?? ShuffleStartPositions(level, players, seed),
        };

    /// <summary>
    /// Plays the same setup a second time and compares the state hashes with the first run.
    /// </summary>
    /// <param name="setup">The setup of the first run.</param>
    /// <param name="options">The tick limit and sample interval.</param>
    /// <param name="firstRun">The state hashes sampled during the first run.</param>
    /// <returns>The number of compared hashes and the first differing tick, if any.</returns>
    private static DeterminismCheck VerifyDeterminism(HeadlessMatchSetup setup, HeadlessCommandLineOptions options,
        IReadOnlyList<(int Tick, ulong Hash)> firstRun)
    {
        var replay = new StateHashSampler(options.SampleIntervalTicks);
        RunPreparedMatch(
            HeadlessMatch.Create(setup, replay),
            options.MaximumTicks,
            options.ReportIntervalTicks);
        int compared = firstRun.Select(sample => sample.Tick).Intersect(replay.Hashes.Select(sample => sample.Tick)).Count();
        return new DeterminismCheck(compared, StateHashSampler.FindFirstDifference(firstRun, replay.Hashes));
    }

    /// <summary>
    /// Plays one prepared match until it is decided or reaches its tick limit.
    /// </summary>
    /// <param name="match">The prepared match.</param>
    /// <param name="maximumTicks">The inclusive upper tick boundary.</param>
    /// <param name="reportIntervalTicks">The ticks between progress reports.</param>
    /// <param name="reporter">The optional human-readable reporter.</param>
    /// <returns>The final machine-readable match result.</returns>
    internal static HeadlessMatchResult RunPreparedMatch(
        HeadlessMatch match,
        int maximumTicks,
        int reportIntervalTicks,
        MatchProgressReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumTicks);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(reportIntervalTicks);

        // Nothing paces this loop: the match runs at whatever rate the processor sustains.
        while (!match.IsComplete && match.CurrentTick < maximumTicks)
        {
            match.AdvanceTick();
            if (match.CurrentTick % reportIntervalTicks == 0)
            {
                reporter?.WriteProgress(match);
            }
        }

        reporter?.WriteMatchResult(match);
        return match.CreateResult();
    }

    /// <summary>
    /// Resolves explicit start positions or creates a reproducible shuffled assignment.
    /// </summary>
    /// <param name="level">The selected level supplying candidate positions.</param>
    /// <param name="options">The players, seed, and optional explicit assignments.</param>
    /// <returns>The zero-based start-position index of every player.</returns>
    internal static IReadOnlyDictionary<int, int> ResolveStartPositionIndices(
        GameLevel level,
        HeadlessCommandLineOptions options)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(options);
        return options.StartPositionIndices ?? ShuffleStartPositions(level, options.Players, options.RandomSeed);
    }

    /// <summary>
    /// Creates a reproducible shuffled start-position assignment.
    /// </summary>
    /// <param name="level">The selected level supplying candidate positions.</param>
    /// <param name="players">The participants.</param>
    /// <param name="seed">The match seed.</param>
    /// <returns>The zero-based start-position index of every player.</returns>
    private static IReadOnlyDictionary<int, int> ShuffleStartPositions(GameLevel level,
        IReadOnlyList<HeadlessPlayerSetup> players, int seed)
    {
        if (level.StartPositions.Count < players.Count)
        {
            throw new InvalidOperationException(
                $"The level provides {level.StartPositions.Count} start positions for " +
                $"{players.Count} players.");
        }

        int[] indices = Enumerable.Range(0, level.StartPositions.Count).ToArray();
        uint state = unchecked((uint)seed) ^ 0x9E37_79B9u;
        if (state == 0)
        {
            state = 0xA341_316Cu;
        }

        for (int index = indices.Length - 1; index > 0; index--)
        {
            state = NextRandom(state);
            int other = (int)(state % (uint)(index + 1));
            (indices[index], indices[other]) = (indices[other], indices[index]);
        }

        return players
            .Select((player, index) => (player.PlayerId, PositionIndex: indices[index]))
            .ToDictionary(assignment => assignment.PlayerId, assignment => assignment.PositionIndex);
    }

    /// <summary>
    /// Advances one deterministic xorshift random state.
    /// </summary>
    /// <param name="state">The non-zero state to advance.</param>
    /// <returns>The next non-zero state.</returns>
    private static uint NextRandom(uint state)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return state;
    }

    /// <summary>
    /// Writes the map names available in the configured installation.
    /// </summary>
    /// <param name="options">The options naming the installation directory.</param>
    internal static void ListMaps(HeadlessCommandLineOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        HeadlessMapCatalog maps = HeadlessMapCatalog.Open(options.InstallationDirectory);
        foreach (string mapName in maps.MapNames)
        {
            Console.WriteLine(mapName);
        }
    }
}
