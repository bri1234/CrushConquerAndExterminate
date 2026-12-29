/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using GameRecordingLib;
using GameReviewLib.Placement;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameReviewLib.Tests;

/// <summary>Verifies that a state rebuilt from a recording answers the game's rules like the live state.</summary>
public sealed class PlacementStateTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "cce-placement-" + Guid.NewGuid());

    /// <summary>
    /// A camp above a cliff with a gap, rock, a technology bunker, and buildings that stand from the start, appear
    /// during the match, or are removed. Positions, states, the path search of the enemy, the
    /// building placement of the owner, and every attack between the camp and the surrounding cells must match.
    /// </summary>
    [Fact]
    public void RebuiltStateAnswersLikeTheLiveState()
    {
        using var recorder = new MatchRecorder(new MatchRecorderOptions { OutputDirectory = _directory, Revision = "test" });
        HeadlessMatch match = HeadlessMatch.Create(LiveCamp.CreateSetup(), recorder);
        LiveCamp.PlayDuringRecording(match);
        recorder.Complete(match);

        MatchRecording recording = MatchRecording.Load(_directory);
        StructureTimeline timeline = StructureTimeline.Create(recording);
        using PlacementState rebuilt = PlacementState.Rebuild(recording, timeline, match.CurrentTick);
        using var live = new PlacementState(match.State);

        Assert.Equal(Describe(live), Describe(rebuilt));
        AiPathCostMap liveReach = live.Spatial(2).FindPathCosts(LiveCamp.Attacker, LiveCamp.EnemyStart, int.MaxValue);
        AiPathCostMap rebuiltReach = rebuilt.Spatial(2).FindPathCosts(LiveCamp.Attacker, LiveCamp.EnemyStart, int.MaxValue);
        var units = match.State.Map.Entities.OfType<MobileEntity>().Select(unit => unit.Position).ToArray();
        CombatDefinition attacker = CombatDefinitionCatalog.Get(LiveCamp.Attacker);
        CombatDefinition tower = CombatDefinitionCatalog.Get(LiveCamp.TowerId);
        int compared = 0;
        for (int row = 0; row < match.State.Map.HeightInTiles; row++)
        {
            for (int column = 0; column < match.State.Map.WidthInTiles; column++)
            {
                var anchor = new Point(column, row);
                Assert.Equal(liveReach.GetCost(anchor), rebuiltReach.GetCost(anchor));
                FixedVector2 position = FixedVector2.FromPixels(column * 32, row * 32);
                FixedVector2 site = BuildingDefinitionCatalog.Get(LiveCamp.TowerId).Footprint.GetAnchorPosition(column, row);
                if (units.All(unit => Math.Abs(unit.X.ToSingle() - site.X.ToSingle()) > 96 ||
                        Math.Abs(unit.Y.ToSingle() - site.Y.ToSingle()) > 96))
                {
                    Assert.Equal(live.Spatial(1).EvaluateBuildingPlacement(LiveCamp.TowerId, site),
                        rebuilt.Spatial(1).EvaluateBuildingPlacement(LiveCamp.TowerId, site));
                }

                foreach ((StructureEntity liveTarget, StructureEntity rebuiltTarget) in OwnStructures(live)
                    .Zip(OwnStructures(rebuilt)))
                {
                    compared++;
                    Assert.Equal(Attack(live, position, attacker, liveTarget), Attack(rebuilt, position, attacker, rebuiltTarget));
                    if (liveTarget is Tower)
                    {
                        Assert.Equal(Defend(live, liveTarget.Position, tower, position),
                            Defend(rebuilt, rebuiltTarget.Position, tower, position));
                    }
                }
            }
        }

        Assert.True(compared > 10000);
    }

    /// <summary>
    /// The cliff at row 30 drops to the south. A tower above it fires downhill at every unit below, a tower below it at
    /// none, although both reach units at the same distance.
    /// </summary>
    [Fact]
    public void TowerAboveTheCliffFiresDownhill()
    {
        using var recorder = new MatchRecorder(new MatchRecorderOptions { OutputDirectory = _directory, Revision = "test" });
        HeadlessMatch match = HeadlessMatch.Create(LiveCamp.CreateSetup(), recorder);
        recorder.Complete(match);
        MatchRecording recording = MatchRecording.Load(_directory);
        using PlacementState state = PlacementState.Rebuild(recording, StructureTimeline.Create(recording), 0);
        var footprint = BuildingDefinitionCatalog.Get(LiveCamp.TowerId).Footprint;
        Point[] below = [.. Enumerable.Range(10, 10).Select(column => new Point(column, 34))];
        Point[] further = [.. Enumerable.Range(10, 10).Select(column => new Point(column, 38))];

        TowerReach above = TowerSiteAnalysis.Measure(state, 1, LiveCamp.TowerId, footprint.GetAnchorPosition(14, 28), below);
        TowerReach level = TowerSiteAnalysis.Measure(state, 1, LiveCamp.TowerId, footprint.GetAnchorPosition(14, 32),
            further);

        Assert.True(above.Cells > 5);
        Assert.Equal(above.Cells, above.Downhill);
        Assert.True(level.Cells > 5);
        Assert.Equal(0, level.Downhill);
    }

    /// <summary>Removes the recording.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    /// <summary>Describes every structure and bunker of a state in a comparable form.</summary>
    /// <param name="state">The state.</param>
    /// <returns>One line per entity, ordered by identifier.</returns>
    private static string[] Describe(PlacementState state) =>
        [.. state.State.Map.Entities
            .Where(entity => entity is StructureEntity or TechBunker or OilPatch)
            .OrderBy(entity => entity.Id)
            .Select(entity => $"{entity.Id} {entity.GetType().Name} {entity.OwnerId} {entity.Position} " +
                $"{(entity as StructureEntity)?.DefinitionId} {(entity as StructureEntity)?.State}")];

    /// <summary>Lists the structures of player 1 in identifier order.</summary>
    /// <param name="state">The state.</param>
    /// <returns>The structures.</returns>
    private static IEnumerable<StructureEntity> OwnStructures(PlacementState state) =>
        state.State.Map.Entities.OfType<StructureEntity>().Where(structure => structure.OwnerId == 1)
            .OrderBy(structure => structure.Id);

    /// <summary>Evaluates an enemy attack on a structure from a position.</summary>
    private static AttackReadiness Attack(PlacementState state, FixedVector2 position, CombatDefinition attacker,
        StructureEntity target) =>
        state.EvaluateAttack(position, 2, attacker, AttackTarget.FromEntity(target));

    /// <summary>Evaluates a tower shot at a ground position.</summary>
    private static AttackReadiness Defend(PlacementState state, FixedVector2 tower, CombatDefinition combat,
        FixedVector2 position) =>
        state.EvaluateAttack(tower, 1, combat, AttackTarget.OnGround(position));
}

