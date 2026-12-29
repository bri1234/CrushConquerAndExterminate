/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Buildings;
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

/// <summary>Verifies the defense checks of section 8 on recorded camps.</summary>
public sealed class DefenseTriggerTests : IDisposable
{
    /// <summary>The Remnants anti-aircraft tower.</summary>
    private const int AirTowerId = 109;

    private readonly List<string> _directories = [];

    /// <summary>
    /// A rock wall closes the camp but for a gap. The extractor stands just inside the gap and the only tower deep in
    /// the camp, so enemies outside fire through the gap unanswered. The finding names the tower site that answers
    /// them, and a camp with a tower there has no finding.
    /// </summary>
    [Fact]
    public void ExtractorBehindAGapIsReportedUntilATowerCoversItsFlank()
    {
        ReviewContext exposed = Review(towers: [new Point(8, 10)]);
        TriggerFinding finding = Assert.Single(PlacementTriggers.ExtractorFlank(exposed).Findings);

        Assert.Equal(TriggerSeverity.Major, finding.Severity);
        Assert.True((int)finding.Evidence["outsideCells"]! > 0);
        Assert.Equal("TooFar", ((Dictionary<string, string>)finding.Evidence["towerVerdicts"]!)["8,10"]);
        var site = (Point)finding.Evidence["bestTowerSite"]!;
        Assert.Equal(finding.Evidence["outsideCells"], finding.Evidence["bestTowerSiteEngaged"]);

        ReviewContext covered = Review(towers: [new Point(8, 10), site]);
        Assert.Empty(PlacementTriggers.ExtractorFlank(covered).Findings);
    }

    /// <summary>
    /// A tower six tiles from the gap covers the entrance, but not behind a rock bar that blocks its line of sight,
    /// although the entrances are still within its range.
    /// </summary>
    [Fact]
    public void EntranceBehindRockIsNotCoveredByATowerInRange()
    {
        Point tower = new(18, 21);
        Assert.Empty(CampTriggers.Coverage(Review(towers: [tower])).Findings);

        // The bar walls off a pocket in front of the gap, whose two ends become the camp's entrances.
        IReadOnlyList<TriggerFinding> findings = CampTriggers.Coverage(Review(towers: [tower], rockBar: true)).Findings;
        Assert.NotEmpty(findings);
        Assert.All(findings, finding =>
        {
            Assert.True((double)finding.Evidence["nearestTowerDistance"]! <= 10);
            Assert.Equal("BlockedLineOfSight", ((Dictionary<string, string>)finding.Evidence["towerVerdicts"]!)["18,21"]);
        });
    }

    /// <summary>An air defense tower belongs inside the camp; outside the wall it is reported.</summary>
    [Fact]
    public void AirDefenseTowerOutsideTheCampIsReported()
    {
        Point tower = new(8, 10);
        Assert.Empty(PlacementTriggers.AirDefense(Review(towers: [tower], airTower: new Point(12, 30))).Findings);

        TriggerFinding finding = Assert.Single(PlacementTriggers.AirDefense(
            Review(towers: [tower], airTower: new Point(30, 30))).Findings);
        Assert.Equal(new Point(30, 30), finding.Evidence["tile"]);
    }

    /// <summary>Removes the recordings.</summary>
    public void Dispose()
    {
        foreach (string directory in _directories.Where(Directory.Exists))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Records the walled camp with some towers and prepares the review of player 1.</summary>
    /// <param name="towers">The anchors of the towers.</param>
    /// <param name="rockBar">Whether a rock bar at column 21, rows 18 to 25, stands in front of the gap.</param>
    /// <param name="airTower">The anchor of an air defense tower, or <see langword="null"/> for none.</param>
    /// <returns>The review context.</returns>
    private ReviewContext Review(IReadOnlyList<Point> towers, bool rockBar = false, Point? airTower = null)
    {
        string directory = Path.Combine(Path.GetTempPath(), "cce-defense-" + Guid.NewGuid());
        _directories.Add(directory);
        using (var recorder = new MatchRecorder(new MatchRecorderOptions { OutputDirectory = directory, Revision = "test" }))
        {
            HeadlessMatch match = HeadlessMatch.Create(CreateSetup(towers, rockBar, airTower), recorder);
            for (int tick = 0; tick < 1500; tick++)
            {
                match.AdvanceTick();
            }

            recorder.Complete(match);
        }

        return new ReviewContext(MatchRecording.Load(directory), 1, ReviewThresholds.Default);
    }

    /// <summary>
    /// Creates a 48 × 48 map split by a rock wall at column 24 with a gap at rows 20 to 23. Player 1 (Remnants) camps
    /// on the left with a power station and an extractor just inside the gap; player 2 (Mechanoids) starts on the right.
    /// </summary>
    /// <param name="towers">The anchors of player 1's towers.</param>
    /// <param name="rockBar">Whether a rock bar at column 21, rows 18 to 25, stands in front of the gap.</param>
    /// <param name="airTower">The anchor of an air defense tower, or <see langword="null"/> for none.</param>
    /// <returns>The setup.</returns>
    private static HeadlessMatchSetup CreateSetup(IReadOnlyList<Point> towers, bool rockBar, Point? airTower)
    {
        var level = new GameLevel(new GameMap(48, 48));
        for (int row = 0; row < 48; row++)
        {
            if (row is < 20 or > 23)
            {
                level.Map.Tiles[24, row].Terrain = TerrainAttribute.Impassable;
            }

            if (rockBar && row is >= 18 and <= 25)
            {
                level.Map.Tiles[21, row].Terrain = TerrainAttribute.Impassable;
            }
        }

        level.AddStartPosition(new StartPosition { PosX = 8 * 32, PosY = 21 * 32 });
        level.AddStartPosition(new StartPosition { PosX = 40 * 32, PosY = 21 * 32 });
        level.Map.AddEntity(new OilPatch(FixedVector2.FromPixels(21 * 32, 22 * 32), 0, 16,
            new Guid("0000000a-0000-0000-0000-0000000000f1")));
        level.Map.AddEntity(LiveCamp.Create(87, new Point(21, 22)));
        level.Map.AddEntity(LiveCamp.Create(84, new Point(19, 16)));
        foreach (Point tower in towers)
        {
            level.Map.AddEntity(LiveCamp.Create(LiveCamp.TowerId, tower));
        }

        if (airTower is { } air)
        {
            level.Map.AddEntity(LiveCamp.Create(AirTowerId, air));
        }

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
