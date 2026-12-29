/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotNeon;
using System.Text.Json;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.TrainingApp.Strategy;
using GameCoreLib.Ai;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Ensures NN0 recordings observe the economic executor without changing its simulation.</summary>
[Collection("Headless economy")]
public sealed class NeonBaselineRecordingTests
{
    /// <summary>Recording preserves state and economic outcomes and flushes authoritative commands.</summary>
    [Fact]
    public void RecordedControlMatchesUnrecordedControl()
    {
        var factory = new EconomyHeadlessPlayerAiFactory(setup => new NeonEconomyTrainingController(setup.RandomSeed),
            "neon-baseline-recording-test");
        PlayerAiCatalog.Register(factory);
        var evaluator = new EconomyHeadlessEvaluator(factory);
        var episode = new EconomyHeadlessEpisode("recording-control", GameSpriteFaction.Remnants, 1234,
            5000, 12, 1000, 40, 10);
        var definitions = GameEconomyDefinitions.Capture();
        var expected = evaluator.Evaluate(episode, definitions, captureTimeline: true);
        string directory = Path.Combine(Path.GetTempPath(), "neon-recording-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var recording = new NeonBaselineRecording(directory);
            var actual = evaluator.Evaluate(episode, definitions, captureTimeline: true, observer: recording);
            recording.Complete();
            Assert.Equal(expected.StateHash, actual.StateHash);
            Assert.Equal(expected.Evaluation, actual.Evaluation);
            Assert.Equal(JsonSerializer.Serialize(expected.Timeline), JsonSerializer.Serialize(actual.Timeline));
            Assert.Contains("\"type\":\"command\"", File.ReadAllText(Path.Combine(directory, "events.jsonl")));
            Assert.True(File.Exists(Path.Combine(directory, "result.json")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
