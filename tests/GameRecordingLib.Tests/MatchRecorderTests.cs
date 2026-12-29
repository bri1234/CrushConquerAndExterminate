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

using System.Text.Json;
using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameRecordingLib.Tests;

/// <summary>Verifies the files a recorded match produces and that recording changes nothing.</summary>
public sealed class MatchRecorderTests : IDisposable
{
    private const int Ticks = 400;
    private const int SampleInterval = 100;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "cce-recording-" + Guid.NewGuid());

    /// <summary>Removes the recording directory of the test.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    /// <summary>Verifies that every file exists and carries the expected content.</summary>
    [Fact]
    public void RecorderWritesEveryFileOfTheMatch()
    {
        Record(seed: 21);

        using JsonDocument setup = ReadJson("setup.json");
        Assert.Equal(MatchRecorder.FormatVersion, setup.RootElement.GetProperty("formatVersion").GetInt32());
        Assert.Equal(2, setup.RootElement.GetProperty("startPositions").GetArrayLength());
        Assert.Equal("test", setup.RootElement.GetProperty("revision").GetString());

        using JsonDocument terrain = ReadJson("terrain.json");
        Assert.Equal(64, terrain.RootElement.GetProperty("width").GetInt32());
        Assert.Equal(64, terrain.RootElement.GetProperty("regionIds").GetArrayLength());

        JsonElement[] samples = ReadLines("timeseries.jsonl");
        Assert.Equal([0, 100, 200, 300, 400], samples.Select(sample => sample.GetProperty("tick").GetInt32()));
        JsonElement firstAi = samples[^1].GetProperty("ai")[0];
        Assert.Equal("Orders", firstAi.GetProperty("entries")[0].GetProperty("name").GetString());

        JsonElement[] events = ReadLines("events.jsonl");
        Assert.Contains(events, line => line.GetProperty("type").GetString() == "command");
        Assert.Contains(events, line => line.GetProperty("type").GetString() == "entityTransformed" &&
            line.GetProperty("kind").GetString() == "Building");

        JsonElement routeCosts = Assert.Single(events, line => line.GetProperty("type").GetString() == "oilRouteCosts");
        Assert.Equal("extractorPlaced", routeCosts.GetProperty("reason").GetString());
        Assert.Equal("headquarters", routeCosts.GetProperty("origins")[0].GetProperty("kind").GetString());

        JsonElement[] ai = ReadLines("ai.jsonl");
        Assert.Contains(ai, line => line.GetProperty("type").GetString() == "decision" &&
            line.GetProperty("decision").GetString() == "DeployHeadquarters");
        Assert.Contains(ai, line => line.GetProperty("type").GetString() == "think" &&
            line.GetProperty("phase").GetString() == "prepare");

        Assert.Equal(["tick-000000000.json", "tick-000000200.json", "tick-000000400.json"],
            Directory.GetFiles(Path.Combine(_directory, "snapshots")).Select(Path.GetFileName).Order());
        Assert.True(File.Exists(Path.Combine(_directory, "result.json")));
    }

    /// <summary>Verifies that a recorded match reaches the same states as an unrecorded one.</summary>
    [Fact]
    public void RecordingDoesNotChangeTheMatch()
    {
        IReadOnlyList<(int Tick, ulong Hash)> recorded = Record(seed: 22);
        var sampler = new StateHashSampler(SampleInterval);
        HeadlessMatch unrecorded = HeadlessMatch.Create(CreateSetup(seed: 22), sampler);
        for (int tick = 0; tick < Ticks; tick++)
        {
            unrecorded.AdvanceTick();
        }

        Assert.Equal(sampler.Hashes, recorded);
        Assert.Null(StateHashSampler.FindFirstDifference(sampler.Hashes, recorded));
    }

    /// <summary>Verifies that a recording can be read back with typed samples, events, and AI lines.</summary>
    [Fact]
    public void RecordingCanBeReadBack()
    {
        IReadOnlyList<(int Tick, ulong Hash)> hashes = Record(seed: 23);

        MatchRecording recording = MatchRecording.Load(_directory);

        Assert.Equal(hashes.Select(sample => sample.Hash), recording.Samples.Select(sample => sample.StateHash));
        Assert.Contains(recording.Events, item => item is GameRecordingLib.Records.EntityTransformedEvent);
        Assert.Contains(recording.AiLines, line => line is GameRecordingLib.Records.AiDecisionLine
        {
            Decision: "DeployHeadquarters",
        });
        Assert.Equal(Ticks, recording.Result?.CompletedTicks);
        Assert.Equal([0, 200, 400], recording.SnapshotTicks);
        Assert.NotEmpty(recording.ReadSnapshot(Ticks).Entities);
    }

    /// <summary>Verifies that a recording of another format version is rejected with a clear message.</summary>
    [Fact]
    public void OtherFormatVersionIsRejected()
    {
        Record(seed: 24);
        string setup = Path.Combine(_directory, "setup.json");
        File.WriteAllText(setup, File.ReadAllText(setup).Replace(
            $"\"formatVersion\":{MatchRecorder.FormatVersion}", "\"formatVersion\":1"));

        InvalidDataException exception = Assert.Throws<InvalidDataException>(() => MatchRecording.Load(_directory));
        Assert.Contains("format version 1", exception.Message);
    }

    /// <summary>Verifies that the comparison reports the first common tick with different hashes.</summary>
    [Fact]
    public void FirstDifferenceIgnoresTicksOnlyOneRunSampled()
    {
        (int, ulong)[] first = [(0, 1), (100, 2), (200, 3), (250, 9)];
        (int, ulong)[] second = [(0, 1), (100, 2), (200, 4), (300, 5)];

        Assert.Equal(200, StateHashSampler.FindFirstDifference(first, second));
        Assert.Null(StateHashSampler.FindFirstDifference(first[..2], second));
    }

    /// <summary>Verifies the compact geometry encoding of the files.</summary>
    [Fact]
    public void GeometryIsWrittenAsArrays()
    {
        Assert.Equal("[3,4]", RecordingJson.Serialize(new Point(3, 4)));
        Assert.Equal("[1,2,3,4]", RecordingJson.Serialize(new Rectangle(1, 2, 3, 4)));
        Assert.Equal("{\"name\":\"Renée\"}", RecordingJson.Serialize(new { Name = "Renée" }));
    }

    /// <summary>Records a short match and returns the state hashes of its samples.</summary>
    /// <param name="seed">The match seed.</param>
    /// <returns>The sampled state hashes.</returns>
    private IReadOnlyList<(int Tick, ulong Hash)> Record(int seed)
    {
        using var recorder = new MatchRecorder(new MatchRecorderOptions
        {
            OutputDirectory = _directory,
            SampleIntervalTicks = SampleInterval,
            SnapshotTicks = [200],
            Revision = "test",
        });
        HeadlessMatch match = HeadlessMatch.Create(CreateSetup(seed), recorder);
        for (int tick = 0; tick < Ticks; tick++)
        {
            match.AdvanceTick();
        }

        recorder.Complete(match);
        return recorder.StateHashes;
    }

    /// <summary>Creates a two-player match whose players deploy their headquarters.</summary>
    /// <param name="seed">The match seed.</param>
    /// <returns>The setup.</returns>
    private static HeadlessMatchSetup CreateSetup(int seed)
    {
        var level = new GameLevel(new GameMap(64, 64));
        level.AddStartPosition(new StartPosition { PosX = 320, PosY = 320 });
        level.AddStartPosition(new StartPosition { PosX = 1600, PosY = 1600 });
        level.Map.AddEntity(new GameCoreLib.Entity.OilPatch(GameCoreLib.Numerics.FixedVector2.FromPixels(640, 320), 0, 16,
            new Guid("0000000a-0000-0000-0000-0000000000f1")));
        return new HeadlessMatchSetup(
            level,
            [
                new HeadlessPlayerSetup(1, GameSpriteFaction.Remnants, teamId: 1,
                    aiSelection: new PlayerAiSelection(DeployingTestAiFactory.FactoryId)),
                new HeadlessPlayerSetup(2, GameSpriteFaction.Ashborn, teamId: 2),
            ])
        {
            RandomSeed = seed,
        };
    }

    /// <summary>Parses one complete JSON file of the recording.</summary>
    /// <param name="fileName">The file name inside the recording directory.</param>
    /// <returns>The parsed document.</returns>
    private JsonDocument ReadJson(string fileName) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(_directory, fileName)));

    /// <summary>Parses every line of a JSON Lines file of the recording.</summary>
    /// <param name="fileName">The file name inside the recording directory.</param>
    /// <returns>The root element of every line.</returns>
    private JsonElement[] ReadLines(string fileName) =>
        File.ReadLines(Path.Combine(_directory, fileName))
            .Select(line => JsonDocument.Parse(line).RootElement.Clone())
            .ToArray();
}
