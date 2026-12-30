/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.CampDefense;
using GameAi.AiBotArgon.Managers.Combat;
using GameAi.AiBotArgon.Managers.Strategy;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies the hand-over of units to the combat manager and the squad's attack and retreat.</summary>
public sealed class CombatTests
{
    /// <summary>The player of the passive opponent in <see cref="ArgonTestMatch"/>.</summary>
    private const int EnemyPlayerId = ArgonPlayerId + 1;

    /// <summary>The start tile of the passive opponent in <see cref="ArgonTestMatch"/>.</summary>
    private static readonly Point EnemyStart = new(100, 100);

    /// <summary>The first row of the corridor of <see cref="IsCorridorWall"/>.</summary>
    private const int CorridorTop = 40;

    /// <summary>Without an attack target the camp hands over nothing and the combat manager owns nothing.</summary>
    [Fact]
    public void WithoutTargetNothingIsHandedOver()
    {
        HeadlessMatch match = Create(extraDefenders: 24);
        for (int decision = 0; decision < 60; decision++)
        {
            AdvanceDecision(match);
            Assert.Empty(Combat(match).AssignedUnitIds);
            Assert.Empty(Defense(match).ReleasedUnitIds);
        }
    }

    /// <summary>
    /// With a target the camp keeps its demand and a margin of two fit defenders, hands the rest over, and no unit
    /// has two owners.
    /// </summary>
    [Fact]
    public void CampHandsOverItsSurplusOnly()
    {
        HeadlessMatch match = Create(extraDefenders: 24);
        AdvanceDecisions(match, 20);
        int before = Defense(match).AssignedUnitIds.Count;

        Combat(match).SetAttackTarget(EnemyStart);
        AdvanceDecision(match);

        Assert.NotEmpty(Combat(match).AssignedUnitIds);
        Assert.Empty(Defense(match).AssignedUnitIds.Intersect(Combat(match).AssignedUnitIds));
        Assert.Equal(before, Defense(match).AssignedUnitIds.Count + Combat(match).AssignedUnitIds.Count);
        Assert.Equal(Defense(match).DefenderDemand + 2, Defense(match).AssignedUnitIds.Count);
    }

    /// <summary>
    /// The staging point lies beyond the camp's region and off the traffic lanes, and the waypoints lie at most
    /// 15 tiles apart.
    /// </summary>
    [Fact]
    public void RouteStagesBeyondTheCampRegion()
    {
        HeadlessMatch match = Create(extraDefenders: 24, cliff: true);
        AdvanceDecisions(match, 20);
        Combat(match).SetAttackTarget(EnemyStart);
        AdvanceDecision(match);

        CombatRoute route = Combat(match).Route!;
        var regions = Player(match).Commander.WorldModel.Regions!;
        int campRegionId = Opening(match).Site!.RegionId;
        Assert.NotEqual(campRegionId, regions.GetRegionId(route.Staging.X, route.Staging.Y));
        Assert.True(route.Staging.Y > CliffRow);
        Assert.False(Defense(match).IsOnTrafficLane(route.Staging));
        Point previous = route.Staging;
        foreach (Point waypoint in route.Waypoints)
        {
            Assert.InRange(Math.Max(Math.Abs(waypoint.X - previous.X), Math.Abs(waypoint.Y - previous.Y)), 1,
                CombatRoute.WaypointSpacingInTiles);
            previous = waypoint;
        }

        Assert.InRange(Math.Max(Math.Abs(previous.X - EnemyStart.X), Math.Abs(previous.Y - EnemyStart.Y)), 0, 6);
    }

