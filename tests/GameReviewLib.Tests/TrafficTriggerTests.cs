/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using GameRecordingLib;
using GameReviewLib.Triggers;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameReviewLib.Tests;

/// <summary>Verifies the traffic check of section 8 on recorded camps.</summary>
public sealed class TrafficTriggerTests : IDisposable
{
    private readonly List<string> _directories = [];

    /// <summary>
    /// The tanker drives from the extractor to the power station through a gap in a rock wall. A weapons building
    /// that fills the gap forces it through a far gap, the same building elsewhere does not.
    /// </summary>
    [Fact]
    public void BuildingInTheTankerCorridorIsReported()
    {
        TriggerFinding finding = Assert.Single(PlacementTriggers.TrafficDetour(Review(new Point(10, 17))).Findings,
            finding => (string)finding.Evidence["way"]! == "tankerRoute");
        Assert.Equal(TriggerSeverity.Minor, finding.Severity);
        Assert.True((int)finding.Evidence["costAfter"]! > (int)finding.Evidence["costBefore"]! * 2);

        Assert.Empty(PlacementTriggers.TrafficDetour(Review(new Point(30, 30))).Findings);
    }

    /// <summary>Removes the recordings.</summary>
    public void Dispose()
    {
        foreach (string directory in _directories.Where(Directory.Exists))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Records the walled camp, adds a weapons building after 40 ticks, and prepares the review of player 1.</summary>
    /// <param name="building">The anchor of the weapons building.</param>
    /// <returns>The review context.</returns>
    private ReviewContext Review(Point building)
    {
        string directory = Path.Combine(Path.GetTempPath(), "cce-traffic-" + Guid.NewGuid());
        _directories.Add(directory);
        using (var recorder = new MatchRecorder(new MatchRecorderOptions { OutputDirectory = directory, Revision = "test" }))
        {
            HeadlessMatch match = HeadlessMatch.Create(CreateSetup(), recorder);
            for (int tick = 0; tick < 100; tick++)
            {
                if (tick == 40)
                {
                    match.State.Map.AddEntity(LiveCamp.Create(81, building));
                }

                match.AdvanceTick();
            }

            recorder.Complete(match);
        }

        return new ReviewContext(MatchRecording.Load(directory), 1, ReviewThresholds.Default);
    }

    /// <summary>
    /// Creates a 48 × 48 map with a rock wall in row 17 that leaves a gap as wide as the weapons building at columns 9
    /// to 11 and a far gap at columns 40 to 42. Player 1 (Remnants) has an extractor at (10,23) below the wall and a
    /// power station at (10,11) above it; player 2 starts far away.
    /// </summary>
    /// <returns>The setup.</returns>
    private static HeadlessMatchSetup CreateSetup()
    {
        var level = new GameLevel(new GameMap(48, 48));
        for (int column = 0; column < 48; column++)
        {
            if (column is < 9 or > 11 and (< 40 or > 42))
            {
                level.Map.Tiles[column, 17].Terrain = TerrainAttribute.Impassable;
            }
        }

        level.AddStartPosition(new StartPosition { PosX = 10 * 32, PosY = 30 * 32 });
        level.AddStartPosition(new StartPosition { PosX = 40 * 32, PosY = 40 * 32 });
        level.Map.AddEntity(new OilPatch(FixedVector2.FromPixels(10 * 32, 23 * 32), 0, 16,
            new Guid("0000000a-0000-0000-0000-0000000000f2")));
        level.Map.AddEntity(LiveCamp.Create(87, new Point(10, 23)));
        level.Map.AddEntity(LiveCamp.Create(84, new Point(10, 11)));
        return new HeadlessMatchSetup(level,
            [
                new HeadlessPlayerSetup(1, GameSpriteFaction.Remnants, teamId: 1),
                new HeadlessPlayerSetup(2, GameSpriteFaction.Mechanoids, teamId: 2),
            ])
        {
            RandomSeed = 7,
            StartingForce = HeadlessStartingForce.Standard,
        };
    }
}
