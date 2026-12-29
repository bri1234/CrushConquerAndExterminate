/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameAi.AiBotHelium.Military;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Runs isolated military decisions on the existing cliff test map.</summary>
internal sealed class MilitaryTestScenario
{
    private readonly HeadlessMatch _match;
    private readonly HeliumRoles _roles;
    private readonly RegionGraph _regions;
    private readonly AiCommandSequenceSource _sequences = new();

    /// <summary>Gets the authoritative simulation state.</summary>
    public LockstepGameState State => _match.State;

    /// <summary>Gets the military commander under test.</summary>
    public MilitaryCommander Commander { get; } = new(4711);

    /// <summary>Gets the current home defense measurements.</summary>
    public HomeDefense Home { get; } = new();

    /// <summary>Creates a deployed base whose reserve is initially empty.</summary>
    public MilitaryTestScenario()
    {
        _match = HeliumTestMatch.Create(startingForce: HeadlessStartingForce.DeployedBase, map: HeliumTestMap.Cliff);
        HeliumBrain brain = HeliumTestMatch.Player(_match).Brain;
        _roles = brain.Roles!;
        _regions = brain.Regions!;
        foreach (MobileEntity unit in State.Map.Entities.OfType<MobileEntity>().Where(unit => unit.OwnerId == 1).ToArray())
        {
            State.Map.RemoveEntity(unit);
        }
    }

    /// <summary>Adds an owned jeep at a selected tile.</summary>
    /// <param name="column">The column.</param>
    /// <param name="row">The row.</param>
    /// <returns>The owned vehicle.</returns>
    public Vehicle AddJeep(int column, int row)
    {
        HeliumTestMatch.AddVehicle(_match, 1, 53, column, row);
        return State.Map.Entities.OfType<Vehicle>().Single(vehicle => vehicle.OwnerId == 1 &&
            AiGeometry.GetTile(vehicle.Position) == new Point(column, row));
    }

    /// <summary>Forms a retreating squad with an unfinished route out of the southern region.</summary>
    /// <returns>The squad and its only member.</returns>
    public (Squad Squad, Vehicle Member) CreateRetreater()
    {
        Vehicle member = AddJeep(70, 55);
        var (_, situation) = Observe();
        Commander.Roster.Update(situation, _roles, _regions, Home, new DamageMemory(), false);
        Squad squad = Assert.IsType<Squad>(Commander.Roster.FormSquad(Commander.Roster.Reserve, [member.Id]));
        Point stop = Home.GatheringPoint!.Value;
        squad.StartRoute(1, stop, SquadState.Retreating);
        member.AppendRouteWaypoint(AiGeometry.GetPosition(stop), 1);
        Commander.Roster.Retreat(squad);
        return (squad, member);
    }

    /// <summary>Runs a fresh decision and applies its accepted commands afterward.</summary>
    /// <param name="budget">The available command budget.</param>
    /// <returns>The accepted commands.</returns>
    public IReadOnlyList<GameCommand> Think(int budget = 8)
    {
        var (_, situation) = Observe();
        var (issuer, commands) = PrototypeTestScenario.Issuer(State, _sequences, budget);
        Commander.Think(issuer, situation, _roles, _regions, Home, new DamageMemory(), false);
        var executor = new GameCommandExecutor(State.Map, State.Production, State.Match);
        foreach (GameCommand command in commands)
        {
            Assert.True(State.IsCommandValid(command));
            executor.ApplyCommand(command);
        }

        return commands;
    }

    /// <summary>Moves a target in a test without advancing the clock or its followers.</summary>
    /// <param name="unit">The moving target.</param>
    /// <param name="tile">The new tile.</param>
    public static void Place(MobileEntity unit, Point tile)
    {
        unit.PlaceAt(FixedVector2.FromPixels(tile.X * 32 + 16, tile.Y * 32 + 16));
        unit.CompleteMovement();
    }

    /// <summary>Measures the current situation and home from detached observations.</summary>
    /// <returns>The current world and situation.</returns>
    private (AiWorldView World, Situation Situation) Observe()
    {
        AiWorldView world = PrototypeTestScenario.World(State);
        var situation = new Situation(world, world.CreateMapSnapshot(ignoreFogOfWar: true), _roles, _regions);
        Home.Update(world, situation, new DamageMemory(), _roles, _regions);
        return (world, situation);
    }
}