    /// <summary>
    /// A path shorter than the assembly distance has no assembly point, and its waypoints lead from the staging point to
    /// the target. Such a path made the planner read before the start of the path under fog, where an enemy came close
    /// to the camp.
    /// </summary>
    [Fact]
    public void ShortRouteHasWaypointsAfterTheStagingPoint()
    {
        HeadlessMatch match = Create();
        var scope = new AiDecisionScope();
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], scope);
        int definitionId = CampBuildingSet.Resolve(GameSpriteFaction.Remnants).LightAssaultVehicleDefinitionId;
        var start = new Point(64, 60);
        var target = new Point(68, 60);

        CombatRoute route = CombatRoute.Plan(world, definitionId, start, start, target, regions: null, campRegionId: 0,
            isOnLane: _ => false)!;

        Assert.Equal(-1, route.AssemblyIndex);
        Assert.Equal(target, route.Waypoints[^1]);
        Assert.All(route.Waypoints, waypoint => Assert.InRange(waypoint.X, start.X, target.X));
    }

    /// <summary>
    /// Toward a target behind a long corridor seven tiles wide, the staging point does not lie in the corridor, where the
    /// gathering squad would close it, but on open ground before it and off the traffic lanes.
    /// </summary>
    [Fact]
    public void RouteStagesOnOpenGroundBeforeACorridor()
    {
        HeadlessMatch match = Create(extraDefenders: 24, isRock: IsCorridorWall);
        AdvanceDecisions(match, 20);
        Combat(match).SetAttackTarget(EnemyStart);
        AdvanceDecision(match);

        CombatRoute route = Combat(match).Route!;
        Assert.True(route.Staging.Y <= CorridorTop - CombatRoute.StagingClearanceInTiles + 2,
            $"The staging point {route.Staging} lies in the corridor or at its mouth.");
        Assert.False(Defense(match).IsOnTrafficLane(route.Staging));
    }

    /// <summary>
    /// At least eight vehicles of two speeds gather, come within 20 tiles of the target within ten seconds of each
    /// other, and destroy every structure of a static camp with one tower.
    /// </summary>
    [Fact]
    public void SquadDestroysAStaticCampWithOneTower()
    {
        HeadlessMatch match = Create(extraDefenders: 20, tankDefenders: 6);
        AddStaticCamp(match, withTower: true);
        AdvanceDecisions(match, 20);
        Combat(match).SetAttackTarget(EnemyStart);

        int? departing = null;
        List<MobileEntity>? departed = null;
        var arrivals = new Dictionary<Guid, int>();
        for (int decision = 0; decision < 900 && !match.IsComplete && EnemyStructureCount(match) > 0; decision++)
        {
            AdvanceUntilDecided(match);
            Squad? squad = Combat(match).Squad;
            if (departing is null && squad?.State == SquadState.Advancing)
            {
                departing = squad.Members.Count;
                departed = [.. match.State.Map.Entities.OfType<MobileEntity>().Where(unit => squad.Members.Contains(unit.Id))];
            }

            foreach (MobileEntity member in match.State.Map.Entities.OfType<MobileEntity>()
                         .Where(unit => squad?.Members.Contains(unit.Id) == true && !arrivals.ContainsKey(unit.Id)))
            {
                Point tile = AiGeometry.GetTile(member.Position);
                if (Math.Max(Math.Abs(tile.X - EnemyStart.X), Math.Abs(tile.Y - EnemyStart.Y)) <= 20)
                {
                    arrivals[member.Id] = match.State.CurrentTick;
                }
            }
        }

        Assert.Equal(0, EnemyStructureCount(match));
        Assert.True(departing >= 8, $"{departing} vehicles departed");
        Assert.Equal(2, departed!.Select(member => member.DefinitionId).Distinct().Count());
        Assert.InRange(arrivals.Values.Max() - arrivals.Values.Min(), 0, 10 * 20);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// Units waiting at the staging point join a squad out on its sortie once at least twelve of them, as many as the
    /// squad has, have gathered there and the squad has advanced or fought for thirty seconds at twice the strength of
    /// the enemies around it; never a gathering or retreating squad, and never one in an even fight.
    /// </summary>
    [Theory]
    [InlineData(nameof(SquadState.Fighting), 600, 6, 84, 3000, 0, true)]
    [InlineData(nameof(SquadState.Advancing), 600, 12, 12, 3000, 1500, true)]
    [InlineData(nameof(SquadState.Fighting), 599, 6, 84, 3000, 0, false)]
    [InlineData(nameof(SquadState.Fighting), 600, 6, 11, 3000, 0, false)]
    [InlineData(nameof(SquadState.Fighting), 600, 40, 20, 3000, 0, false)]
    [InlineData(nameof(SquadState.Fighting), 600, 6, 84, 3000, 1501, false)]
    [InlineData(nameof(SquadState.Gathering), 600, 6, 84, 3000, 0, false)]
    [InlineData(nameof(SquadState.Retreating), 600, 6, 84, 3000, 0, false)]
    public void WaitingUnitsReinforceASmallSquadOutOnItsSortie(string state, int stateTicks, int members,
        int gathered, int ownPower, int enemyPower, bool joins)
    {
        Assert.Equal(joins, Squad.IsReinforcementReady(Enum.Parse<SquadState>(state), stateTicks, members, gathered,
            ownPower, enemyPower));
    }

    /// <summary>
    /// A withdrawing squad is back once its centre is within the gather radius of the staging point, or after three
    /// minutes without enemies around it, when the units waiting there keep it farther away.
    /// </summary>
    [Theory]
    [InlineData(Squad.GatherRadiusInTiles, 0, 0, true)]
    [InlineData(Squad.GatherRadiusInTiles, 0, 500, true)]
    [InlineData(Squad.GatherRadiusInTiles + 2, Squad.WithdrawTimeoutTicks - 1, 0, false)]
    [InlineData(Squad.GatherRadiusInTiles + 2, Squad.WithdrawTimeoutTicks, 0, true)]
    [InlineData(Squad.GatherRadiusInTiles + 2, Squad.WithdrawTimeoutTicks, 500, false)]
    public void WithdrawingSquadIsBackNearTheStagingPointOrAfterItsTimeout(int distance, int withdrawTicks,
        int enemyPower, bool isBack)
    {
        Assert.Equal(isBack, Squad.IsBack(distance, withdrawTicks, enemyPower));
    }

    /// <summary>The army may grow a third beyond its limit while more resources than the idle limit stay unused.</summary>
    [Fact]
    public void UnusedResourcesRaiseTheArmyLimitByAThird()
    {
        HeadlessMatch match = Create(skill: MultiplayerAiSkill.Extreme, resources: 0);
        AdvanceDecision(match);
        Combat(match).SetAttackTarget(EnemyStart);
        AdvanceDecision(match);
        Assert.Equal(AttackDecision.ArmyLimitUnits, Combat(match).ArmyLimit);

        match.State.Production.Players[ArgonPlayerId].AddResources(AttackDecision.IdleResourcesLimit + 10000,
            isIncome: false);
        AdvanceDecision(match);
        Assert.Equal(AttackDecision.ArmyLimitUnits * 4 / 3, Combat(match).ArmyLimit);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A sudden loss of health does not stop a winning attack on an exposed camp.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SquadPressesItsAdvantageAfterTakingDamageInACamp(bool hasTower)
    {
        HeadlessMatch match = Create(extraDefenders: 20, tankDefenders: 6);
        AddStaticCamp(match, withTower: false);
        foreach (MobileEntity enemy in match.State.Map.Entities.OfType<MobileEntity>()
                     .Where(unit => unit.OwnerId == EnemyPlayerId).ToArray())
        {
            match.State.Map.RemoveEntity(enemy);
        }

        AdvanceDecisions(match, 20);
        Combat(match).SetAttackTarget(EnemyStart);

        for (int decision = 0; decision < 600 && Combat(match).Squad?.State != SquadState.Fighting; decision++)
        {
            AdvanceDecision(match);
        }

        Squad squad = Assert.IsType<Squad>(Combat(match).Squad);
        Assert.Equal(SquadState.Fighting, squad.State);
        while (match.State.CurrentTick - squad.StateTick < Squad.ExchangeWindowTicks / 2)
        {
            AdvanceDecision(match);
            Assert.Equal(SquadState.Fighting, squad.State);
        }

        if (hasTower)
        {
            int towerId = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids).LongRangeTowerDefinitionId;
            BuildingDefinition tower = BuildingDefinitionCatalog.Get(towerId);
            match.State.Map.AddEntity(StructureFactory.Create(tower, tower.Footprint.GetAnchorPosition(100, 94),
                EnemyPlayerId));
        }

        foreach (MobileEntity member in match.State.Map.Entities.OfType<MobileEntity>()
                     .Where(unit => squad.Members.Contains(unit.Id)))
        {
            member.ApplyDamage(member.HitPoints / 4);
        }

        AdvanceDecision(match);
        Assert.Equal(hasTower, squad.EnemyPower > 0);
        Assert.True(squad.OwnPower >= Squad.AttackRatio * squad.EnemyPower,
            $"{squad.Members.Count} attackers with strength {squad.OwnPower} against {squad.EnemyPower}");
        Assert.Equal(SquadState.Fighting, squad.State);
        for (int decision = 0; decision < 500 && !match.IsComplete && EnemyStructureCount(match) > 0; decision++)
        {
            AdvanceUntilDecided(match);
            Assert.NotEqual(SquadState.Retreating, squad.State);
        }

        Assert.Equal(0, EnemyStructureCount(match));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A squad facing a clearly stronger force retreats to the staging point and loses at most a third of its value.</summary>
    [Fact]
    public void SquadRetreatsFromAStrongerForce()
    {
        HeadlessMatch match = Create(extraDefenders: 24);
        int tankId = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids).TankVehicleDefinitionId;
        for (int index = 0; index < 20; index++)
        {
            AddUnit(match, EnemyPlayerId, tankId, new Point(94 + index % 5 * 3, 94 + index / 5 * 3));
        }

        AdvanceDecisions(match, 20);
        Combat(match).SetAttackTarget(EnemyStart);
        Dictionary<Guid, int>? departed = null;
        bool retreated = false;
        for (int decision = 0; decision < 600; decision++)
        {
            AdvanceDecision(match);
            Squad? squad = Combat(match).Squad;
            if (departed is null && squad?.State == SquadState.Advancing)
            {
                departed = match.State.Map.Entities.OfType<MobileEntity>()
                    .Where(unit => squad.Members.Contains(unit.Id))
                    .ToDictionary(unit => unit.Id, unit => ProductionDefinitionCatalog.Get(unit.DefinitionId).Cost);
            }

            retreated |= squad?.State == SquadState.Retreating;
            if (retreated && squad?.State == SquadState.Gathering)
            {
                break;
            }
        }

        Assert.True(retreated);
        Assert.Equal(SquadState.Gathering, Combat(match).Squad?.State);
        HashSet<Guid> living = [.. match.State.Map.Entities.OfType<MobileEntity>().Select(unit => unit.Id)];
        int lostValue = departed!.Where(member => !living.Contains(member.Key)).Sum(member => member.Value);
        Assert.InRange(lostValue, 0, departed!.Values.Sum() / 3);
    }

    /// <summary>A squad whose camp is lost fights a clearly stronger force instead of retreating to nowhere.</summary>
    [Fact]
    public void SquadWithoutACampFightsToTheEnd()
    {
        HeadlessMatch match = Create(extraDefenders: 24);
        int tankId = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids).TankVehicleDefinitionId;
        for (int index = 0; index < 20; index++)
        {
            AddUnit(match, EnemyPlayerId, tankId, new Point(94 + index % 5 * 3, 94 + index / 5 * 3));
        }

        AdvanceDecisions(match, 20);
        Combat(match).SetAttackTarget(EnemyStart);
        AdvanceDecision(match);
        Assert.NotEmpty(Combat(match).AssignedUnitIds);
        foreach (StructureEntity structure in match.State.Map.Entities.OfType<StructureEntity>()
                     .Where(structure => structure.OwnerId == ArgonPlayerId).ToArray())
        {
            match.State.Map.RemoveEntity(structure);
        }

        bool fought = false;
        bool retreated = false;
        for (int decision = 0; decision < 600 && !match.IsComplete && Combat(match).AssignedUnitIds.Count > 0; decision++)
        {
            AdvanceUntilDecided(match);
            fought |= Combat(match).Squad?.State == SquadState.Fighting;
            retreated |= Combat(match).Squad?.State == SquadState.Retreating;
        }

        Assert.True(fought);
        Assert.False(retreated);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// The defenders a camp hands over when it is lost while the squad is out join the squad at once, because a squad
    /// that may not retreat never comes back to the staging point for them.
    /// </summary>
    [Fact]
    public void LostCampSendsItsLastDefendersAfterTheSquad()
    {
        HeadlessMatch match = Create(extraDefenders: 24);
        AdvanceDecisions(match, 20);
        Combat(match).SetAttackTarget(EnemyStart);
        for (int decision = 0; decision < 60 && Combat(match).Squad?.State != SquadState.Advancing; decision++)
        {
            AdvanceDecision(match);
        }

        Assert.Equal(SquadState.Advancing, Combat(match).Squad?.State);
        Assert.NotEmpty(Defense(match).AssignedUnitIds);
        int departed = Combat(match).Squad!.Members.Count;
        foreach (StructureEntity structure in match.State.Map.Entities.OfType<StructureEntity>()
                     .Where(structure => structure.OwnerId == ArgonPlayerId).ToArray())
        {
            match.State.Map.RemoveEntity(structure);
        }

        AdvanceDecision(match);
        AdvanceDecision(match);

        Assert.True(Combat(match).AssignedUnitIds.Count > departed);
        Assert.Equal(Combat(match).AssignedUnitIds.Order(), Combat(match).Squad!.Members.Order());
    }

    /// <summary>
    /// An enemy aircraft at the staging point, which none of the squad's vehicles can damage, does not hold the squad
    /// there in a fight it cannot take part in: the squad goes on and destroys the static camp.
    /// </summary>
    [Fact]
    public void SquadPassesAnAircraftItCannotDamage()
    {
        Assert.False(CanDamageAir(CampBuildingSet.Resolve(GameSpriteFaction.Remnants).LightAssaultVehicleDefinitionId));
        HeadlessMatch match = Create(extraDefenders: 24);
        AddStaticCamp(match, withTower: false);
        AdvanceDecisions(match, 20);
        Combat(match).SetAttackTarget(EnemyStart);
        AdvanceDecision(match);
        Point staging = Combat(match).Route!.Staging;
        Aircraft aircraft = AddFlyingAircraft(match, staging);

        for (int decision = 0; decision < 900 && !match.IsComplete && EnemyStructureCount(match) > 0; decision++)
        {
            // An aircraft without a destination lands, so this one keeps circling above the staging point.
            aircraft.AssignDestination(AiGeometry.GetPosition(
                new Point(staging.X + (decision % 2 == 0 ? 2 : -2), staging.Y)));
            AdvanceUntilDecided(match);
        }

        Assert.Equal(0, EnemyStructureCount(match));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// Intruders in the inner camp that the camp lacks defenders for make it recall a gathering squad, and the combat
    /// manager hands nothing over twice.
    /// </summary>
    [Fact]
    public void RecalledUnitsReturnToTheCamp()
    {
        HeadlessMatch match = Create(extraDefenders: 24);
        AdvanceDecisions(match, 20);
        Combat(match).SetAttackTarget(EnemyStart);
        AdvanceDecision(match);
        Guid[] handedOver = [.. Combat(match).AssignedUnitIds];

        Point inner = InnerPost(match);
        for (int index = 0; index < 16; index++)
        {
            AddUnit(match, EnemyPlayerId, LightAssaultVehicleId, inner);
        }

        for (int decision = 0; decision < 10 && !Defense(match).IsRecalling; decision++)
        {
            AdvanceDecision(match);
        }

        Assert.True(Defense(match).IsRecalling);
        AdvanceDecision(match);
        AdvanceDecision(match);

        Assert.Empty(Combat(match).AssignedUnitIds);
        Assert.All(handedOver.Where(IsAlive(match)), unitId => Assert.Contains(unitId, Defense(match).AssignedUnitIds));
    }

    /// <summary>
    /// A squad out on a sortie that the camp recalls records its end with a change back to gathering and no members, so
    /// that the review does not count the later losses of the recalled units as camp defenders toward the sortie.
    /// </summary>
    [Fact]
    public void RecalledSquadRecordsTheEndOfItsSortie()
    {
        var collector = new DecisionCollector();
        HeadlessMatch match = Create(extraDefenders: 24, observer: collector);
        AdvanceDecisions(match, 20);
        Combat(match).SetAttackTarget(EnemyStart);
        AdvanceDecisions(match, 15);
        Assert.Equal(SquadState.Advancing, Combat(match).Squad?.State);

        Point inner = InnerPost(match);
        for (int index = 0; index < 16; index++)
        {
            AddUnit(match, EnemyPlayerId, LightAssaultVehicleId, inner);
        }

        for (int decision = 0; decision < 10 && Combat(match).AssignedUnitIds.Count > 0; decision++)
        {
            AdvanceDecision(match);
        }

        Assert.Empty(Combat(match).AssignedUnitIds);
        AiDecisionRecord end = collector.Combat("SquadState").Last();
        Assert.Equal(nameof(SquadState.Gathering), end.Values["to"]);
        Assert.Equal(0, end.Values["members"]);
        Assert.Contains(collector.Combat("SortieEnded"), record => record.Tick == end.Tick);
    }

    /// <summary>
    /// An unarmed intruder in the inner camp, which the camp's own defenders outmatch, leaves a gathering squad alone.
    /// </summary>
    [Fact]
    public void UnarmedIntruderLeavesTheArmyAlone()
    {
        HeadlessMatch match = Create(extraDefenders: 24);
        AdvanceDecisions(match, 20);
        Combat(match).SetAttackTarget(EnemyStart);
        AdvanceDecision(match);
        Guid[] handedOver = [.. Combat(match).AssignedUnitIds];
        Assert.NotEmpty(handedOver);

        AddUnit(match, EnemyPlayerId, CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids).TankerDefinitionId,
            InnerPost(match));
        AdvanceDecision(match);
        Assert.True(Defense(match).ActiveThreats.ContainsKey(CampThreatTracker.InnerAreaId));
        for (int decision = 0; decision < 10; decision++)
        {
            Assert.False(Defense(match).IsRecalling);
            AdvanceDecision(match);
        }

        Assert.All(handedOver.Where(IsAlive(match)), unitId => Assert.Contains(unitId, Combat(match).AssignedUnitIds));
    }

    /// <summary>
    /// A player that lost every structure hands every defender to the army, and intruders that would recall the army
    /// to an intact camp do not.
    /// </summary>
    [Fact]
    public void LostCampHandsEveryUnitToTheArmy()
    {
        HeadlessMatch match = Create(extraDefenders: 24);
        AdvanceDecisions(match, 20);
        Combat(match).SetAttackTarget(EnemyStart);
        AdvanceDecision(match);
        Assert.NotEmpty(Defense(match).AssignedUnitIds);

        Point inner = InnerPost(match);
        for (int index = 0; index < 16; index++)
        {
            AddUnit(match, EnemyPlayerId, LightAssaultVehicleId, inner);
        }

        foreach (StructureEntity structure in match.State.Map.Entities.OfType<StructureEntity>()
                     .Where(structure => structure.OwnerId == ArgonPlayerId).ToArray())
        {
            match.State.Map.RemoveEntity(structure);
        }

        AdvanceDecision(match);
        AdvanceDecision(match);

        Assert.True(Player(match).Commander.Managers.OfType<StrategyManager>().Single().IsCampLost);
        Assert.False(Defense(match).IsRecalling);
        Assert.False(Defense(match).LacksDefenders);
        Assert.Empty(Defense(match).AssignedUnitIds);
        Assert.NotEmpty(Combat(match).AssignedUnitIds);
    }

    /// <summary>
    /// A camp whose threat demands more defenders than it has takes the gathering squad back without recalling it;
    /// a squad out on a sortie fights on, even when its fight near the camp raises the threat.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CampLackingDefendersTakesOnlyTheWaitingUnits(bool isSquadOut)
    {
        HeadlessMatch match = Create(extraDefenders: 24);
        AdvanceDecisions(match, 20);
        Combat(match).SetAttackTarget(EnemyStart);
        AdvanceDecisions(match, isSquadOut ? 15 : 1);
        Guid[] owned = [.. Combat(match).AssignedUnitIds];
        Assert.Equal(isSquadOut ? SquadState.Advancing : SquadState.Gathering, Combat(match).Squad?.State);
        Guid[] deployed = isSquadOut ? [.. Combat(match).Squad!.Members] : [];

        // An arbitrary offset from staging can lie outside every monitored approach.
        var posts = Defense(match).AvailablePositions;
        int sector = posts.First(post => post.Kind != DefensePositionKind.Reserve).SectorId;
        int tankId = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids).TankVehicleDefinitionId;
        foreach (var post in posts.Where(post => post.SectorId == sector).Take(4))
        {
            AddUnit(match, EnemyPlayerId, tankId, post.Anchor);
        }

        AdvanceDecision(match);

        Assert.True(Defense(match).LacksDefenders);
        Assert.False(Defense(match).IsRecalling);
        if (isSquadOut)
        {
            // Stragglers left at staging are still available to the camp.
            Assert.NotEmpty(deployed);
            Assert.Equal(deployed.Where(IsAlive(match)).Order(), Combat(match).AssignedUnitIds.Order());
            return;
        }

        Assert.Empty(Combat(match).AssignedUnitIds);
        AdvanceDecision(match);
        Assert.All(owned.Where(IsAlive(match)), unitId => Assert.Contains(unitId, Defense(match).AssignedUnitIds));
    }

    /// <summary>
    /// A squad member below 40 % of its health goes back to the camp, whose recovery takes over, while the others
    /// advance on. The damage is dealt far from the camp, which therefore does not recall the squad.
    /// </summary>
    [Fact]
    public void DamagedMemberReturnsToTheCamp()
    {
        HeadlessMatch match = Create(extraDefenders: 24);
        AdvanceDecisions(match, 20);
        Combat(match).SetAttackTarget(EnemyStart);
        Point headquarters = Opening(match).Site!.HeadquartersAnchor;
        for (int decision = 0; decision < 300 && !(Combat(match).Squad is { State: SquadState.Advancing } squad &&
                 Math.Max(Math.Abs(squad.Center.X - headquarters.X), Math.Abs(squad.Center.Y - headquarters.Y)) >= 50);
             decision++)
        {
            AdvanceDecision(match);
        }

        Guid damagedId = Combat(match).Squad!.Members.Order().First();
        MobileEntity damaged = match.State.Map.Entities.OfType<MobileEntity>().Single(unit => unit.Id == damagedId);
        damaged.ApplyDamage(damaged.HitPoints - damaged.MaximumHitPoints * 3 / 10);
        AdvanceDecision(match);
        AdvanceDecision(match);

        Assert.False(Defense(match).IsRecalling);
        Assert.DoesNotContain(damagedId, Combat(match).AssignedUnitIds);
        Assert.NotEmpty(Combat(match).Squad!.Members);
        Assert.Contains(damagedId, Defense(match).AssignedUnitIds);
        Assert.Contains(damagedId, Defense(match).RecoveringUnitIds);
    }

    /// <summary>Adds a power station, a vehicle factory, a research building, a headquarters and optionally a guard tower around the enemy start.</summary>
    private static void AddStaticCamp(HeadlessMatch match, bool withTower)
    {
        CampBuildingSet enemy = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids);
        List<(int DefinitionId, int Column, int Row)> buildings =
        [
            (enemy.PowerStationDefinitionId, 92, 96),
            (enemy.VehicleFactoryDefinitionId, 106, 92),
            (enemy.ResearchBuildingDefinitionId, 93, 106),
            (enemy.HeadquartersDefinitionId, 108, 104),
        ];
        if (withTower)
        {
            buildings.Add((enemy.GuardTowerDefinitionId, 100, 94));
        }

        foreach ((int definitionId, int column, int row) in buildings)
        {
            BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
            match.State.Map.AddEntity(StructureFactory.Create(definition,
                definition.Footprint.GetAnchorPosition(column, row), EnemyPlayerId));
        }
    }

    /// <summary>Gets Mechanoids' light assault vehicle, the enemy's intruder in the recall tests.</summary>
    private static int LightAssaultVehicleId =>
        CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids).LightAssaultVehicleDefinitionId;

    /// <summary>Gets the camp's post nearest to the headquarters, which lies in the inner camp.</summary>
    private static Point InnerPost(HeadlessMatch match)
    {
        Point headquarters = Opening(match).Site!.HeadquartersAnchor;
        return Defense(match).AvailablePositions
            .OrderBy(position => Math.Max(Math.Abs(position.Anchor.X - headquarters.X),
                Math.Abs(position.Anchor.Y - headquarters.Y)))
            .First().Anchor;
    }

    /// <summary>Adds a unit of a definition for a player.</summary>
    private static void AddUnit(HeadlessMatch match, int ownerId, int definitionId, Point tile)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        match.State.Map.AddEntity(new Vehicle(AiGeometry.GetPosition(tile), definition.MaximumHitPoints, ownerId,
            definition.DefinitionId, definition.SpriteId));
    }

    /// <summary>Counts the living structures of the enemy.</summary>
    private static int EnemyStructureCount(HeadlessMatch match) =>
        match.State.Map.Entities.OfType<StructureEntity>().Count(structure =>
            structure.OwnerId == EnemyPlayerId && structure.HitPoints > 0);

    /// <summary>Advances one think interval, stopping early when the match is decided.</summary>
    private static void AdvanceUntilDecided(HeadlessMatch match)
    {
        for (int tick = 0; tick < Player(match).Profile.ThinkIntervalTicks && !match.IsComplete; tick++)
        {
            match.AdvanceTick();
        }
    }

    /// <summary>Advances several think intervals.</summary>
    private static void AdvanceDecisions(HeadlessMatch match, int count)
    {
        for (int decision = 0; decision < count; decision++)
        {
            AdvanceDecision(match);
        }
    }

    /// <summary>Tells whether a unit still exists.</summary>
    private static Func<Guid, bool> IsAlive(HeadlessMatch match) =>
        unitId => match.State.Map.Entities.Any(entity => entity.Id == unitId);

    /// <summary>Gets Argon's combat manager.</summary>
    private static CombatManager Combat(HeadlessMatch match) =>
        Player(match).Commander.Managers.OfType<CombatManager>().Single();

    /// <summary>Gets Argon's camp defense.</summary>
    private static CampDefenseManager Defense(HeadlessMatch match) =>
        Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();

    /// <summary>Selects a wall across the map from row 40 to row 70, open only in a corridor seven tiles wide.</summary>
    private static bool IsCorridorWall(Point tile) => tile.Y is >= CorridorTop and <= 70 && tile.X is < 50 or > 56;
}
