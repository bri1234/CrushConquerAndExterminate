/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameAi.AiBotHelium.Military;
using GameCoreLib;
using GameCoreLib.Ai.Support;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies the transport of milestone M6: seats, landing region, approach lane and a drop behind the enemy camp.</summary>
public sealed class TransportTests
{
    /// <summary>The Remnants' jeep.</summary>
    private const int JeepId = 53;

    /// <summary>The Remnants' Viper.</summary>
    private const int ViperId = 54;

    /// <summary>The Remnants' air transport.</summary>
    private const int TransporterId = 130;

    /// <summary>The match time within which the drop must land and the transporter come home.</summary>
    private const int DropTicks = 10 * 60 * GameRules.TicksPerSecond;

    /// <summary>
    /// Gives every passenger the first transporter that still has room, counting the room down,
    /// and leaves out a passenger that fits nowhere.
    /// </summary>
    [Fact]
    public void SeatsGoToTheFirstTransporterWithRoom()
    {
        Guid[] passengers = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        Guid first = Guid.NewGuid();
        Guid second = Guid.NewGuid();

        Dictionary<Guid, List<Guid>> seats = TransportCommander.AssignSeats(
            [(passengers[0], 4), (passengers[1], 4), (passengers[2], 4), (passengers[3], 1), (passengers[4], 11)],
            [(first, 10), (second, 10)]);

        Assert.Equal([passengers[0], passengers[1], passengers[3]], seats[first]);
        Assert.Equal([passengers[2]], seats[second]);
    }

    /// <summary>
    /// Picks the lane farthest from the enemy building on the landing region's side of the centroid:
    /// across a vertical main direction a column, across a horizontal one a row.
    /// </summary>
    /// <remarks>
    /// From home (10, 90) to the landing region (50, 12) the main direction is vertical, so the
    /// candidate columns are 2, 22, 42, 62 and 82. Those right of the centroid's column 10, on the
    /// landing region's side, score (10 − x)² · 1000; column 82 wins. From home (5, 40) to (90, 45)
    /// it is horizontal; of the rows 2, 22 and 42 only 42 lies on the landing region's side of row 40.
    /// </remarks>
    [Fact]
    public void TheLaneLiesFarFromTheEnemyOnTheLandingSide()
    {
        (Point Tile, int AntiAir)[] building = [(new Point(10, 10), 1)];

        Assert.Equal(new Point(82, 10), TransportMission.FindLanePoint(new Point(10, 10), new Point(50, 12), new Point(10, 90),
            ForkMap.Width, ForkMap.Height, building));
        Assert.Equal(new Point(40, 42), TransportMission.FindLanePoint(new Point(40, 40), new Point(90, 45), new Point(5, 40),
            ForkMap.Width, ForkMap.Height, [(new Point(40, 40), 1)]));
    }

    /// <summary>
    /// Lands in the region farthest from the enemy buildings that ground units reach from them, and
    /// never across water.
    /// </summary>
    [Fact]
    public void TheLandingRegionIsTheFarthestOneReachableOnTheGround()
    {
        (RegionGraph graph, Fork fork) = ForkMap.Create();
        Point centroid = TransportMission.GetCentroid(graph, [fork.D]);

        Assert.Equal(fork.C, TransportMission.FindLandingRegion(graph, [fork.D], centroid));

        TerrainAttribute[,] terrain = new TerrainAttribute[40, 40];
        for (int column = 0; column < 40; column++)
        {
            for (int row = 18; row <= 21; row++)
            {
                terrain[column, row] = TerrainAttribute.DeepWater;
            }
        }

        RegionGraph divided = ForkMap.CreateGraph(terrain);
        int lower = divided.RegionMap.GetRegionId(20, 35);
        Assert.Equal(lower, TransportMission.FindLandingRegion(divided, [lower], TransportMission.GetCentroid(divided, [lower])));
    }

    /// <summary>
    /// Lets Vipers and jeeps that cannot cross the water board a transporter, which puts them out
    /// in the back region behind the opponent's camp and flies home; the dropped units form a squad.
    /// </summary>
    [Fact]
    public void ADropLandsBehindTheEnemyCamp()
    {
        HeadlessMatch match = HeliumTestMatch.Create(startingForce: HeadlessStartingForce.DeployedBase, map: HeliumTestMap.Island);
        HeliumTestMatch.AdvanceDecision(match);
        HeliumBrain brain = HeliumTestMatch.Player(match).Brain;
        HeliumTestMatch.AddAircraft(match, HeliumTestMatch.HeliumPlayerId, TransporterId, 26, 12);
        HeliumTestMatch.AddVehicle(match, HeliumTestMatch.HeliumPlayerId, ViperId, 12, 12);
        HeliumTestMatch.AddVehicle(match, HeliumTestMatch.HeliumPlayerId, JeepId, 14, 12);
        HeliumTestMatch.AddVehicle(match, HeliumTestMatch.HeliumPlayerId, JeepId, 16, 12);

        bool dropped = false;
        bool flew = false;
        bool formed = false;
        while (!(dropped && formed && flew && brain.Military.Transport.Mission is null) && match.CurrentTick < DropTicks)
        {
            HeliumTestMatch.AdvanceDecision(match);
            flew |= brain.Military.Transport.Mission is not null;
            Guid[] droppedIds = GetDropped(match);
            dropped |= droppedIds.Length > 0;
            formed |= brain.Military.Roster.ActiveSquads.Any(squad => squad.Members.Any(droppedIds.Contains));
        }

        Aircraft transporter = match.State.Map.Entities.OfType<Aircraft>()
            .Single(aircraft => aircraft.OwnerId == HeliumTestMatch.HeliumPlayerId && aircraft.DefinitionId == TransporterId);
        Assert.True(flew, "No drop mission started.");
        Assert.True(dropped, "No unit was put out behind the enemy camp.");
        Assert.True(formed, "The dropped units formed no squad.");
        Assert.Null(brain.Military.Transport.Mission);
        Assert.True(AiGeometry.GetTile(transporter.Position).Y < HeliumTestMatch.WaterRows[0], "The transporter did not fly home.");
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Gets Helium's ground vehicles that stand outside a transporter behind the opponent's camp.</summary>
    /// <param name="match">The running match.</param>
    /// <returns>Their identifiers.</returns>
    private static Guid[] GetDropped(HeadlessMatch match) =>
        match.State.Map.Entities.OfType<Vehicle>()
            .Where(vehicle => vehicle.OwnerId == HeliumTestMatch.HeliumPlayerId && (vehicle.DefinitionId is ViperId or JeepId) &&
                vehicle.HitPoints > 0 && vehicle.ContainerEntityId is null &&
                AiGeometry.GetTile(vehicle.Position).Y > HeliumTestMatch.BackCliffRow)
            .Select(vehicle => vehicle.Id)
            .ToArray();
}
