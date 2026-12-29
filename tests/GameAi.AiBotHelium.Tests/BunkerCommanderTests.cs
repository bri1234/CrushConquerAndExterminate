/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameAi.AiBotHelium.Military;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies the bunker selection, repair priority, and separate escort lifecycle.</summary>
public sealed class BunkerCommanderTests
{
    /// <summary>Dispatch requires strictly more than four reserve members.</summary>
    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    public void ReserveThresholdIsStrict(int count, bool expected)
    {
        var scenario = new BunkerTestScenario(count);
        List<GameCommand> commands = scenario.Dispatch();
        Assert.Equal(expected, commands.Any(command => command.Kind == GameCommandKind.RepairBuilding));
        if (expected)
        {
            Squad escort = Assert.Single(scenario.Roster.EscortSquads);
            Assert.Equal(scenario.Technician.Id, escort.ProtectedTargetId);
            Assert.DoesNotContain(escort, scenario.Roster.ActiveSquads);
            Assert.Equal(SquadState.Escorting, escort.State);
        }
    }

    /// <summary>The ordinary military cycle invokes the bunker mission before assigning reserve attacks.</summary>
    [Fact]
    public void MilitaryCycleDispatchesBunkerTechnician()
    {
        var scenario = new BunkerTestScenario();
        var (situation, regions) = scenario.Observe();
        var (issuer, commands) = PrototypeTestScenario.Issuer(scenario.State, new AiCommandSequenceSource());
        var military = new MilitaryCommander(4711);
        military.Think(issuer, situation, scenario.Roles, regions, scenario.Home, new DamageMemory(), false);
        GameCommand entry = Assert.Single(commands, command => command.Kind == GameCommandKind.RepairBuilding);
        Assert.Equal(scenario.Bunker.Id, entry.TargetEntityId);
        Assert.Equal(scenario.Technician.Id, entry.UnitId);
        scenario.State.ApplyTick(1, commands);
        Assert.Equal(scenario.Bunker.Id, scenario.Technician.TargetEntityId);
    }

    /// <summary>Repairs, spent bunkers, command limits, and existing technician assignments prevent a duplicate mission.</summary>
    [Theory]
    [InlineData("repair")]
    [InlineData("opened")]
    [InlineData("budget")]
    [InlineData("assigned")]
    [InlineData("dormant")]
    public void UnavailableMissionIsNotDispatched(string reason)
    {
        var scenario = new BunkerTestScenario();
        if (reason == "opened")
        {
            scenario.Bunker.Open(1);
        }
        else if (reason == "assigned")
        {
            scenario.Technician.AssignAction(GameCoreLib.Actions.UnitActionKind.RepairBuilding,
                scenario.Bunker.Id, scenario.Technician.Position);
        }
        else if (reason == "dormant")
        {
            scenario.Technician.SetDormant(100);
        }

        Assert.Empty(scenario.Dispatch(reason == "repair", reason == "budget" ? 0 : 8));
        Assert.Empty(scenario.Roster.EscortSquads);
    }

    /// <summary>The retained base rectangle is extended by exactly thirty tiles, inclusive.</summary>
    [Theory]
    [InlineData(30, true)]
    [InlineData(31, false)]
    public void BunkerSearchUsesOriginalRectangleBoundary(int extension, bool expected)
    {
        var scenario = new BunkerTestScenario();
        scenario.Observe();
        BaseRectangle rectangle = Assert.IsType<BaseRectangle>(scenario.Home.Base);
        scenario.State.Map.RemoveEntity(scenario.Bunker);
        scenario.State.Map.AddEntity(new TechBunker(
            FixedVector2.FromPixels((rectangle.Right + extension) * 32, rectangle.Top * 32), 0, 18));
        Assert.Equal(expected, scenario.Dispatch().Any(command => command.Kind == GameCommandKind.RepairBuilding));
    }

    /// <summary>A disconnected bunker cannot be selected even when it lies near the base.</summary>
    [Fact]
    public void BunkerMustBeReachableByTechnicianAndReserve()
    {
        var scenario = new BunkerTestScenario();
        for (int row = 0; row < scenario.State.Map.HeightInTiles; row++)
        {
            scenario.State.Map.Tiles[30, row].Terrain = GameCoreLib.Enums.TerrainAttribute.Impassable;
        }

        Assert.Empty(scenario.Dispatch());
    }

    /// <summary>A detached second decision sees the technician's real order and avoids another assignment.</summary>
    [Fact]
    public void AcceptedMissionIsNotAssignedTwice()
    {
        var scenario = new BunkerTestScenario(10);
        GameCommand enter = Assert.Single(scenario.Dispatch(), command => command.Kind == GameCommandKind.RepairBuilding);
        scenario.State.ApplyTick(1, [enter]);
        Assert.Empty(scenario.Dispatch());
        Assert.Single(scenario.Roster.EscortSquads);
    }

    /// <summary>Escorts dissolve into the reserve when their technician is gone or no enemies remain near it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EscortReturnsWhenProtectionEnds(bool removeTechnician)
    {
        var scenario = new BunkerTestScenario();
        scenario.Dispatch();
        Assert.Single(scenario.Roster.EscortSquads);
        if (removeTechnician)
        {
            scenario.State.Map.RemoveEntity(scenario.Technician);
        }

        var (situation, _) = scenario.Observe();
        var (issuer, _) = PrototypeTestScenario.Issuer(scenario.State, new AiCommandSequenceSource());
        scenario.Commander.Lead(issuer, situation, scenario.Roster);
        Assert.Empty(scenario.Roster.EscortSquads);
        Assert.Equal(5, scenario.Roster.Reserve.Count);
    }

    /// <summary>An escort follows a moved technician and engages a nearby enemy after catching up.</summary>
    [Fact]
    public void EscortFollowsMovingTechnicianThenEngagesEnemy()
    {
        var scenario = new BunkerTestScenario();
        scenario.Dispatch();
        Squad escort = Assert.Single(scenario.Roster.EscortSquads);
        scenario.Technician.PlaceAt(FixedVector2.FromPixels(35 * 32, 16 * 32));
        scenario.Technician.CompleteMovement();
        MobileEntity enemy = scenario.AddUnit(53, 2, 36, 16, 200);
        var (situation, _) = scenario.Observe();
        var (issuer, commands) = PrototypeTestScenario.Issuer(scenario.State, new AiCommandSequenceSource());
        scenario.Commander.Lead(issuer, situation, scenario.Roster);
        Assert.NotEmpty(commands);
        Assert.All(commands, command => Assert.Equal(GameCommandKind.Move, command.Kind));
        Assert.Equal(new Microsoft.Xna.Framework.Point(35, 16), escort.RouteStop);

        foreach (Guid memberId in escort.Members)
        {
            MobileEntity member = scenario.State.Map.Entities.OfType<MobileEntity>().Single(unit => unit.Id == memberId);
            member.PlaceAt(FixedVector2.FromPixels(34 * 32, 16 * 32));
            member.CompleteMovement();
        }

        (situation, _) = scenario.Observe();
        (issuer, commands) = PrototypeTestScenario.Issuer(scenario.State, new AiCommandSequenceSource());
        scenario.Commander.Lead(issuer, situation, scenario.Roster);
        Assert.NotEmpty(commands);
        Assert.All(commands, command =>
        {
            Assert.Equal(GameCommandKind.Attack, command.Kind);
            Assert.Equal(enemy.Id, command.TargetEntityId);
        });
    }
}
