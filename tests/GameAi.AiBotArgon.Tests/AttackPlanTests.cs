/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers;
using GameAi.AiBotArgon.Managers.Combat;
using GameAi.AiBotArgon.Managers.Scout;
using GameAi.AiBotArgon.Managers.Strategy;
using GameAi.AiBotArgon.Perception;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Production;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies Argon's full vision and how its army plans, gathers and spreads for an attack.</summary>
public sealed class AttackPlanTests
{
    /// <summary>Only armed towers within the clearing radius affect the choice of attackers.</summary>
    [Fact]
    public void ExpectedTowersIncludeTheBoundaryAndRequireAGoal()
    {
        Point goal = new(50, 50);
        RememberedStructure edge = Tower(new Point(goal.X + Squad.ClearRadiusInTiles, goal.Y));
        RememberedStructure outside = Tower(new Point(goal.X + Squad.ClearRadiusInTiles + 1, goal.Y));

        Assert.Single(ArmyThreats.TowersAt([edge, outside], goal));
        Assert.Empty(ArmyThreats.TowersAt([outside], goal));
        Assert.Empty(ArmyThreats.TowersAt([edge], null));
    }

    /// <summary>The army only plans for towers that can fire in their last observed state.</summary>
    [Theory]
    [InlineData(StructureState.Constructing)]
    [InlineData(StructureState.Recycling)]
    public void InactiveTowersDoNotDefendTheCamp(StructureState state)
    {
        RememberedStructure tower = Tower(EnemyStart) with { State = state };
        var defenders = new CombatForce();
        defenders.Add(tower);

        Assert.Equal(0, defenders.HitPoints);
        Assert.Equal(0, CombatPower.Of(tower, againstAir: false));
        Assert.Empty(ArmyThreats.TowersAt([tower], EnemyStart));
    }

    /// <summary>The player of the passive opponent in <see cref="ArgonTestMatch"/>.</summary>
    private const int EnemyPlayerId = ArgonPlayerId + 1;

    /// <summary>The start tile of the passive opponent in <see cref="ArgonTestMatch"/>.</summary>
    private static readonly Point EnemyStart = new(100, 100);

    /// <summary>Under fog Argon knows the enemy's start and units at once, and it orders no scout.</summary>
    [Fact]
    public void FullVisionKnowsTheEnemyUnderFogWithoutAScout()
    {
        HeadlessMatch match = Create(fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight, fullVision: true);

        Assert.Equal(StartPositionStatus.Occupied, Model(match).EnemyStarts.Single().Status);
        Assert.NotEmpty(Model(match).EnemyUnits);
        Assert.Empty(Model(match).Current!.VisibleEnemyUnits);

        for (int decision = 0; decision < 200; decision++)
        {
            AdvanceDecision(match);
        }

        Assert.Empty(Player(match).Commander.Managers.OfType<ScoutManager>().Single().AssignedUnitIds);
    }

    /// <summary>A unit destroyed out of sight is gone from the knowledge in the next decision.</summary>
    [Fact]
    public void FullVisionForgetsAUnitDestroyedOutOfSight()
    {
        HeadlessMatch match = Create(fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight, fullVision: true);
        AdvanceDecision(match);
        MobileEntity victim =match.State.Map.Entities.OfType<MobileEntity>().First(unit => unit.OwnerId == EnemyPlayerId);
        Assert.Contains(Model(match).EnemyUnits, unit => unit.Id == victim.Id);

        match.State.Map.RemoveEntity(victim);
        AdvanceDecision(match);

        Assert.DoesNotContain(Model(match).EnemyUnits, unit => unit.Id == victim.Id);
    }

    /// <summary>Defenders rated against the army share its scale: the same force has the army's strength.</summary>
    [Fact]
    public void RateExpressesTheDefenseOnTheArmysScale()
    {
        CombatDefinition combat = CombatDefinitionCatalog.Get(
            CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids).LightAssaultVehicleDefinitionId);
        CombatForce army = Force(combat, 10);
        int armyPower = CombatForce.Compare(army, new CombatForce()).Own;

