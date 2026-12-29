/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.Combat;
using GameAi.AiBotArgon.Managers.Scout;
using GameAi.AiBotArgon.Perception;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies the endgame: the army searches the map for the last enemies and eliminates them.</summary>
public sealed class EndgameTests
{
    /// <summary>The player of the passive opponent in <see cref="ArgonTestMatch"/>.</summary>
    private const int EnemyPlayerId = ArgonPlayerId + 1;

    /// <summary>The Mechanoids air transport.</summary>
    private const int SeriesNineTransporterId = 132;

    /// <summary>The center of the rock enclosure, far from both starts.</summary>
    private static readonly Point EnclosureCenter = new(100, 30);

    /// <summary>
    /// Under fog, a tanker in the far corner is all the enemy has: the army searches the map in squads, finds and
    /// destroys the tanker, and the enemy is eliminated.
    /// </summary>
    /// <remarks>
    /// The scout searches as well and would find the tanker before the opening completes. Once it has seen the enemy
    /// start empty, every scout is therefore taken off the map as soon as it leaves the camp, so that the army has to
    /// find the tanker alone; in the camp the loss of a unit without a visible attacker would count as a threat.
    /// </remarks>
    [Fact]
    public void HiddenTankerInAFarCornerIsFoundAndTheEnemyEliminated()
    {
        var collector = new DecisionCollector();
        HeadlessMatch match = Create(observer: collector, fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
        LeaveOnlyATanker(match, new Point(122, 5));
        for (int decision = 0; decision < 4000 && !match.IsComplete; decision++)
        {
            AdvanceUntilDecided(match);
            if (Player(match).Commander.WorldModel.EnemyStarts.All(start => start.Status == StartPositionStatus.Empty))
            {
                RemoveScout(match);
            }
        }

        Assert.True(match.IsComplete, "The hidden tanker was not found.");
        Assert.Equal([ArgonPlayerId], match.CreateResult().WinningPlayerIds);
        Assert.Contains(collector.Strategy("Phase"), record => (string)record.Values["to"]! == "Endgame");
        Assert.Single(collector.Combat("SearchStarted"));
        Assert.All(collector.Combat("SearchSquads"), record =>
            Assert.InRange(((string)record.Values["squads"]!).Split(',').Length, 1, EliminationSearch.MaximumSquads));
        Assert.Contains(collector.Combat("SearchTarget"), record => (string)record.Values["kind"]! == "Region");
        // The first hunt follows the hunt rule, not the help of a squad that has no region left to search.
        AiDecisionRecord hunt = collector.Combat("SearchTarget").First(record => (string)record.Values["kind"]! == "Hunt");
        Assert.Equal(new Point(122, 5), (Point)hunt.Values["lookTile"]!);
        Assert.StartsWith("the nearest squad", hunt.Reason);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// Without fog, an air transport parked in the far corner is all the enemy has: the army hunts it, ground weapons
    /// hit it on the ground, and the enemy is eliminated.
    /// </summary>
    [Fact]
    public void ParkedAirTransportIsHuntedAndTheEnemyEliminated()
    {
        var collector = new DecisionCollector();
        HeadlessMatch match = Create(observer: collector);
        LeaveOnlyAParkedTransport(match, new Point(122, 5));
        for (int decision = 0; decision < 4000 && !match.IsComplete; decision++)
        {
            AdvanceUntilDecided(match);
        }

        Assert.True(match.IsComplete, "The parked air transport was not destroyed.");
        Assert.Equal([ArgonPlayerId], match.CreateResult().WinningPlayerIds);
        Assert.Contains(collector.Combat("SearchTarget"), record => (string)record.Values["kind"]! == "Hunt");
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// A tanker inside a thick ring of rock cannot be reached on the ground: the search records its region as
    /// unreachable, searches the rest of the map, and the match goes on.
    /// </summary>
    [Fact]
    public void RegionEnclosedByRockIsRecordedAsUnreachable()
    {
        var collector = new DecisionCollector();
        HeadlessMatch match = Create(observer: collector, fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight,
            isRock: IsEnclosureWall);
        LeaveOnlyATanker(match, EnclosureCenter);
        for (int decision = 0; decision < 3000 && !collector.Combat("RegionUnreachable").Any(); decision++)
        {
            AdvanceUntilDecided(match);
        }

        int regionId = Player(match).Commander.WorldModel.Regions!.GetRegionId(EnclosureCenter.X, EnclosureCenter.Y);
        Assert.Contains(collector.Combat("RegionUnreachable"), record => (int)record.Values["regionId"]! == regionId);
        Assert.False(match.IsComplete);
        Assert.Contains(collector.Combat("SearchTarget"), record => (int)record.Values["regionId"]! != regionId);
        Assert.DoesNotContain(collector.Combat("SearchTarget"), record => (int)record.Values["regionId"]! == regionId);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// Selects the rock wall around <see cref="EnclosureCenter"/>, thicker than the distance within which a squad
    /// looks for a reachable tile next to its target.
    /// </summary>
    private static bool IsEnclosureWall(Point tile) =>
        Math.Max(Math.Abs(tile.X - EnclosureCenter.X), Math.Abs(tile.Y - EnclosureCenter.Y)) is >= 8 and <= 16;

    /// <summary>Removes the opponent's starting force and gives it one tanker at a tile instead.</summary>
    private static void LeaveOnlyATanker(HeadlessMatch match, Point tile)
    {
        foreach (MobileEntity unit in match.State.Map.Entities.OfType<MobileEntity>()
                     .Where(unit => unit.OwnerId == EnemyPlayerId).ToArray())
        {
            match.State.Map.RemoveEntity(unit);
        }

        int definitionId = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids).TankerDefinitionId;
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        var tanker = new Vehicle(AiGeometry.GetPosition(tile), definition.MaximumHitPoints, EnemyPlayerId,
            definitionId, definition.SpriteId);
        tanker.RestorePersistentState(new Guid(1, 0, 0, [0x05, 0, 0, 0, 0, 0, 0, 0xF1]));
        match.State.Map.AddEntity(tanker);
    }

    /// <summary>Removes the opponent's starting force and parks one of its air transports at a tile instead.</summary>
    private static void LeaveOnlyAParkedTransport(HeadlessMatch match, Point tile)
    {
        foreach (MobileEntity unit in match.State.Map.Entities.OfType<MobileEntity>()
                     .Where(unit => unit.OwnerId == EnemyPlayerId).ToArray())
        {
            match.State.Map.RemoveEntity(unit);
        }

        UnitDefinition definition = UnitDefinitionCatalog.Get(SeriesNineTransporterId);
        var transporter = new Aircraft(AiGeometry.GetPosition(tile), definition.MaximumHitPoints, EnemyPlayerId,
            definition.DefinitionId, definition.SpriteId);
        transporter.RestorePersistentState(new Guid(1, 0, 0, [0x08, 0, 0, 0, 0, 0, 0, 0xF1]));
        match.State.Map.AddEntity(transporter);
    }

    /// <summary>Takes Argon's scout off the map once it is farther than 60 tiles from Argon's start.</summary>
    private static void RemoveScout(HeadlessMatch match)
    {
        IReadOnlySet<Guid> scouts = Player(match).Commander.Managers.OfType<ScoutManager>().Single().AssignedUnitIds;
        foreach (MobileEntity scout in match.State.Map.Entities.OfType<MobileEntity>()
                     .Where(unit => scouts.Contains(unit.Id)).ToArray())
        {
            Point tile = AiGeometry.GetTile(scout.Position);
            if (Math.Max(Math.Abs(tile.X - 20), Math.Abs(tile.Y - 20)) > 60)
            {
                match.State.Map.RemoveEntity(scout);
            }
        }
    }

    /// <summary>Advances one think interval, stopping early when the match is decided.</summary>
    private static void AdvanceUntilDecided(HeadlessMatch match)
    {
        for (int tick = 0; tick < Player(match).Profile.ThinkIntervalTicks && !match.IsComplete; tick++)
        {
            match.AdvanceTick();
        }
    }
}
