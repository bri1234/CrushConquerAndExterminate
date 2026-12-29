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
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using GameRecordingLib;
using GameRecordingLib.Records;
using Microsoft.Xna.Framework;

namespace GameReviewLib.Tests;

/// <summary>
/// Writes a small synthetic recording of Argon (player 1) against a passive player 2 for trigger tests.
/// </summary>
/// <remarks>
/// Player 1 starts at (5,5), player 2 at (55,55) on an open 64 × 64 map without regions. Tests add samples,
/// events, and AI lines and then load the recording through <see cref="MatchRecording.Load"/>.
/// </remarks>
internal sealed class RecordingFixture : IDisposable
{
    /// <summary>The Remnants power station.</summary>
    internal const int PowerStationId = 84;

    /// <summary>The Remnants oil extractor.</summary>
    internal const int ExtractorId = 87;

    /// <summary>The Remnants machine shop.</summary>
    internal const int MachineShopId = 78;

    /// <summary>The Remnants dirt bike, an armed vehicle.</summary>
    internal const int DirtBikeId = 51;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "cce-review-" + Guid.NewGuid());

    /// <summary>Gets the oil sources of the map.</summary>
    internal List<Point> OilPatches { get; } = [];

    /// <summary>Gets the time-series samples of player 1 by tick.</summary>
    internal SortedDictionary<int, PlayerSample> Samples { get; } = [];

    /// <summary>Gets the events.</summary>
    internal List<RecordedEvent> Events { get; } = [];

    /// <summary>Gets the AI lines.</summary>
    internal List<AiLine> AiLines { get; } = [];

    /// <summary>Gets the published state entries of player 1 by tick.</summary>
    internal SortedDictionary<int, List<AiStateEntry>> AiStates { get; } = [];

    /// <summary>Gets or sets the visibility rule of the match.</summary>
    internal MultiplayerFogOfWarMode FogOfWarMode { get; set; } = MultiplayerFogOfWarMode.Off;

    /// <summary>Gets or sets the last recorded tick.</summary>
    internal int LastTick { get; set; } = 2000;

    /// <summary>Adds an empty sample of player 1 for every 200 ticks up to <see cref="LastTick"/>.</summary>
    /// <param name="resources">The resources of every sample.</param>
    internal void AddEmptySamples(int resources = 0)
    {
        for (int tick = 0; tick <= LastTick; tick += 200)
        {
            Samples[tick] = Sample(resources: resources);
        }
    }

    /// <summary>Creates a sample of player 1.</summary>
    /// <returns>The sample.</returns>
    internal static PlayerSample Sample(int resources = 0, long earned = 0, IReadOnlyList<TankerSample>? tankers = null,
        IReadOnlyList<OilBuildingSample>? extractors = null, IReadOnlyList<OilBuildingSample>? stations = null,
        IReadOnlyList<OrderSample>? orders = null) =>
        new(1, GameSpriteFaction.Remnants, false, resources, earned, 0, 0, [], [], orders ?? [], tankers ?? [],
            extractors ?? [], stations ?? [], [], []);

    /// <summary>Creates an operational extractor sample.</summary>
    /// <returns>The extractor.</returns>
    internal static OilBuildingSample Extractor(Guid id, Point tile, int oil = 50000) =>
        new(id, ExtractorId, tile, StructureState.Operational, oil, false);

    /// <summary>Writes the recording and reads it back.</summary>
    /// <returns>The recording.</returns>
    internal MatchRecording Load()
    {
        Directory.CreateDirectory(Path.Combine(_directory, "snapshots"));
        StartPositionRecord[] starts = [new(1, new Point(5, 5)), new(2, new Point(55, 55))];
        var metadata = new HeadlessMatchMetadata("TEST", 1, 7, 5000, 5, MultiplayerVictoryMode.DeathMatch,
            MultiplayerOilDeposits.Normal, FogOfWarMode, true, 1, HeadlessStartingForce.Standard,
            [
                new HeadlessPlayerMetadata(1, GameSpriteFaction.Remnants, 1, MultiplayerAiSkill.Normal, 0, "argon", "balanced"),
                new HeadlessPlayerMetadata(2, GameSpriteFaction.Mechanoids, 2, MultiplayerAiSkill.Normal, 1, null, null),
            ]);
        RecordingJson.WriteFile(Path.Combine(_directory, "setup.json"),
            new SetupRecord(MatchRecorder.FormatVersion, "test", DateTime.UtcNow, 200, metadata, starts));
        int[][] empty = Enumerable.Range(0, 64).Select(_ => new int[64]).ToArray();
        RecordingJson.WriteFile(Path.Combine(_directory, "terrain.json"), new TerrainRecord(64, 64,
            new Dictionary<int, string> { [0] = "open" }, empty, empty, Array.Empty<TerrainRegion>(), [],
            OilPatches.Select((tile, index) => new OilPatchRecord(Guid.NewGuid(), tile, new Rectangle(tile, new Point(2, 2)),
                50000, false)).ToArray(), starts));
        WriteLines("timeseries.jsonl", Samples.Select(entry => new TimeSeriesSample(entry.Key, 0,
            [entry.Value, new PlayerSample(2, GameSpriteFaction.Mechanoids, false, 5000, 0, 0, 0, [], [], [], [], [], [], [], [])],
            AiStates.TryGetValue(entry.Key, out List<AiStateEntry>? states) ? [new AiStateSample(1, states)] : [])));
        WriteLines<RecordedEvent>("events.jsonl", Events.OrderBy(item => item.Tick));
        WriteLines<AiLine>("ai.jsonl", AiLines);
        return MatchRecording.Load(_directory);
    }

    /// <summary>Removes the recording.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    /// <summary>Writes a JSON Lines file with a declared line type.</summary>
    /// <typeparam name="T">The declared line type, possibly polymorphic.</typeparam>
    /// <param name="fileName">The file name.</param>
    /// <param name="lines">The lines.</param>
    private void WriteLines<T>(string fileName, IEnumerable<T> lines) =>
        File.WriteAllLines(Path.Combine(_directory, fileName),
            lines.Select(line => JsonSerializer.Serialize(line, RecordingJson.Options)));
}