        Assert.Equal(armyPower, AttackDecision.Rate(army, armyPower, Force(combat, 10)));
        Assert.Equal(armyPower / 2, AttackDecision.Rate(army, armyPower, Force(combat, 5)));
        Assert.Equal(0, AttackDecision.Rate(army, armyPower, new CombatForce()));
        Assert.True(AttackDecision.Rate(new CombatForce(), 0, Force(combat, 5)) > 0);
    }

    /// <summary>A place whose route passes too many towers is left out for a while and then comes back.</summary>
    [Fact]
    public void DefendedRouteRestsForAWhile()
    {
        var decision = new AttackDecision();
        var place = new Point(50, 50);

        decision.MarkRouteDefended(place, 100);

        Assert.True(decision.IsRouteDefended(place, 100 + AttackDecision.DefendedRouteRestTicks - 1));
        Assert.False(decision.IsRouteDefended(place, 100 + AttackDecision.DefendedRouteRestTicks));
        Assert.False(decision.IsRouteDefended(new Point(51, 50), 100));
    }

    /// <summary>The towers a route passes count toward the defense the army has to beat.</summary>
    [Fact]
    public void PassedTowersRaiseTheDefense()
    {
        HeadlessMatch match = Create(extraDefenders: 24);
        var scope = new AiDecisionScope();
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], scope);
        var commands = new AiCommandIssuer(match.State, ArgonPlayerId, new AiCommandSequenceSource(), _ => true, 0, scope);
        var model = new WorldModel();
        model.Update(world);
        var context = new DecisionContext(world, commands, model, []);
        CombatForce army = CombatForce.Of(world.OwnUnitObservations);
        int armyPower = CombatForce.Compare(army, new CombatForce()).Own;

        int without = AttackDecision.RateWithRoute(context, new Point(60, 60), [], army, armyPower);
        int with = AttackDecision.RateWithRoute(context, new Point(60, 60), [Tower(new Point(40, 40))], army, armyPower);
        scope.Invalidate();

        Assert.True(with > without, $"{with} is not above {without}");
    }

    /// <summary>On open ground the path leaves the reach of a tower that stands on the straight way.</summary>
    [Fact]
    public void RouteAvoidsATowerOnOpenGround()
    {
        HeadlessMatch match = Create();
        CombatRoute route = Plan(match, new Point(30, 60), new Point(100, 60), [Tower(new Point(65, 60))]);

        Assert.Empty(route.PassedTowers);
    }

    /// <summary>A tower in a corridor cannot be avoided, and the route reports it.</summary>
    [Fact]
    public void RouteReportsATowerItCannotAvoid()
    {
        HeadlessMatch match = Create(isRock: tile => tile.Y is >= 40 and <= 70 && tile.X is < 50 or > 56);
        RememberedStructure tower = Tower(new Point(53, 55));
        CombatRoute route = Plan(match, new Point(53, 30), new Point(53, 100), [tower]);

        Assert.Equal(tower, Assert.Single(route.PassedTowers));
    }

    /// <summary>A tower the squad clears at its target anyway is not reported as passed.</summary>
    [Fact]
    public void TowerAtTheTargetIsNotAPassedTower()
    {
        HeadlessMatch match = Create();
        CombatRoute route = Plan(match, new Point(30, 60), new Point(100, 60), [Tower(new Point(100, 60))]);

        Assert.Empty(route.PassedTowers);
    }

    /// <summary>The assembly point lies before the first armed structure along the path, not only before the target.</summary>
    [Fact]
    public void AssemblyPointLiesBeforeTheFirstTower()
    {
        HeadlessMatch match = Create();
        var tower = new Point(70, 60);
        CombatRoute route = Plan(match, new Point(10, 60), new Point(110, 60), [Tower(tower)]);

        Assert.True(route.AssemblyIndex >= 0);
        Point assembly = route.Waypoints[route.AssemblyIndex];
        Assert.True(SquadTargeting.SquaredDistance(assembly, tower) >
            CombatRoute.AssemblyDistanceInTiles * CombatRoute.AssemblyDistanceInTiles);
    }

    /// <summary>An armed enemy the squad only passes does not make it fight before the assembly point.</summary>
    [Fact]
    public void SquadDoesNotFightAnEnemyItOnlyPassesBeforeTheAssembly()
    {
        HeadlessMatch match = Create(extraDefenders: 24);
        AdvanceDecisions(match, 20);
        Combat(match).SetAttackTarget(EnemyStart);
        AdvanceDecision(match);
        CombatRoute route = Combat(match).Route!;
        Assert.True(route.AssemblyIndex >= 1);
        Point passed = route.Waypoints[route.AssemblyIndex - 1];
        AddTank(match, new Point(passed.X + 11, passed.Y - 11));

        bool sawEnemy = false;
        for (int decision = 0; decision < 400 && Combat(match).Squad!.WaypointIndex <= route.AssemblyIndex; decision++)
        {
            AdvanceDecision(match);
            Squad squad = Combat(match).Squad!;
            Assert.NotEqual(SquadState.Fighting, squad.State);
            sawEnemy |= squad.State == SquadState.Advancing && squad.EnemyPower > 0;
        }

        Assert.True(sawEnemy);
    }

    /// <summary>Beyond the assembly point the squad drives in lanes, so that it is much wider than a single group.</summary>
    [Fact]
    public void SquadSpreadsAcrossTheDirectionOfAttack()
    {
        HeadlessMatch match = Create(extraDefenders: 48);
        AdvanceDecisions(match, 20);
        Combat(match).SetAttackTarget(EnemyStart);

        double widest = 0;
        for (int decision = 0; decision < 900 && Combat(match).Squad?.State != SquadState.Fighting; decision++)
        {
            AdvanceDecision(match);
            if (Combat(match).Squad is { State: SquadState.Advancing } squad && Combat(match).Route is { } route &&
                squad.WaypointIndex >= route.AssemblyIndex && route.AssemblyIndex >= 0)
            {
                widest = Math.Max(widest, WidthAcross(match, squad, route));
            }
        }

        Assert.True(widest >= 2 * SquadFront.LaneSpacingInTiles, $"The squad was only {widest} tiles wide.");
    }

    /// <summary>A unit in a pocket does not make the whole map unreachable as long as another unit can be measured.</summary>
    [Fact]
    public void PocketedUnitDoesNotHideTheMapFromTheAttackDecision()
    {
        var pocket = new Point(40, 40);
        HeadlessMatch match = Create(isRock: tile => Math.Max(Math.Abs(tile.X - pocket.X), Math.Abs(tile.Y - pocket.Y)) == 2);
        UnitDefinition definition = UnitDefinitionCatalog.Get(
            CampBuildingSet.Resolve(GameSpriteFaction.Remnants).LightAssaultVehicleDefinitionId);
        match.State.Map.AddEntity(new Vehicle(AiGeometry.GetPosition(pocket), definition.MaximumHitPoints, ArgonPlayerId,
            definition.DefinitionId, definition.SpriteId));
        var scope = new AiDecisionScope();
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], scope);
        var commands = new AiCommandIssuer(match.State, ArgonPlayerId, new AiCommandSequenceSource(), _ => true, 0, scope);
        var context = new DecisionContext(world, commands, new WorldModel(), []);
        AiMobileObservation pocketed = world.OwnUnitObservations.Single(unit => AiGeometry.GetTile(unit.Position) == pocket);
        AiMobileObservation free = world.OwnUnitObservations.First(unit =>
            unit.Id != pocketed.Id && !unit.IsAirborne && unit.ContainerEntityId is null);

        var blinded = new AttackDecision();
        blinded.MeasureReach(world, [pocketed]);
        var measured = new AttackDecision();
        measured.MeasureReach(world, [pocketed, free]);

        Assert.False(blinded.IsOnGround(context, EnemyStart));
        Assert.True(measured.IsOnGround(context, EnemyStart));
        scope.Invalidate();
    }

    /// <summary>Gets how wide a squad stands across the line from its assembly point to its target, in tiles.</summary>
    private static double WidthAcross(HeadlessMatch match, Squad squad, CombatRoute route)
    {
        Point assembly = route.Waypoints[route.AssemblyIndex];
        double deltaX = route.Target.X - assembly.X;
        double deltaY = route.Target.Y - assembly.Y;
        double length = Math.Sqrt(deltaX * deltaX + deltaY * deltaY);
        double[] across = [.. match.State.Map.Entities.OfType<MobileEntity>()
            .Where(unit => squad.Members.Contains(unit.Id))
            .Select(unit => AiGeometry.GetTile(unit.Position))
            .Select(tile => (tile.Y * deltaX - tile.X * deltaY) / length)];
        return across.Max() - across.Min();
    }

    /// <summary>Plans a route for the Remnants' light assault vehicle on open terms.</summary>
    private static CombatRoute Plan(HeadlessMatch match, Point start, Point target,
        IReadOnlyCollection<RememberedStructure> structures)
    {
        var scope = new AiDecisionScope();
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], scope);
        int definitionId = CampBuildingSet.Resolve(GameSpriteFaction.Remnants).LightAssaultVehicleDefinitionId;
        CombatRoute route = CombatRoute.Plan(world, definitionId, start, start, target, regions: null, campRegionId: 0,
            isOnLane: _ => false, enemyStructures: structures)!;
        scope.Invalidate();
        return route;
    }

    /// <summary>Creates a remembered guard tower of the enemy at a tile.</summary>
    private static RememberedStructure Tower(Point tile)
    {
        int definitionId = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids).GuardTowerDefinitionId;
        FixedVector2 position = AiGeometry.GetPosition(tile);
        return new RememberedStructure(Guid.NewGuid(), EnemyPlayerId, definitionId, position, 1,
            BuildingDefinitionCatalog.Get(definitionId).MaximumHitPoints, StructureState.Operational, 0, 0);
    }

    /// <summary>Creates a force of equal unarmored vehicles.</summary>
    private static CombatForce Force(CombatDefinition combat, int count)
    {
        var force = new CombatForce();
        for (int index = 0; index < count; index++)
        {
            force.Add(combat, 100, 0, isAirborne: false, isStructure: false);
        }

        return force;
    }

    /// <summary>Adds a passive enemy tank at a tile.</summary>
    private static void AddTank(HeadlessMatch match, Point tile)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(
            CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids).TankVehicleDefinitionId);
        match.State.Map.AddEntity(new Vehicle(AiGeometry.GetPosition(tile), definition.MaximumHitPoints, EnemyPlayerId,
            definition.DefinitionId, definition.SpriteId));
    }

    /// <summary>Advances several think intervals.</summary>
    private static void AdvanceDecisions(HeadlessMatch match, int count)
    {
        for (int decision = 0; decision < count; decision++)
        {
            AdvanceDecision(match);
        }
    }

    /// <summary>Gets Argon's world model.</summary>
    private static WorldModel Model(HeadlessMatch match) => Player(match).Commander.WorldModel;

    /// <summary>Gets Argon's combat manager.</summary>
    private static CombatManager Combat(HeadlessMatch match) =>
        Player(match).Commander.Managers.OfType<CombatManager>().Single();
}
