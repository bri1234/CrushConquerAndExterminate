/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Military;
using GameCoreLib;
using GameCoreLib.Ai.Support;
using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies moving retreat targets, renewed searches, route replacement, and new squad members.</summary>
public sealed class RetreatTests
{
    /// <summary>Follows a populated target's first member rather than a fixed center, without queuing obsolete destinations.</summary>
    [Fact]
    public void RetreatFollowsTheFirstMemberAsItMoves()
    {
        var scenario = new MilitaryTestScenario();
        var (squad, member) = scenario.CreateRetreater();
        Vehicle first = scenario.AddJeep(14, 14);
        scenario.AddJeep(26, 14);
        scenario.Think();

        Assert.Equal(first.Id, squad.FollowTargetId);
        Assert.Equal(new Point(14, 14), squad.RouteStop);
        Assert.NotEqual(scenario.Commander.Roster.Reserve.Center, squad.RouteStop);
        Assert.Empty(member.RouteWaypoints);
        Assert.Equal(SquadState.Retreating, squad.State);
        Assert.DoesNotContain(scenario.Think(), command => command.UnitId == member.Id);

        MilitaryTestScenario.Place(first, new Point(15, 15));
        Assert.Contains(scenario.Think(), command => command.UnitId == member.Id && command.Kind == GameCommandKind.Move);
        Assert.Equal(new Point(15, 15), squad.RouteStop);
        Assert.Empty(member.RouteWaypoints);
        Assert.Equal(SquadState.Retreating, squad.State);
    }

    /// <summary>Reselects a retreat target after ten seconds while the old waypoint route is still unfinished.</summary>
    [Fact]
    public void TargetSearchRunsWhileTheOldRouteIsStillActive()
    {
        var scenario = new MilitaryTestScenario();
        var (squad, member) = scenario.CreateRetreater();
        scenario.Think();
        Assert.Null(squad.FollowTargetId);
        Assert.NotEqual(0u, squad.PathId);
        Vehicle leader = scenario.AddJeep(14, 14);

        while (scenario.State.CurrentTick < MilitaryCommander.RetreatSearchTicks - GameRules.TicksPerSecond)
        {
            scenario.State.ApplyTick(scenario.State.CurrentTick + 1, []);
        }

        scenario.Think();
        Assert.Null(squad.FollowTargetId);
        Assert.NotEmpty(member.RouteWaypoints);
        while (scenario.State.CurrentTick < MilitaryCommander.RetreatSearchTicks)
        {
            scenario.State.ApplyTick(scenario.State.CurrentTick + 1, []);
        }

        Assert.NotEmpty(member.RouteWaypoints);
        scenario.Think();
        Assert.Equal(leader.Id, squad.FollowTargetId);
        Assert.Empty(member.RouteWaypoints);
        Assert.Equal(new Point(14, 14), squad.RouteStop);
    }

    /// <summary>Falls back to the empty reserve's waypoint after the followed member disappears.</summary>
    [Fact]
    public void LostTargetTriggersAnImmediateNewSearch()
    {
        var scenario = new MilitaryTestScenario();
        var (squad, member) = scenario.CreateRetreater();
        Vehicle leader = scenario.AddJeep(14, 14);
        scenario.Think();
        scenario.State.Map.RemoveEntity(leader);
        scenario.Think();

        Assert.Null(squad.FollowTargetId);
        Assert.Equal(scenario.Commander.Roster.Reserve.Center, squad.RouteStop);
        Assert.NotEqual(0u, squad.PathId);
        Assert.Single(member.RouteWaypoints);
    }

    /// <summary>Retains an accepted follow destination when a new destination cannot fit the command budget.</summary>
    [Fact]
    public void ExhaustedBudgetKeepsThePreviousFollowDestination()
    {
        var scenario = new MilitaryTestScenario();
        var (squad, _) = scenario.CreateRetreater();
        Vehicle leader = scenario.AddJeep(14, 14);
        scenario.Think();
        MilitaryTestScenario.Place(leader, new Point(15, 15));

        Assert.Empty(scenario.Think(budget: 0));
        Assert.Equal(new Point(14, 14), squad.RouteStop);
        scenario.Think(budget: 1);
        Assert.Equal(new Point(15, 15), squad.RouteStop);
    }

