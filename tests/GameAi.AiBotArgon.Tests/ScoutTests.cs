/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers;
using GameAi.AiBotArgon.Managers.CampDefense;
using GameAi.AiBotArgon.Managers.Scout;
using GameAi.AiBotArgon.Managers.Units;
using GameAi.AiBotArgon.Perception;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies how Argon orders its scout, chooses its targets and replaces it.</summary>
public sealed class ScoutTests
{
    /// <summary>The ticks of one minute.</summary>
    private const int TicksPerMinute = 60 * 20;

    /// <summary>The own headquarters tile assumed by the route tests.</summary>
    private static readonly Point Home = new(10, 10);

    /// <summary>
    /// Under fog the scout is a scout vehicle owned by the scout manager alone, and it finds the enemy start within
    /// 90 seconds after leaving the factory.
    /// </summary>
    [Fact]
    public void ScoutFindsTheEnemyStartUnderFog()
    {
        HeadlessMatch match = Create(fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
        ScoutManager scouts = Scouts(match);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        int? readyTick = null;
        int? foundTick = null;
        for (int decision = 0; decision < 800 && foundTick is null; decision++)
        {
            AdvanceDecision(match);
            Assert.Empty(defense.AssignedUnitIds.Intersect(scouts.AssignedUnitIds));
            int tick = Player(match).Commander.WorldModel.Current!.Tick;
            readyTick ??= scouts.AssignedUnitIds.Count > 0 ? tick : null;
            if (readyTick is not null &&
                Player(match).Commander.WorldModel.EnemyStarts.Single().Status == StartPositionStatus.Occupied)
            {
                foundTick = tick;
            }
        }

        Guid scoutId = Assert.Single(scouts.AssignedUnitIds);
        MobileEntity scout = match.State.Map.Entities.OfType<MobileEntity>().Single(unit => unit.Id == scoutId);
        Assert.Equal(CampBuildingSet.Resolve(GameSpriteFaction.Remnants).ScoutVehicleDefinitionId, scout.DefinitionId);
        Assert.NotNull(foundTick);
        Assert.InRange(foundTick!.Value - readyTick!.Value, 0, 90 * 20);
        Assert.Empty(match.CreateResult().AiFailures);

        var scope = new AiDecisionScope();
        var context = new DecisionContext(
            new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], scope),
            new AiCommandIssuer(match.State, ArgonPlayerId, new AiCommandSequenceSource(), _ => true, 0, scope),
            Player(match).Commander.WorldModel, Player(match).Commander.Managers);
        Assert.True(context.IsOwnedByAnother(defense, scoutId));
        Assert.False(context.IsOwnedByAnother(scouts, scoutId));
    }

    /// <summary>
    /// When a band of deep water divides both starts, the early scout gives up at the shore, the scout is an amphibious
    /// vehicle ordered without waiting for the economy, crosses the water and finds the enemy start under fog within
    /// 6 min.
    /// </summary>
    [Fact]
    public void ScoutCrossesTheWaterToTheEnemyStart()
    {
        HeadlessMatch match = Create(fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight, water: true);
        ScoutManager scouts = Scouts(match);
        for (int decision = 0; decision < 1200 &&
             Player(match).Commander.WorldModel.EnemyStarts.Single().Status != StartPositionStatus.Occupied; decision++)
        {
            AdvanceDecision(match);
        }

        Assert.Equal(StartPositionStatus.Occupied, Player(match).Commander.WorldModel.EnemyStarts.Single().Status);
        Assert.True(match.CurrentTick < 6 * 60 * 20, $"The enemy start became known at tick {match.CurrentTick}.");
        Guid scoutId = Assert.Single(scouts.AssignedUnitIds);
        MobileEntity scout = match.State.Map.Entities.OfType<MobileEntity>().Single(unit => unit.Id == scoutId);
        Assert.True(UnitMovement.IsAmphibious(scout.DefinitionId), $"The scout is unit {scout.DefinitionId}.");
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// Under fog, an infantry unit of the starting force finds the enemy start before the scout vehicle exists, and goes
    /// home once every enemy start is known.
    /// </summary>
    [Fact]
    public void EarlyScoutFindsTheEnemyStartBeforeTheScoutVehicle()
    {
        var collector = new DecisionCollector();
        HeadlessMatch match = Create(observer: collector, fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
        ScoutManager scouts = Scouts(match);
        Guid earlyScout = scouts.EarlyScoutId!.Value;
        for (int decision = 0; decision < 600 &&
             Player(match).Commander.WorldModel.EnemyStarts.Single().Status == StartPositionStatus.Unknown; decision++)
        {
            AdvanceDecision(match);
        }

        Assert.Equal(StartPositionStatus.Occupied, Player(match).Commander.WorldModel.EnemyStarts.Single().Status);
        Assert.Empty(scouts.AssignedUnitIds);
        Assert.Single(collector.Of(nameof(ScoutManager), "EarlyScout"));
        Assert.True(match.CurrentTick < 3 * 60 * 20, $"The enemy start became known at tick {match.CurrentTick}.");

        AdvanceDecision(match);
        Assert.Single(collector.Of(nameof(ScoutManager), "EarlyScoutEnded"));
        Assert.Null(scouts.EarlyScoutId);
        Assert.Contains(earlyScout, Player(match).Commander.Managers.OfType<CampDefenseManager>().Single().AssignedUnitIds);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Without fog every tile is visible, so the scout manager orders no scout.</summary>
    [Fact]
    public void NoScoutWithoutFog()
    {
        HeadlessMatch match = Create();
        for (int decision = 0; decision < 200; decision++)
        {
            AdvanceDecision(match);
        }

        var entries = new List<AiStateEntry>();
        Production(match).DescribeState(entries);
        Assert.Empty(Scouts(match).AssignedUnitIds);
        Assert.Null(Scouts(match).Target);
        Assert.DoesNotContain(entries, entry => Equals(entry.Values["client"], nameof(ScoutManager)));
    }

    /// <summary>A lost scout is ordered again, but not before three minutes have passed.</summary>
    [Fact]
    public void LostScoutIsReorderedAfterThreeMinutes()
    {
        HeadlessMatch match = Create(fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
        ScoutManager scouts = Scouts(match);
        for (int decision = 0; decision < 800 && scouts.AssignedUnitIds.Count == 0; decision++)
        {
            AdvanceDecision(match);
        }

        Guid lost = Assert.Single(scouts.AssignedUnitIds);
        match.State.Map.RemoveEntity(match.State.Map.Entities.OfType<MobileEntity>().Single(unit => unit.Id == lost));
        AdvanceDecision(match);
        int lostTick = Player(match).Commander.WorldModel.Current!.Tick;
        Assert.Empty(scouts.AssignedUnitIds);

        int? orderTick = null;
        for (int decision = 0; decision < 8 * 60 && orderTick is null; decision++)
        {
            AdvanceDecision(match);
            orderTick = scouts.IsOrdering ? Player(match).Commander.WorldModel.Current!.Tick : null;
        }

        Assert.NotNull(orderTick);
        Assert.True(orderTick >= lostTick + 3 * TicksPerMinute);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A hit scout gives up its target, but turns away at most once in ten seconds.</summary>
    [Fact]
    public void HitScoutTurnsAwayAtMostOncePerTenSeconds()
    {
        HeadlessMatch match = Create(fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
        ScoutManager scouts = Scouts(match);
        for (int decision = 0; decision < 800 && scouts.Target is null; decision++)
        {
            AdvanceDecision(match);
        }

        MobileEntity scout = match.State.Map.Entities.OfType<MobileEntity>()
            .Single(unit => unit.Id == Assert.Single(scouts.AssignedUnitIds));
        ScoutTarget first = scouts.Target!;
        scout.ApplyDamage(10);
        AdvanceDecision(match);
        ScoutTarget second = scouts.Target!;
        scout.ApplyDamage(10);
        AdvanceDecision(match);

        Assert.NotEqual(first, second);
        Assert.Equal(second, scouts.Target);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Unknown enemy starts come first, the nearest one first, but never one near a danger.</summary>
    [Fact]
    public void UnknownStartsComeFirstAndNearestFirst()
    {
        var route = new ScoutRoute();
        EnemyStartPosition[] starts =
        [
            new(2, new Point(100, 100), StartPositionStatus.Unknown, null),
            new(3, new Point(60, 60), StartPositionStatus.Unknown, null),
            new(4, new Point(100, 20), StartPositionStatus.Occupied, 0),
        ];

        ScoutTarget nearest = route.Choose(Situation(0, new Point(20, 20), starts))!;
        ScoutTarget besideDanger = route.Choose(Situation(0, new Point(20, 20), starts, dangers: [new Point(62, 60)]))!;

        Assert.Equal(new ScoutTarget(ScoutTargetKind.EnemyStart, new Point(60, 60), new Point(60, 60), 3), nearest);
        Assert.Equal(2, besideDanger.PlayerId);
    }

    /// <summary>A start the scout cannot reach is skipped.</summary>
    [Fact]
    public void UnreachableStartIsSkipped()
    {
        var route = new ScoutRoute();
        EnemyStartPosition[] starts =
        [
            new(2, new Point(100, 100), StartPositionStatus.Unknown, null),
            new(3, new Point(60, 60), StartPositionStatus.Unknown, null),
        ];

        ScoutTarget target = route.Choose(Situation(0, new Point(20, 20), starts,
            reach: tile => tile == new Point(60, 60) ? null : tile))!;

        Assert.Equal(2, target.PlayerId);
    }

    /// <summary>
    /// An occupied camp is looked at from the nearest point toward home that keeps its distance from the dangers,
    /// and again two minutes later.
    /// </summary>
    [Fact]
    public void OccupiedCampIsLookedAtFromAVantageEveryTwoMinutes()
    {
        var route = new ScoutRoute();
        EnemyStartPosition[] starts = [new(2, new Point(100, 100), StartPositionStatus.Occupied, 0)];
        Point[] dangers = [new Point(100, 100)];

        ScoutTarget camp = route.Choose(Situation(0, new Point(20, 20), starts, dangers))!;
        route.MarkLooked(camp, 0);
        ScoutTarget? soon = route.Choose(Situation(ScoutRoute.RevisitTicks - 1, new Point(20, 20), starts, dangers));
        ScoutTarget? later = route.Choose(Situation(ScoutRoute.RevisitTicks, new Point(20, 20), starts, dangers));

        Assert.Equal(ScoutTargetKind.EnemyCamp, camp.Kind);
        Assert.InRange(Distance(camp.LookTile, dangers[0]), ScoutRoute.SafeDistanceInTiles + 0.01,
            ScoutRoute.SafeDistanceInTiles + 3);
        Assert.True(camp.LookTile.X < 100 && camp.LookTile.Y < 100);
        Assert.Null(soon);
        Assert.Equal(ScoutTargetKind.EnemyCamp, later!.Kind);
    }

    /// <summary>
    /// Expansions are oil sources outside both camps that lie closer to the enemy than to home, the nearest to the
    /// enemy first.
    /// </summary>
    [Fact]
    public void ExpansionsAreOilSourcesNearestToTheEnemyCamp()
    {
        var route = new ScoutRoute();
        EnemyStartPosition[] starts = [new(2, new Point(100, 100), StartPositionStatus.Occupied, 0)];
        Point[] oil = [new(12, 12), new(105, 100), new(40, 40), new(90, 60), new(80, 70)];
        route.MarkLooked(route.Choose(Situation(0, new Point(20, 20), starts, oil: oil))!, 0);

        ScoutTarget first = route.Choose(Situation(20, new Point(20, 20), starts, oil: oil))!;
        route.MarkLooked(first, 20);
        ScoutTarget second = route.Choose(Situation(40, new Point(20, 20), starts, oil: oil))!;
        route.MarkLooked(second, 40);

        Assert.Equal(new ScoutTarget(ScoutTargetKind.Expansion, new Point(80, 70), new Point(80, 70)), first);
        Assert.Equal(new Point(90, 60), second.LookTile);
        Assert.Null(route.Choose(Situation(60, new Point(20, 20), starts, oil: oil)));
    }

    /// <summary>Without anything else to do, the scout drives to the nearest never seen sample of a region.</summary>
    [Fact]
    public void NeverSeenRegionSampleFollowsLast()
    {
        var route = new ScoutRoute();
        RegionMap regions = RegionMap.Create(64, 64, (_, _) => TerrainAttribute.Open);
        var exploration = new ExplorationMap(regions);

        ScoutTarget target = route.Choose(Situation(0, new Point(2, 2), [], exploration: exploration))!;

        IReadOnlyList<Point> samples = exploration.GetSamples(regions.GetRegionId(target.LookTile.X, target.LookTile.Y));
        Assert.Equal(ScoutTargetKind.Region, target.Kind);
        Assert.Contains(target.LookTile, samples);
        Assert.Equal(samples.Min(sample => Distance(sample, new Point(2, 2))), Distance(target.LookTile, new Point(2, 2)));
    }

    /// <summary>Creates a situation for the route tests on a 128 × 128 map with the home at <see cref="Home"/>.</summary>
    private static ScoutSituation Situation(int tick, Point scout, IReadOnlyList<EnemyStartPosition> starts,
        IReadOnlyList<Point>? dangers = null, IReadOnlyList<Point>? oil = null, ExplorationMap? exploration = null,
        Func<Point, Point?>? reach = null) =>
        new(tick, scout, Home, new Point(128, 128), starts, dangers ?? [], oil ?? [], exploration,
            reach ?? (tile => tile));

    /// <summary>Gets Argon's scout manager.</summary>
    private static ScoutManager Scouts(HeadlessMatch match) =>
        Player(match).Commander.Managers.OfType<ScoutManager>().Single();

    /// <summary>Gets the distance between two tiles.</summary>
    private static double Distance(Point first, Point second) =>
        Math.Sqrt((first.X - second.X) * (first.X - second.X) + (first.Y - second.Y) * (first.Y - second.Y));
}