/// <summary>A small live match whose camp changes while it is recorded.</summary>
/// <remarks>
/// Player 1 (Remnants) camps at the top of a 64 × 64 map above a cliff line at row 30 that leaves a gap at
/// columns 30 to 32; a rock block lies at (40..44, 34..36) and a technology bunker at (25,25). Player 2 starts at
/// (55,55) below the cliff.
/// </remarks>
internal static class LiveCamp
{
    /// <summary>The Remnants cannon tower.</summary>
    internal const int TowerId = 106;

    /// <summary>The enemy unit whose path search and attacks are compared: a Mechanoids reaper with 10 tiles of range.</summary>
    internal const int Attacker = 71;

    /// <summary>The start cell of player 2.</summary>
    internal static readonly Point EnemyStart = new(55, 55);

    /// <summary>Creates the setup with the camp's first buildings.</summary>
    /// <returns>The setup.</returns>
    internal static HeadlessMatchSetup CreateSetup()
    {
        var level = new GameLevel(new GameMap(64, 64));
        for (int column = 0; column < 64; column++)
        {
            if (column is < 30 or > 32)
            {
                level.Map.Tiles[column, 30].Terrain = TerrainAttribute.CliffSouth;
            }
        }

        for (int row = 34; row <= 36; row++)
        {
            for (int column = 40; column <= 44; column++)
            {
                level.Map.Tiles[column, row].Terrain = TerrainAttribute.Impassable;
            }
        }

        level.AddStartPosition(new StartPosition { PosX = 10 * 32, PosY = 10 * 32 });
        level.AddStartPosition(new StartPosition { PosX = EnemyStart.X * 32, PosY = EnemyStart.Y * 32 });
        level.Map.AddEntity(new OilPatch(FixedVector2.FromPixels(20 * 32, 10 * 32), 0, 16,
            new Guid("0000000a-0000-0000-0000-0000000000f1")));
        var bunker = new TechBunker(FixedVector2.FromPixels(25 * 32, 25 * 32), 0, 0);
        level.Map.AddEntity(bunker);
        level.Map.AddEntity(Create(84, new Point(10, 14)));
        level.Map.AddEntity(Create(81, new Point(6, 18)));
        level.Map.AddEntity(Create(TowerId, new Point(14, 28)));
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

    /// <summary>Changes the camp while the match runs: a tower and a factory appear, a building is lost.</summary>
    /// <param name="match">The recorded match.</param>
    internal static void PlayDuringRecording(HeadlessMatch match)
    {
        Advance(match, 40);
        match.State.Map.AddEntity(Create(TowerId, new Point(22, 28)));
        Advance(match, 40);
        match.State.Map.AddEntity(Create(78, new Point(18, 16)));
        Advance(match, 40);
        match.State.Map.RemoveEntity(match.State.Map.Entities.OfType<StructureEntity>().Single(structure =>
            structure.DefinitionId == 81));
        Advance(match, 40);
    }

    /// <summary>Creates a structure of player 1 on an anchor.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="anchor">The anchor tile.</param>
    /// <returns>The operational structure.</returns>
    internal static StructureEntity Create(int definitionId, Point anchor)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        FixedVector2 position = definition.Footprint.GetAnchorPosition(anchor.X, anchor.Y);
        StructureEntity structure = definition.Family == BuildingFamily.Tower
            ? new Tower(position, definition.MaximumHitPoints, 1, definitionId, definition.SpriteId,
                (TowerKind)(definitionId - 103))
            : new Building(position, definition.MaximumHitPoints, 1, definitionId, definition.SpriteId);
        structure.State = StructureState.Operational;
        return structure;
    }

    /// <summary>Advances a match by some ticks.</summary>
    /// <param name="match">The match.</param>
    /// <param name="ticks">The number of ticks.</param>
    private static void Advance(HeadlessMatch match, int ticks)
    {
        for (int tick = 0; tick < ticks; tick++)
        {
            match.AdvanceTick();
        }
    }
}
