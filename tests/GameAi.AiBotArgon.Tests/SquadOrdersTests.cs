/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers;
using GameAi.AiBotArgon.Managers.Combat;
using GameAi.AiBotArgon.Perception;
using GameAi.BuildingPlacement.Common;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies squad movement and target selection.</summary>
public sealed class SquadOrdersTests(Xunit.Abstractions.ITestOutputHelper output)
{
    /// <summary>A strong pod cannon protects one building, leaving the other open until reinforcements arrive.</summary>
    [Fact]
    public void OutmatchedSquadAttacksBeyondTowerRangeUntilMobileDefendersArrive()
    {
        LockstepGameState state = CreateState();
        var sequences = new AiCommandSequenceSource();
        var squad = new Squad(0);
        Point start = new(22, 35);
        for (int index = 0; index < 4; index++)
        {
            AddMobile(state, 59, 1, start + new Point(index * 2 - 3, 0));
        }

        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids);
        AddBuilding(state, camp.LongRangeTowerDefinitionId, new Point(9, 33));
        AddBuilding(state, camp.VehicleFactoryDefinitionId, new Point(15, 29));
        Point target = new(22, 29);
        StructureEntity station = AddBuilding(state, camp.PowerStationDefinitionId, target);
        CombatRoute? route = null;
        Decide(state, sequences, context =>
        {
            route = CombatRoute.Plan(context.World, 59, start, start, target, null, 0, _ => false)!.WithStaging(start);
            squad.Update(context, route, context.World.OwnUnitObservations, mayDepart: true);
        });
        Assert.Equal(SquadState.Advancing, squad.State);

        List<GameCommand> attack = Decide(state, sequences, context =>
            squad.Update(context, route!, context.World.OwnUnitObservations, mayDepart: true));
        Assert.True(squad.OwnPower < Squad.RetreatRatio * squad.EnemyPower);
        Assert.Equal(SquadState.Fighting, squad.State);
        Assert.NotEmpty(attack);
        Assert.All(attack, command => Assert.Equal(station.Id, command.TargetEntityId));