    /// <summary>
    /// Gives newly merged members the follow destination even while the target stands still. The game's formation
    /// keeps the destination of the member still driving there, so the newcomer may receive a tile beside it.
    /// </summary>
    [Fact]
    public void JoiningMembersReceiveTheAcceptedFollowDestination()
    {
        var scenario = new MilitaryTestScenario();
        var (squad, _) = scenario.CreateRetreater();
        scenario.AddJeep(14, 14);
        scenario.Think();
        Vehicle joining = scenario.AddJeep(72, 55);
        scenario.Think();
        var source = new Squad(keepsWhenEmpty: false);
        scenario.Commander.Roster.Reserve.Remove(joining.Id);
        source.Add(joining.Id);
        source.MoveMembersTo(squad);

        Assert.Contains(joining.Id, squad.UnroutedMembers);
        scenario.Think();
        Assert.Empty(squad.UnroutedMembers);
        Point destination = AiGeometry.GetTile(joining.Destination);
        Assert.InRange(Math.Abs(destination.X - squad.RouteStop.X), 0, 1);
        Assert.InRange(Math.Abs(destination.Y - squad.RouteStop.Y), 0, 1);
    }

    /// <summary>Replaces an obsolete waypoint route to an empty target instead of appending another stop.</summary>
    [Fact]
    public void AChangedEmptyTargetReplacesItsWaypointRoute()
    {
        var scenario = new MilitaryTestScenario();
        var (squad, member) = scenario.CreateRetreater();
        var (issuer, commands) = PrototypeTestScenario.Issuer(scenario.State, new GameCoreLib.Ai.AiCommandSequenceSource());

        Assert.True(SquadOrders.RetreatToPoint(squad, issuer, new Point(16, 16), 2));
        Assert.Equal(2, commands.Count);
        var executor = new GameCommandExecutor(scenario.State.Map, scenario.State.Production, scenario.State.Match);
        foreach (GameCommand command in commands)
        {
            executor.ApplyCommand(command);
        }

        Assert.Single(member.RouteWaypoints);
        Assert.Equal(2u, member.RoutePathId);
        Assert.Equal(new Point(16, 16), squad.RouteStop);
    }

    /// <summary>Keeps the old route intact unless both replacement commands fit the budget.</summary>
    /// <param name="budget">The insufficient replacement budget.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void WaypointReplacementWaitsForEnoughBudget(int budget)
    {
        var scenario = new MilitaryTestScenario();
        var (squad, member) = scenario.CreateRetreater();
        Point previous = squad.RouteStop;
        var (issuer, commands) = PrototypeTestScenario.Issuer(scenario.State,
            new GameCoreLib.Ai.AiCommandSequenceSource(), budget);

        Assert.False(SquadOrders.RetreatToPoint(squad, issuer, new Point(16, 16), 2));
        Assert.Empty(commands);
        Assert.Equal(previous, squad.RouteStop);
        Assert.Equal(1u, squad.PathId);
        Assert.Single(member.RouteWaypoints);
    }

    /// <summary>Joins the reserve only on arrival, even when a large terrain region contains both the squad and gathering point.</summary>
    [Fact]
    public void TheReservesRegionAloneDoesNotFinishARetreat()
    {
        var scenario = new MilitaryTestScenario();
        var (squad, member) = scenario.CreateRetreater();
        scenario.Think();

        Assert.Equal(scenario.Commander.Roster.Reserve.MainRegionId, squad.MainRegionId);
        Assert.Contains(squad, scenario.Commander.Roster.RetreatingSquads);
        Assert.DoesNotContain(member.Id, scenario.Commander.Roster.Reserve.Members);

        MilitaryTestScenario.Place(member, scenario.Home.GatheringPoint!.Value);
        scenario.Think();
        Assert.Empty(scenario.Commander.Roster.RetreatingSquads);
        Assert.Contains(member.Id, scenario.Commander.Roster.Reserve.Members);
    }
}
