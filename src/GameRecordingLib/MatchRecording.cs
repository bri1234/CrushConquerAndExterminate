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

using System.Globalization;
using System.Text.Json;
using GameCoreLib.Headless;
using GameRecordingLib.Records;

namespace GameRecordingLib;

/// <summary>
/// A recording read back from its directory, for analysis tools such as the review triggers.
/// </summary>
/// <remarks>
/// The small files and the line files are read at once; snapshots are read on demand because a
/// recording may hold many of them.
/// </remarks>
public sealed class MatchRecording
{
    /// <summary>
    /// Creates a recording from its already parsed parts.
    /// </summary>
    /// <param name="directory">The recording directory.</param>
    /// <param name="setup">The content of <c>setup.json</c>.</param>
    /// <param name="terrain">The content of <c>terrain.json</c>.</param>
    /// <param name="samples">The lines of <c>timeseries.jsonl</c>.</param>
    /// <param name="events">The lines of <c>events.jsonl</c>.</param>
    /// <param name="aiLines">The lines of <c>ai.jsonl</c>.</param>
    /// <param name="result">The content of <c>result.json</c>, when the recording was completed.</param>
    /// <param name="snapshotTicks">The ticks with a snapshot file.</param>
    private MatchRecording(string directory, SetupRecord setup, TerrainRecord terrain,
        IReadOnlyList<TimeSeriesSample> samples, IReadOnlyList<RecordedEvent> events, IReadOnlyList<AiLine> aiLines,
        HeadlessMatchResult? result, IReadOnlyList<int> snapshotTicks)
    {
        Directory = directory;
        Setup = setup;
        Terrain = terrain;
        Samples = samples;
        Events = events;
        AiLines = aiLines;
        Result = result;
        SnapshotTicks = snapshotTicks;
    }

    /// <summary>Gets the recording directory.</summary>
    public string Directory { get; }

    /// <summary>Gets the reproduction data of the match.</summary>
    public SetupRecord Setup { get; }

    /// <summary>Gets the static map and its analysis.</summary>
    public TerrainRecord Terrain { get; }

    /// <summary>Gets the time-series samples in tick order.</summary>
    public IReadOnlyList<TimeSeriesSample> Samples { get; }

    /// <summary>Gets the events in file order.</summary>
    public IReadOnlyList<RecordedEvent> Events { get; }

    /// <summary>Gets the decision and measurement lines of the computer players.</summary>
    public IReadOnlyList<AiLine> AiLines { get; }

    /// <summary>Gets the final result, or <see langword="null"/> when the recording was not completed.</summary>
    public HeadlessMatchResult? Result { get; }

    /// <summary>Gets the ticks that have a snapshot, in ascending order.</summary>
    public IReadOnlyList<int> SnapshotTicks { get; }

    /// <summary>Gets the last recorded tick.</summary>
    public int LastTick => Result?.CompletedTicks ?? (Samples.Count > 0 ? Samples[^1].Tick : 0);

    /// <summary>
    /// Reads a recording directory.
    /// </summary>
    /// <param name="directory">The directory written by a <see cref="MatchRecorder"/>.</param>
    /// <returns>The recording.</returns>
    /// <exception cref="InvalidDataException">The files are missing, damaged, or of another format version.</exception>
    public static MatchRecording Load(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        SetupRecord setup = ReadFile<SetupRecord>(directory, "setup.json");
        if (setup.FormatVersion != MatchRecorder.FormatVersion)
        {
            throw new InvalidDataException(
                $"The recording has format version {setup.FormatVersion}, but version {MatchRecorder.FormatVersion} " +
                "is required. Record the match again.");
        }

        string resultPath = Path.Combine(directory, "result.json");
        return new MatchRecording(
            directory,
            setup,
            ReadFile<TerrainRecord>(directory, "terrain.json"),
            ReadLines<TimeSeriesSample>(directory, "timeseries.jsonl"),
            ReadLines<RecordedEvent>(directory, "events.jsonl"),
            ReadLines<AiLine>(directory, "ai.jsonl"),
            File.Exists(resultPath) ? ReadFile<HeadlessMatchResult>(directory, "result.json") : null,
            FindSnapshotTicks(directory));
    }

    /// <summary>Reads the snapshot of one tick.</summary>
    /// <param name="tick">A tick from <see cref="SnapshotTicks"/>.</param>
    /// <returns>The snapshot.</returns>
    public MatchSnapshot ReadSnapshot(int tick) =>
        ReadFile<MatchSnapshot>(Path.Combine(Directory, "snapshots"), SnapshotFileName(tick));

    /// <summary>Gets the file name of the snapshot of one tick.</summary>
    /// <param name="tick">The snapshot tick.</param>
    /// <returns>The file name inside the <c>snapshots</c> directory.</returns>
    internal static string SnapshotFileName(int tick) => $"tick-{tick:D9}.json";

    /// <summary>Lists the ticks of the snapshot files.</summary>
    /// <param name="directory">The recording directory.</param>
    /// <returns>The snapshot ticks in ascending order.</returns>
    private static int[] FindSnapshotTicks(string directory)
    {
        string snapshots = Path.Combine(directory, "snapshots");
        if (!System.IO.Directory.Exists(snapshots))
        {
            return [];
        }

        return System.IO.Directory.GetFiles(snapshots, "tick-*.json")
            .Select(path => Path.GetFileNameWithoutExtension(path)["tick-".Length..])
            .Select(text => int.Parse(text, CultureInfo.InvariantCulture))
            .Order()
            .ToArray();
    }

    /// <summary>Reads one complete JSON file.</summary>
    /// <typeparam name="T">The record type of the file.</typeparam>
    /// <param name="directory">The directory of the file.</param>
    /// <param name="fileName">The file name.</param>
    /// <returns>The parsed record.</returns>
    private static T ReadFile<T>(string directory, string fileName)
    {
        string path = Path.Combine(directory, fileName);
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), RecordingJson.Options)
                ?? throw new InvalidDataException($"The recording file '{path}' is empty.");
        }
        catch (Exception exception) when (exception is JsonException or FileNotFoundException or
            DirectoryNotFoundException)
        {
            throw new InvalidDataException($"The recording file '{path}' cannot be read: {exception.Message}",
                exception);
        }
    }

    /// <summary>Reads every line of a JSON Lines file.</summary>
    /// <typeparam name="T">The record type of the lines.</typeparam>
    /// <param name="directory">The directory of the file.</param>
    /// <param name="fileName">The file name.</param>
    /// <returns>The parsed lines.</returns>
    private static T[] ReadLines<T>(string directory, string fileName)
    {
        string path = Path.Combine(directory, fileName);
        try
        {
            return File.ReadLines(path)
                .Where(line => !string.IsNullOrWhiteSpace(line))
                .Select(line => JsonSerializer.Deserialize<T>(line, RecordingJson.Options)
                    ?? throw new InvalidDataException($"The recording file '{path}' has an empty line."))
                .ToArray();
        }
        catch (Exception exception) when (exception is JsonException or FileNotFoundException or
            DirectoryNotFoundException)
        {
            throw new InvalidDataException($"The recording file '{path}' cannot be read: {exception.Message}",
                exception);
        }
    }
}