        AddMobile(state, camp.TankVehicleDefinitionId, 2, new Point(28, 35));
        Decide(state, sequences, context =>
            squad.Update(context, route!.WithStaging(new Point(42, 42)), context.World.OwnUnitObservations, mayDepart: true));
        Assert.Equal(SquadState.Retreating, squad.State);
    }

    /// <summary>Checks an outward move, a crossing, a tangent, a clear passage and a covered target.</summary>
    [Theory]
    [InlineData(5, 0, 15, 0, true)]
    [InlineData(-5, 0, 15, 0, false)]
    [InlineData(-8, 10, 8, 10, false)]
    [InlineData(-8, 11, 8, 11, true)]
    [InlineData(15, 0, 8, 0, false)]
    public void BypassAvoidsEnteringTowerRange(int x, int y, int endX, int endY, bool clear)
    {
        Assert.Equal(clear, SquadTargeting.CanBypass(new Point(x, y), new Point(endX, endY), Point.Zero, 10));
    }

    /// <summary>Adds an operational enemy structure at the given anchor.</summary>
    private static StructureEntity AddBuilding(LockstepGameState state, int definitionId, Point tile)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        StructureEntity structure = StructureFactory.Create(definition,
            definition.Footprint.GetAnchorPosition(tile.X, tile.Y), 2);
        state.Map.AddEntity(structure);
        return structure;
    }

    /// <summary>Runs the same twelve vehicles over open ground in one group and on two approaches.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OpenApproachDestroysTheOilTargetWithoutIsolatedLosses(bool split)
    {
        var state = CreateState();
        Point goal = new(35, 6);
        for (int i = 0; i < 12; i++) AddUnit(state, i);
        int tanker = CampBuildingSet.Resolve(GameSpriteFaction.Remnants).TankerDefinitionId;
        var target = AddMobile(state, tanker, 2, goal);
        var sequences = new AiCommandSequenceSource();
        var orders = new SquadOrders();
        FlankPlan? plan = null;
        int? main = null, wing = null;
        bool approaching = true;

        while (state.CurrentTick < 45 * GameRules.TicksPerSecond && target.HitPoints > 0)
        {
            var commands = Decide(state, sequences, context =>
            {
                var members = context.World.OwnUnitObservations.OrderBy(unit => unit.Id).ToArray();
                Assert.Equal(12, members.Length);
                if (InRange(members[..4], goal)) wing ??= state.CurrentTick;
                if (InRange(members[4..], goal)) main ??= state.CurrentTick;

                if (split && approaching)
                {
                    plan ??= Assert.IsType<FlankPlan>(FlankPlan.TryCreate(context, members, new Point(10, 6), goal));
                    approaching = plan.Advance(context, members, hit: false);
                    if (approaching) return;
                }

                if (main is null || wing is null)
                    orders.Move(context, members, goal);
                else
                    orders.Attack(context, members, SquadTargeting.FindCandidates(context.World, goal, members));
            });

            state.ApplyTick(state.CurrentTick + 1, commands);
            Advance(state, 4);
        }

        output.WriteLine($"Split {split}, arrival ticks {main} and {wing}, end {state.CurrentTick}");
        Assert.NotNull(main);
        Assert.NotNull(wing);
        Assert.InRange(Math.Abs(main.Value - wing.Value), 0, FlankPlan.MaximumDelay);
        Assert.True(target.HitPoints <= 0);
    }

    /// <summary>Measures when the group center first enters engagement range.</summary>
    private static bool InRange(AiMobileObservation[] units, Point goal)
    {
        Point center = new((int)units.Average(unit => AiGeometry.GetTile(unit.Position).X),
            (int)units.Average(unit => AiGeometry.GetTile(unit.Position).Y));
        int radius = SquadTargeting.EngagementRadiusInTiles;
        return SquadTargeting.SquaredDistance(center, goal) <= radius * radius;
    }

    /// <summary>A shared bridge or a delay beyond the limit keeps the army together.</summary>
    [Fact]
    public void FlankRequiresIndependentRoutesAndBoundedDelay()
    {
        Point[] direct = [.. Enumerable.Range(0, 25).Select(x => new Point(x, 0))];
        Point[] side = [.. direct.Select(p => new Point(p.X, Math.Min(p.X, 24 - p.X)))];
        Assert.True(FlankPlan.CanSplit(direct, side, 200, 200 + FlankPlan.MaximumDelay));
        Assert.False(FlankPlan.CanSplit(direct, side, 200, 201 + FlankPlan.MaximumDelay));

        side[12] = direct[12];
        Assert.False(FlankPlan.CanSplit(direct, side, 200, 200));
    }

    /// <summary>On open ground the wing moves independently, and contact cancels its separate orders.</summary>
    [Fact]
    public void FlankUsesSpareUnitsAndYieldsOnContact()
    {
        var state = CreateState();
        for (int i = 0; i < 12; i++) AddUnit(state, i);

        var commands = Decide(state, new AiCommandSequenceSource(), context =>
        {
            var members = context.World.OwnUnitObservations.ToArray();
            Point start = new(10, 6), end = new(35, 6);
            Assert.Null(FlankPlan.TryCreate(context, members[..11], start, end));
            var plan = Assert.IsType<FlankPlan>(FlankPlan.TryCreate(context, members, start, end));
            Assert.True(plan.Advance(context, members, hit: false));
            Assert.False(plan.Advance(context, members, hit: true));
        });

        Assert.Equal(4, commands.Count);
    }

    /// <summary>A wounded enemy beyond weapon range is pursued only when no threat is in reach.</summary>
    [Theory]
    [InlineData(3, true)]
    [InlineData(7, false)]
    public void MemberPrefersAClearShotBeforePursuit(int distance, bool canShoot)
    {
        LockstepGameState state = CreateState();
        AddUnit(state, 0);
        MobileEntity distant = AddMobile(state, 51, 2, new Point(14, 4));
        distant.ApplyDamage(distant.HitPoints - 1);
        MobileEntity nearer = AddMobile(state, 51, 2, new Point(4, 4 + distance));

        Decide(state, new AiCommandSequenceSource(), context =>
        {
            var members = context.World.OwnUnitObservations;
            var targets = SquadTargeting.FindCandidates(context.World, new Point(4, 4), members);
            Assert.Equal(distant.Id, targets[0].Id);
            var selected = SquadTargeting.ChooseFor(Assert.Single(members), targets, context.World.Spatial);
            Assert.Equal(canShoot ? nearer.Id : distant.Id, selected?.Id);
        });
    }

    /// <summary>An unarmed tanker in range does not distract a squad from an approaching fighter.</summary>
    [Fact]
    public void NearbyTankerDoesNotDistractFromThreat()
    {
        LockstepGameState state = CreateState();
        AddUnit(state, 0);
        MobileEntity threat = AddMobile(state, 51, 2, new Point(14, 4));
        int tanker = CampBuildingSet.Resolve(GameSpriteFaction.Remnants).TankerDefinitionId;
        AddMobile(state, tanker, 2, new Point(4, 7));

        Decide(state, new AiCommandSequenceSource(), context =>
        {
            var members = context.World.OwnUnitObservations;
            var targets = SquadTargeting.FindCandidates(context.World, new Point(4, 4), members);
            Assert.Equal(2, targets.Count);
            var selected = SquadTargeting.ChooseFor(Assert.Single(members), targets, context.World.Spatial);
            Assert.Equal(threat.Id, selected?.Id);
        });
    }

    /// <summary>The same two attackers threaten infantry and vehicles differently.</summary>
    [Theory]
    [InlineData(6, 53)]
    [InlineData(51, 54)]
    public void SquadCompositionChangesThreatOrder(int memberId, int expectedEnemyId)
    {
        LockstepGameState state = CreateState();
        AddMobile(state, memberId, 1, new Point(8, 8));
        AddMobile(state, 53, 2, new Point(11, 8));
        AddMobile(state, 54, 2, new Point(8, 11));

        Decide(state, new AiCommandSequenceSource(), context =>
        {
            var targets = SquadTargeting.FindCandidates(context.World, new Point(8, 8),
                context.World.OwnUnitObservations);
            Assert.Equal(expectedEnemyId, targets[0].Unit?.DefinitionId);
        });
    }

    /// <summary>Measures the damage and cost of one raid against an exposed tanker with a passive opponent.</summary>
    [Fact]
    public void ExposedOilTankerCanBeRaidedWithoutLosingVehicles()
    {
        var state = CreateState();
        var raid = new GroundRaid();
        var sequences = new AiCommandSequenceSource();
        var first = AddMobile(state, 54, 1, new Point(4, 6));
        var second = AddMobile(state, 54, 1, new Point(6, 6));
        int tanker = CampBuildingSet.Resolve(GameSpriteFaction.Remnants).TankerDefinitionId;
        var target = AddMobile(state, tanker, 2, new Point(20, 6));
        bool departed = false;
        while (state.CurrentTick < 70 * GameRules.TicksPerSecond && target.HitPoints > 0)
        {
            var commands = Decide(state, sequences, context =>
                raid.Update(context, context.World.OwnUnitObservations.ToArray(), 0, null));
            if (departed && raid.Members.Count == 0) break;

            departed |= raid.Members.Count == 2;
            state.ApplyTick(state.CurrentTick + 1, commands);
            Advance(state, 4);
        }

        output.WriteLine($"Raid ended at {state.CurrentTick} with {target.HitPoints} hit points left");
        Assert.True(departed);
        Assert.True(first.HitPoints > 0 && second.HitPoints > 0);
        Assert.True(target.HitPoints <= 0);
    }

    /// <summary>A surplus pair can raid an exposed tanker and stops when an escort arrives.</summary>
    [Fact]
    public void GroundRaidReleasesThePairWhenGuardsArrive()
    {
        var state = CreateState();
        var raid = new GroundRaid();
        var sequences = new AiCommandSequenceSource();
        AddUnit(state, 0);
        AddUnit(state, 1);
        var target = new Point(20, 6);
        int tanker = CampBuildingSet.Resolve(GameSpriteFaction.Remnants).TankerDefinitionId;
        AddMobile(state, tanker, 2, target);

        Decide(state, sequences, context =>
        {
            var members = context.World.OwnUnitObservations.ToArray();
            raid.Update(context, members, 1, null);
            Assert.Empty(raid.Members);
            raid.Update(context, members, 0, null);
            Assert.Empty(raid.Members);
        });

        Advance(state, 5 * GameRules.TicksPerSecond);
        Decide(state, sequences, context =>
            raid.Update(context, context.World.OwnUnitObservations.ToArray(), 0, null));
        Assert.Equal(2, raid.Members.Count);

        AddMobile(state, 54, 2, new Point(18, 8));
        Advance(state, 5 * GameRules.TicksPerSecond);
        Decide(state, sequences, context =>
            raid.Update(context, context.World.OwnUnitObservations.ToArray(), 0, null));
        Assert.Empty(raid.Members);
    }

    /// <summary>An air raid already heading to an oil route keeps the ground squad together.</summary>
    [Fact]
    public void GroundRaidSkipsAirObjective()
    {
        var state = CreateState();
        var raid = new GroundRaid();
        AddUnit(state, 0);
        AddUnit(state, 1);
        int tanker = CampBuildingSet.Resolve(GameSpriteFaction.Remnants).TankerDefinitionId;
        AddMobile(state, tanker, 2, new Point(20, 6));

        var sequences = new AiCommandSequenceSource();
        for (int i = 0; i < 2; i++)
        {
            Decide(state, sequences, context =>
                raid.Update(context, context.World.OwnUnitObservations.ToArray(), 0, new Point(20, 7)));
            Advance(state, 5 * GameRules.TicksPerSecond);
        }

        Assert.Empty(raid.Members);
    }

    /// <summary>Adds a mobile unit at a distinct test position.</summary>
    private static MobileEntity AddMobile(LockstepGameState state, int definitionId, int player, Point tile)
    {
        var id = ArgonTestMatch.FixtureId(42, tile.X * 100 + tile.Y);
        MobileEntity unit = UnitFactory.Create(UnitDefinitionCatalog.Get(definitionId),
            AiGeometry.GetPosition(tile), player, id, 0);
        state.Map.AddEntity(unit);
        return unit;
    }

    /// <summary>Adding a unit to a gathered squad gives only that newcomer a free destination.</summary>
    [Fact]
    public void GrowingSquadKeepsItsParkedFormation()
    {
        LockstepGameState state = CreateState();
        MobileEntity[] parked = Enumerable.Range(0, 32).Select(index => AddUnit(state, index)).ToArray();
        var sequences = new AiCommandSequenceSource();
        var squad = new Squad(0);
        CombatRoute? route = null;
        List<GameCommand> initial = Decide(state, sequences, context =>
        {
            route = CombatRoute.Plan(context.World, 51, new Point(4, 4), new Point(4, 4),
                new Point(50, 50), null, 0, _ => false);
            Assert.NotNull(route);
            squad.Update(context, route, context.World.OwnUnitObservations, mayDepart: false);
        });
        Assert.Equal(parked.Length, initial.Count);
        ParkAtDestinations(state, initial);
        FixedVector2[] positions = parked.Select(unit => unit.Position).ToArray();
        Assert.Contains(parked, unit => Distance(unit.Position, route!.Staging) > 2);

        MobileEntity newcomer = AddUnit(state, 32);
        Assert.Empty(Decide(state, sequences, context =>
            squad.Update(context, route!, context.World.OwnUnitObservations, mayDepart: false)));
        Advance(state, 5 * GameRules.TicksPerSecond);

        List<GameCommand> added = Decide(state, sequences, context =>
            squad.Update(context, route!, context.World.OwnUnitObservations, mayDepart: false));

        GameCommand move = Assert.Single(added);
        Assert.Equal(newcomer.Id, move.UnitId);
        Assert.DoesNotContain(move.Destination, positions);
        state.ApplyTick(state.CurrentTick + 1, added);

        for (int tick = 0; tick < 600 && newcomer.Position != newcomer.Destination; tick++)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
            if (tick % (5 * GameRules.TicksPerSecond) == 0)
            {
                Assert.Empty(Decide(state, sequences, context =>
                    squad.Update(context, route!, context.World.OwnUnitObservations, mayDepart: false)));
            }
            Assert.Equal(positions, parked.Select(unit => unit.Position));
        }

        Assert.Equal(move.Destination, newcomer.Position);
        Advance(state, 5 * GameRules.TicksPerSecond);
        Assert.Empty(Decide(state, sequences, context =>
            squad.Update(context, route!, context.World.OwnUnitObservations, mayDepart: false)));
        Assert.Equal(positions, parked.Select(unit => unit.Position));
    }

    /// <summary>A member at the arrival boundary stays parked while an outsider receives an order.</summary>
    /// <param name="radius">The arrival radius for gathering or ordinary movement.</param>
    [Theory]
    [InlineData(2)]
    [InlineData(Squad.GatherRadiusInTiles)]
    public void RepeatMoveUsesTheArrivalRadiusAndSelectsOnlyStragglers(int radius)
    {
        LockstepGameState state = CreateState();
        MobileEntity parked = AddUnit(state, 0);
        var sequences = new AiCommandSequenceSource();
        var orders = new SquadOrders();
        var destination = new Point(24, 24);
        ParkAtDestinations(state, Decide(state, sequences, context =>
            orders.Move(context, context.World.OwnUnitObservations, destination, radius)));
        parked.PlaceAt(AiGeometry.GetPosition(new Point(destination.X + radius, destination.Y)));
        parked.CompleteMovement();
        MobileEntity straggler = AddUnit(state, 1);
        straggler.PlaceAt(AiGeometry.GetPosition(new Point(destination.X + radius + 1, destination.Y)));
        straggler.CompleteMovement();
        Advance(state, 5 * GameRules.TicksPerSecond);

        List<GameCommand> repeated = Decide(state, sequences, context =>
            orders.Move(context, context.World.OwnUnitObservations, destination, radius));

        Assert.Equal(straggler.Id, Assert.Single(repeated).UnitId);
    }

    /// <summary>
    /// A member that the formation sent to a tile beyond the arrival radius stays there and counts as arrived, while a
    /// straggler receives an order.
    /// </summary>
    [Fact]
    public void MemberOnAFarFormationTileGetsNoNewOrder()
    {
        LockstepGameState state = CreateState();
        MobileEntity member = AddUnit(state, 0);
        var sequences = new AiCommandSequenceSource();
        var orders = new SquadOrders();
        var destination = new Point(24, 24);
        const int Radius = 2;
        state.ApplyTick(state.CurrentTick + 1, Decide(state, sequences, context =>
            orders.Move(context, context.World.OwnUnitObservations, destination, Radius)));

        // The game places a large army's late members beyond the radius; the member receives such a tile here.
        var far = new Point(destination.X + Radius + 4, destination.Y);
        member.AssignDestination(AiGeometry.GetPosition(far));
        Assert.Empty(Decide(state, sequences, context =>
            orders.Move(context, context.World.OwnUnitObservations, destination, Radius)));
        member.PlaceAt(AiGeometry.GetPosition(far));
        member.CompleteMovement();
        MobileEntity straggler = AddUnit(state, 1);
        Advance(state, 5 * GameRules.TicksPerSecond);

        bool hasArrived = false;
        List<GameCommand> repeated = Decide(state, sequences, context =>
        {
            orders.Move(context, context.World.OwnUnitObservations, destination, Radius);
            hasArrived = orders.HasArrived(
                context.World.OwnUnitObservations.Single(unit => unit.Id == member.Id), destination, Radius);
        });

        Assert.Equal(straggler.Id, Assert.Single(repeated).UnitId);
        Assert.True(hasArrived);
    }

    /// <summary>A member already heading into the gathering radius keeps its path when others need orders.</summary>
    [Fact]
    public void RepeatMoveKeepsAnApproachingMembersPath()
    {
        LockstepGameState state = CreateState();
        MobileEntity approaching = AddUnit(state, 0);
        var sequences = new AiCommandSequenceSource();
        var orders = new SquadOrders();
        var destination = new Point(24, 24);
        List<GameCommand> initial = Decide(state, sequences, context =>
            orders.Move(context, context.World.OwnUnitObservations, destination, Squad.GatherRadiusInTiles));
        ParkAtDestinations(state, initial);
        Advance(state, 5 * GameRules.TicksPerSecond);
        approaching.PlaceAt(AiGeometry.GetPosition(new Point(12, 12)));
        FixedVector2 target = AiGeometry.GetPosition(new Point(28, 24));
        approaching.AssignDestination(target);
        approaching.SetNavigationPath([AiGeometry.GetPosition(new Point(13, 13)), target]);
        FixedVector2[] path = approaching.NavigationPath.ToArray();
        MobileEntity newcomer = AddUnit(state, 1);

        List<GameCommand> repeated = Decide(state, sequences, context =>
            orders.Move(context, context.World.OwnUnitObservations, destination, Squad.GatherRadiusInTiles));

        Assert.Equal(newcomer.Id, Assert.Single(repeated).UnitId);
        Assert.Equal(target, approaching.Destination);
        Assert.Equal(path, approaching.NavigationPath);
    }

    /// <summary>A changed gathering point moves every member immediately, including parked members.</summary>
    [Fact]
    public void ChangedGatheringPointMovesTheWholeGroup()
    {
        LockstepGameState state = CreateState();
        MobileEntity[] units = Enumerable.Range(0, 8).Select(index => AddUnit(state, index)).ToArray();
        var sequences = new AiCommandSequenceSource();
        var orders = new SquadOrders();
        ParkAtDestinations(state, Decide(state, sequences, context =>
            orders.Move(context, context.World.OwnUnitObservations, new Point(24, 24), Squad.GatherRadiusInTiles)));

        List<GameCommand> changed = Decide(state, sequences, context =>
            orders.Move(context, context.World.OwnUnitObservations, new Point(40, 40), Squad.GatherRadiusInTiles));

        Assert.Equal(units.Select(unit => unit.Id).Order(), changed.Select(command => command.UnitId).Order());
        Assert.All(changed, command => Assert.True(Distance(command.Destination, new Point(40, 40)) <= 2));
    }

    /// <summary>Runs one decision with fresh observations and captures its validated movement commands.</summary>
    private static List<GameCommand> Decide(LockstepGameState state, AiCommandSequenceSource sequences,
        Action<DecisionContext> decide)
    {
        var scope = new AiDecisionScope();
        var world = new AiWorldView(state, state.Production.Players[1], scope);
        var accepted = new List<GameCommand>();
        var commands = new AiCommandIssuer(state, 1, sequences, command =>
        {
            accepted.Add(command);
            return true;
        }, 10, scope);
        var model = new WorldModel();
        model.Update(world);
        try
        {
            decide(new DecisionContext(world, commands, model, []));
        }
        finally
        {
            scope.Invalidate();
        }
        return accepted;
    }

    /// <summary>Creates an empty map with a passive opponent far from the gathering point.</summary>
    private static LockstepGameState CreateState()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, 42);
        MobileEntity enemy = UnitFactory.Create(UnitDefinitionCatalog.Get(51),
            AiGeometry.GetPosition(new Point(60, 60)), 2, new Guid(999, 0, 0, new byte[8]), 0);
        state.Map.AddEntity(enemy);
        return state;
    }

    /// <summary>Adds a vehicle with a normal production identifier and a distinct starting position.</summary>
    private static MobileEntity AddUnit(LockstepGameState state, int index)
    {
        Guid id = ProductionSystem.CreateProducedEntityId(
            new Guid("00000001-0001-0000-0100-00000000005a"), 1, index);
        MobileEntity unit = UnitFactory.Create(UnitDefinitionCatalog.Get(51),
            AiGeometry.GetPosition(new Point(4 + index % 8 * 2, 4 + index / 8 * 2)), 1, id, 0);
        state.Map.AddEntity(unit);
        return unit;
    }

    /// <summary>Applies initial group orders and places the units on their assigned slots.</summary>
    private static void ParkAtDestinations(LockstepGameState state, List<GameCommand> commands)
    {
        state.ApplyTick(state.CurrentTick + 1, commands);
        foreach (GameCommand command in commands)
        {
            var unit = (MobileEntity)state.Map.Entities.Single(entity => entity.Id == command.UnitId);
            unit.PlaceAt(command.Destination);
            unit.CompleteMovement();
        }
    }

    /// <summary>Advances a bounded number of simulation ticks without new commands.</summary>
    private static void Advance(LockstepGameState state, int ticks)
    {
        for (int tick = 0; tick < ticks; tick++)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }
    }

    /// <summary>Gets the Chebyshev distance from a world position to a tile.</summary>
    private static int Distance(FixedVector2 position, Point tile)
    {
        Point cell = AiGeometry.GetTile(position);
        return Math.Max(Math.Abs(cell.X - tile.X), Math.Abs(cell.Y - tile.Y));
    }
}
