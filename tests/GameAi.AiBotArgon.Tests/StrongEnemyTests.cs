/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers;
using GameAi.AiBotArgon.Managers.Base;
using GameAi.AiBotArgon.Managers.CampDefense;
using GameAi.AiBotArgon.Managers.Maintenance;
using GameAi.AiBotArgon.Managers.Units;
using GameAi.AiBotArgon.Perception;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Defense;
using GameCoreLib;
using GameCoreLib.Actions;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Checks how Argon fights single strong enemy units such as the bunker rewards (milestone B7).</summary>
public sealed class StrongEnemyTests
{
    /// <summary>The Guard Droid, a bunker reward with 10000 hit points and ten shots per volley.</summary>
    private const int GuardDroidDefinitionId = 150;

    /// <summary>The Ashborn's Dire Wolf, which one shot of a Guard Droid destroys.</summary>
    private const int DireWolfDefinitionId = 58;

    /// <summary>The Ashborn's Rioter, whose grenades deal 375 to vehicles.</summary>
    private const int RioterDefinitionId = 10;

    /// <summary>The Remnants' Grenadier, the infantry of the first barracks level with the same grenades.</summary>
    private const int GrenadierDefinitionId = 9;

    /// <summary>The Remnants' ATV, which survives two shots of a Guard Droid.</summary>
    private const int AtvDefinitionId = 53;

    /// <summary>
    /// Dire Wolves as strong as a Guard Droid by the square law lose to it, because each shot destroys one of them;
    /// Rioters, which deal more damage for their price and survive two shots, destroy it.
    /// </summary>
    [Fact]
    public void DuelFollowsTheShotsOfAStrongEnemy()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.ProducersWithoutHeadquarters);
        var enemyTile = new Point(60, 60);
        MobileEntity guardDroid = AddUnit(match, ArgonPlayerId + 1, GuardDroidDefinitionId, enemyTile);
        Guid[] wolves = [.. Enumerable.Range(0, 20).Select(index => AddUnit(match, ArgonPlayerId,
            DireWolfDefinitionId, new Point(52 + index % 5, 50 + index / 5)).Id)];
        Guid[] rioters = [.. Enumerable.Range(0, 30).Select(index => AddUnit(match, ArgonPlayerId,
            RioterDefinitionId, new Point(52 + index % 6, 66 + index / 6)).Id)];
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], new AiDecisionScope());
        AiMobileObservation enemy = Assert.Single(world.VisibleEnemyUnitObservations, unit => unit.Id == guardDroid.Id);
        AiMobileObservation[] wolfObservations = [.. world.OwnUnitObservations.Where(unit => wolves.Contains(unit.Id))];
        AiMobileObservation[] rioterObservations =
            [.. world.OwnUnitObservations.Where(unit => rioters.Contains(unit.Id))];

        Assert.True(wolfObservations.Sum(unit => CombatPower.Of(unit, againstAir: false)) >
            CombatPower.Of(enemy, againstAir: false), "The square law no longer rates the Dire Wolves stronger.");
        Assert.False(StrongEnemyDuel.Estimate(enemy, wolfObservations, []).IsWon);
        DuelOutcome rioterOutcome = StrongEnemyDuel.Estimate(enemy, rioterObservations, []);
        Assert.True(rioterOutcome.IsWon);
        Assert.True(rioterOutcome.LostValue < rioterObservations.Length *
            ProductionDefinitionCatalog.Get(RioterDefinitionId).Cost / 2);
    }

    /// <summary>
    /// Against a Guard Droid the camp orders the Remnants' Grenadier first and then the ATV, which survives
    /// two of its shots, not the cheap Machine Gunner or the motorbike that one shot destroys.
    /// </summary>
    [Fact]
    public void StrongEnemyLeadsToTheFighterWithTheMostDamageForItsShots()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.ProducersWithoutHeadquarters);
        ProductionDefinition grenadier = ProductionDefinitionCatalog.Get(GrenadierDefinitionId);
        AddProducer(match, grenadier);
        MobileEntity guardDroid = AddUnit(match, ArgonPlayerId + 1, GuardDroidDefinitionId, new Point(60, 60));
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], new AiDecisionScope());
        AiMobileObservation enemy = Assert.Single(world.VisibleEnemyUnitObservations, unit => unit.Id == guardDroid.Id);

        IReadOnlyList<ProductionDefinition> chosen = UnitChoice.RankAgainstStrong(world,
            [new EnemyKind(CombatDefinitionCatalog.Get(GuardDroidDefinitionId), enemy.IsAirborne, 1)]);

        Assert.Equal([GrenadierDefinitionId, AtvDefinitionId], chosen.Select(product => product.DefinitionId));
    }

    /// <summary>
    /// A Guard Droid outranges every produced unit, yet against it as the only enemy the plain ranking still names a
    /// fighter for every faction. A first build of B8 counted the approach under its fire in a fight of equal numbers,
    /// rated every unit 0 against it and stopped producing.
    /// </summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void RewardAloneStillLeadsToAFighter(GameSpriteFaction faction)
    {
        HeadlessMatch match = Create(HeadlessStartingForce.ProducersWithoutHeadquarters, argonFaction: faction);
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], new AiDecisionScope());

        IReadOnlyList<UnitCandidate> chosen = UnitChoice.Rank(world,
            [new EnemyKind(CombatDefinitionCatalog.Get(GuardDroidDefinitionId), false, 1)], needsGround: true, []);

        Assert.NotEmpty(chosen);
    }

    /// <summary>
    /// A known Guard Droid leads to the barracks level of the Grenadier. With it, no further level counts: the next vehicle
    /// factory level unlocks nothing better against the reward, and higher levels are not looked at.
    /// </summary>
    [Fact]
    public void KnownRewardLeadsToTheLevelOfItsCounterOnly()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.ProducersWithoutHeadquarters);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        AddProducer(match, ProductionDefinitionCatalog.Get(camp.TechnicianDefinitionId));
        AddProducer(match, ProductionDefinitionCatalog.Get(AtvDefinitionId));
        AddUnit(match, ArgonPlayerId + 1, GuardDroidDefinitionId, new Point(60, 60));
        EnemyKind[] rewards = [new EnemyKind(CombatDefinitionCatalog.Get(GuardDroidDefinitionId), false, 1)];

        (AiDecisionScope scope, DecisionContext context) = CreateContext(match);
        (AiStructureObservation Factory, ProductionDefinition Fighter)? upgrade =
            CampDefenseProductionPlanner.SelectUpgradeAgainstStrong(context, rewards, maximumLevel: 5);
        scope.Invalidate();

        Assert.NotNull(upgrade);
        Assert.Equal(camp.InfantryFactoryDefinitionId, upgrade.Value.Factory.DefinitionId);
        Assert.Equal(GrenadierDefinitionId, upgrade.Value.Fighter.DefinitionId);

        foreach (Building barracks in match.State.Map.Entities.OfType<Building>().Where(building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == camp.InfantryFactoryDefinitionId))
        {
            barracks.RestoreUpgradeLevel(1);
        }

        (scope, context) = CreateContext(match);
        upgrade = CampDefenseProductionPlanner.SelectUpgradeAgainstStrong(context, rewards, maximumLevel: 5);
        scope.Invalidate();

        Assert.Null(upgrade);
    }

    /// <summary>
    /// The acceptance test of B7: a Guard Droid drives from beyond an approach toward the headquarters of a camp with two
    /// long-range towers and its defenders, a tile every two seconds. The camp destroys it, or loses less than its
    /// value: the price of light assault vehicles as strong as the Guard Droid by the square law, about eight of them.
    /// </summary>
    /// <param name="defenders">The light assault vehicles placed in the camp besides the starting force.</param>
    [Theory]
    [InlineData(6)]
    [InlineData(24)]
    public void GuardDroidAttackingTheCampIsDestroyedOrCostsLessThanItsValue(int defenders)
    {
        HeadlessMatch match = Create(extraDefenders: defenders);
        CampDefenseManager defense = Defense(match);
        AdvanceDecisions(match, 8);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        foreach (TowerSite site in Player(match).Commander.Managers.OfType<BaseManager>().Single()
            .PreferredTowerSites.Take(2))
        {
            BuildingDefinition definition = BuildingDefinitionCatalog.Get(camp.LongRangeTowerDefinitionId);
            match.State.Map.AddEntity(new Tower(AiGeometry.GetPosition(site.Anchor), definition.MaximumHitPoints,
                ArgonPlayerId, definition.Id, definition.SpriteId, (TowerKind)(definition.Id - 103))
            {
                State = StructureState.Operational,
            });
        }

        int sectorId = defense.AssignedPositions.Values.First(position => position.SectorId >= 0).SectorId;
        Point center = Sector(defense, sectorId).Center;
        Point headquarters = Opening(match).Site!.HeadquartersAnchor;
        var siege = new Point(center.X + Math.Sign(center.X - headquarters.X) * 12,
            center.Y + Math.Sign(center.Y - headquarters.Y) * 12);
        MobileEntity guardDroid = AddUnit(match, ArgonPlayerId + 1, GuardDroidDefinitionId, siege);
        var tracked = new Dictionary<Guid, (DamageableEntity Entity, int Price)>();
        for (int decision = 0; decision < 240 && !guardDroid.IsDestroyed; decision++)
        {
            Track(match, tracked);
            AdvanceDecision(match);
            Point tile = AiGeometry.GetCell(guardDroid.Position);
            if (decision % 2 == 0 && Distance(tile, headquarters) > 6)
            {
                guardDroid.Position = AiGeometry.GetPosition(new Point(tile.X + Math.Sign(headquarters.X - tile.X),
                    tile.Y + Math.Sign(headquarters.Y - tile.Y)));
            }
        }

        int lost = tracked.Values.Where(entry => entry.Entity.IsDestroyed).Sum(entry => entry.Price);
        UnitDefinition lightAssault = UnitDefinitionCatalog.Get(camp.LightAssaultVehicleDefinitionId);
        int value = CombatPower.Of(CombatDefinitionCatalog.Get(GuardDroidDefinitionId),
                UnitDefinitionCatalog.Get(GuardDroidDefinitionId).MaximumHitPoints, againstAir: false) *
            ProductionDefinitionCatalog.Get(lightAssault.DefinitionId).Cost /
            CombatPower.Of(CombatDefinitionCatalog.Get(lightAssault.DefinitionId), lightAssault.MaximumHitPoints,
                againstAir: false);
        Assert.True(guardDroid.IsDestroyed || lost < value,
            $"The Guard Droid stands with {guardDroid.HitPoints} hit points, and the camp lost {lost} of {value}.");
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A weak camp keeps away from a Guard Droid at an approach: no defender attacks it, and the approach is given up.</summary>
    [Fact]
    public void WeakCampKeepsAwayFromAStrongEnemy()
    {
        HeadlessMatch match = Create(extraDefenders: 4);
        CampDefenseManager defense = Defense(match);
        AdvanceDecisions(match, 8);

        int sectorId = defense.AssignedPositions.Values.First(position => position.SectorId >= 0).SectorId;
        Point center = Sector(defense, sectorId).Center;
        MobileEntity guardDroid = AddUnit(match, ArgonPlayerId + 1, GuardDroidDefinitionId, center);

        AdvanceDecisions(match, 2);

        Assert.Contains(sectorId, defense.AbandonedAreaIds);
        Assert.DoesNotContain(match.State.Map.Entities.OfType<MobileEntity>(), unit =>
            unit.OwnerId == ArgonPlayerId && unit.TargetEntityId == guardDroid.Id);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// The camp starts an attack on a strong enemy only with a margin and goes on with it without one: defenders that
    /// destroy a Guard Droid but not half again its hit points keep away from it, and once they attack it, they go on.
    /// </summary>
    /// <remarks>
    /// Each half plays its own match, because defenders that have kept away from the Guard Droid stand too far apart to
    /// destroy it at all. Defenders are removed until the duel just before the decision destroys between 110 % and 140 %
    /// of its hit points; the Guard Droid holds its fire, so that the decision sees the fight that was estimated.
    /// </remarks>
    [Fact]
    public void AttackOnAStrongEnemyStartsWithAMarginAndGoesOnWithoutOne()
    {
        (HeadlessMatch match, DecisionCollector collector, MobileEntity guardDroid) = PlaceGuardDroid(16);
        RemoveDefendersToBorderline(match, guardDroid);
        AdvanceDecision(match);
        Assert.Equal("AvoidStrongEnemy", LastStrongEnemyDecision(collector, guardDroid));

        (match, collector, guardDroid) = PlaceGuardDroid(16);
        Assert.True(DestroyedPercent(match, guardDroid) >= 160, "The defenders do not destroy the Guard Droid by far.");
        AdvanceDecision(match);
        Assert.Equal("EngageStrongEnemy", LastStrongEnemyDecision(collector, guardDroid));

        RemoveDefendersToBorderline(match, guardDroid);
        AdvanceDecision(match);
        Assert.Equal("EngageStrongEnemy", LastStrongEnemyDecision(collector, guardDroid));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// An attack on a strong enemy outlasts the enemy's short absence from the camp's targets: defenders that attacked a
    /// Guard Droid go on once it is back after one decision, although they no longer destroy half again its hit points.
    /// In B9 such an absence began the attack anew with the margin, and the defenders turned back.
    /// </summary>
    [Fact]
    public void AttackOnAStrongEnemyOutlastsAShortAbsence()
    {
        (HeadlessMatch match, DecisionCollector collector, MobileEntity guardDroid) = PlaceGuardDroid(16);
        AdvanceDecision(match);
        Assert.Equal("EngageStrongEnemy", LastStrongEnemyDecision(collector, guardDroid));

        match.State.Map.RemoveEntity(guardDroid);
        AdvanceDecision(match);
        match.State.Map.AddEntity(guardDroid);
        RemoveDefendersToBorderline(match, guardDroid);
        AdvanceDecision(match);
        Assert.Equal("EngageStrongEnemy", LastStrongEnemyDecision(collector, guardDroid));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// A strong enemy that has a building of the camp within its reach and none of the camp's units fires at the
    /// building, so that the camp attacks it without the margin; with a unit within its reach it may fire at that.
    /// </summary>
    [Fact]
    public void StrongEnemyWithOnlyABuildingInReachFiresAtTheBuilding()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.ProducersWithoutHeadquarters);
        var tile = new Point(60, 60);
        MobileEntity guardDroid = AddUnit(match, ArgonPlayerId + 1, GuardDroidDefinitionId, tile);
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(
            CampBuildingSet.Resolve(GameSpriteFaction.Remnants).PowerStationDefinitionId);
        var building = (StructureEntity)StructureFactory.Create(definition,
            definition.Footprint.GetAnchorPosition(tile.X, tile.Y + 5), ArgonPlayerId);
        building.State = StructureState.Operational;
        match.State.Map.AddEntity(building);

        Assert.True(FiresAtStructures(match, guardDroid));

        AddUnit(match, ArgonPlayerId, GrenadierDefinitionId, new Point(tile.X - 6, tile.Y));
        Assert.False(FiresAtStructures(match, guardDroid));
    }

    /// <summary>Checks, as Argon observes the match now, whether an enemy has only the camp's structures in reach.</summary>
    private static bool FiresAtStructures(HeadlessMatch match, MobileEntity enemy)
    {
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], new AiDecisionScope());
        return StrongEnemyEngagements.FiresAtStructures(world,
            world.VisibleEnemyUnitObservations.Single(unit => unit.Id == enemy.Id));
    }

    /// <summary>A technician near the reach of a Guard Droid withdraws to a camp post out of its reach.</summary>
    /// <remarks>
    /// Maintenance owns only the technicians it ordered, or those standing when a match is resumed. The Guard Droid stands
    /// just beyond its weapon range, from where one more step brings the technician under fire.
    /// </remarks>
    [Fact]
    public void TechnicianWithdrawsFromAStrongEnemy()
    {
        const int resumeTick = 200;
        HeadlessMatch match = Create(resumeTicks: [resumeTick]);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        Point headquarters = Opening(match).Site!.HeadquartersAnchor;
        var tile = new Point(headquarters.X + 14, headquarters.Y + 14);
        MobileEntity technician = AddUnit(match, ArgonPlayerId, camp.TechnicianDefinitionId, tile);
        technician.RestorePersistentState(FixtureId(0x07, 0));
        while (match.CurrentTick < resumeTick)
        {
            match.AdvanceTick();
        }

        AdvanceDecisions(match, 8);
        MaintenanceManager maintenance = Player(match).Commander.Managers.OfType<MaintenanceManager>().Single();
        Assert.Contains(technician.Id, maintenance.AssignedUnitIds);
        var enemyTile = new Point(tile.X + 12, tile.Y);
        AddUnit(match, ArgonPlayerId + 1, GuardDroidDefinitionId, enemyTile);

        AdvanceDecisions(match, 2);

        Assert.False(technician.IsDestroyed);
        Point destination = AiGeometry.GetCell(technician.Destination);
        DefensePosition post = Defense(match).AvailablePositions.MinBy(position => Distance(position.Anchor, destination));
        Assert.True(Distance(post.Anchor, destination) <= 1,
            $"The technician at {AiGeometry.GetCell(technician.Position)} heads for {destination}, not for a post.");
        Assert.Equal(DefensePositionKind.Reserve, post.Kind);
        Assert.True(Distance(post.Anchor, enemyTile) >
            CombatDefinitionCatalog.Get(GuardDroidDefinitionId).MaximumRangeInPixels / CombatDefinition.PixelsPerTile);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Remembers every Argon unit and structure with its price, including those built since the last call.</summary>
    private static void Track(HeadlessMatch match, Dictionary<Guid, (DamageableEntity Entity, int Price)> tracked)
    {
        foreach (DamageableEntity entity in match.State.Map.Entities.OfType<DamageableEntity>()
            .Where(entity => entity.OwnerId == ArgonPlayerId && !tracked.ContainsKey(entity.Id)))
        {
            int definitionId = entity switch
            {
                MobileEntity unit => unit.DefinitionId,
                StructureEntity structure => structure.DefinitionId,
                _ => -1,
            };
            int price = ProductionDefinitionCatalog.TryGet(definitionId, out ProductionDefinition? product)
                ? product.Cost : 0;
            tracked.Add(entity.Id, (entity, price));
        }
    }

    /// <summary>Creates a camp with extra defenders and places a Guard Droid at the center of its first approach.</summary>
    private static (HeadlessMatch Match, DecisionCollector Collector, MobileEntity GuardDroid) PlaceGuardDroid(
        int defenders)
    {
        var collector = new DecisionCollector();
        HeadlessMatch match = Create(extraDefenders: defenders, observer: collector);
        CampDefenseManager defense = Defense(match);
        AdvanceDecisions(match, 8);

        int sectorId = defense.AssignedPositions.Values.First(position => position.SectorId >= 0).SectorId;
        MobileEntity guardDroid = AddUnit(match, ArgonPlayerId + 1, GuardDroidDefinitionId,
            Sector(defense, sectorId).Center);
        guardDroid.AttackCooldownTicks = 60 * GameRules.TicksPerSecond;
        return (match, collector, guardDroid);
    }

    /// <summary>
    /// Removes the fighters of the camp farthest from an enemy until they destroy less than 140 % of its hit points by
    /// the duel, and checks that they still destroy 110 %.
    /// </summary>
    private static void RemoveDefendersToBorderline(HeadlessMatch match, MobileEntity enemy)
    {
        while (DestroyedPercent(match, enemy) >= 140)
        {
            Point enemyTile = AiGeometry.GetCell(enemy.Position);
            match.State.Map.RemoveEntity(Fighters(match, enemy).MaxBy(unit =>
                Distance(AiGeometry.GetCell(unit.Position), enemyTile))!);
        }

        Assert.InRange(DestroyedPercent(match, enemy), 110, 139);
    }

    /// <summary>
    /// Gets the most of an enemy's hit points, in percent, that the camp's fighters destroy by the duel together with
    /// the towers. The fighters are ordered by their identifiers, as the camp defense orders them; since B8 their order
    /// no longer changes the outcome (in B7 the same fighters destroyed 135 % or more than 150 %).
    /// </summary>
    private static int DestroyedPercent(HeadlessMatch match, MobileEntity enemy)
    {
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], new AiDecisionScope());
        AiMobileObservation observation = world.VisibleEnemyUnitObservations.Single(unit => unit.Id == enemy.Id);
        HashSet<Guid> fighterIds = [.. Fighters(match, enemy).Select(unit => unit.Id)];
        AiMobileObservation[] fighters = [.. world.OwnUnitObservations.Where(unit => fighterIds.Contains(unit.Id))
            .OrderBy(unit => unit.Id)];
        AiStructureObservation[] towers = [.. world.OwnStructureObservations.Where(structure =>
            structure.State == StructureState.Operational &&
            BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? building) &&
            building.Family == BuildingFamily.Tower)];

        int low = 0;
        int high = 1000;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (StrongEnemyDuel.Estimate(observation, fighters, towers, middle).IsWon)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    /// <summary>Gets the camp's assigned defenders within 24 tiles of an enemy, as the camp defense gathers them.</summary>
    private static MobileEntity[] Fighters(HeadlessMatch match, MobileEntity enemy)
    {
        CampDefenseManager defense = Defense(match);
        Point enemyTile = AiGeometry.GetCell(enemy.Position);
        return [.. match.State.Map.Entities.OfType<MobileEntity>().Where(unit =>
            defense.AssignedPositions.ContainsKey(unit.Id) &&
            Distance(AiGeometry.GetCell(unit.Position), enemyTile) <= 24)];
    }

    /// <summary>Gets whether the camp defense last decided to attack a strong enemy or to keep away from it.</summary>
    private static string LastStrongEnemyDecision(DecisionCollector collector, MobileEntity enemy) =>
        collector.Decisions.Last(record => record.Source == nameof(CampDefenseManager) &&
            record.SubjectId == enemy.Id && record.Decision is "EngageStrongEnemy" or "AvoidStrongEnemy").Decision;

    /// <summary>Gets the camp defense manager of the Argon player.</summary>
    private static CampDefenseManager Defense(HeadlessMatch match) =>
        Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();

    /// <summary>Builds the sector of one camp area from the prepared positions.</summary>
    private static DefenseSector Sector(CampDefenseManager defense, int sectorId) =>
        new([.. defense.AvailablePositions.Where(position => position.SectorId == sectorId)]);

    /// <summary>Advances the match by several Argon decisions.</summary>
    private static void AdvanceDecisions(HeadlessMatch match, int count)
    {
        for (int decision = 0; decision < count; decision++)
        {
            AdvanceDecision(match);
        }
    }

    /// <summary>Creates a decision context of Argon for the current state of a match.</summary>
    private static (AiDecisionScope Scope, DecisionContext Context) CreateContext(HeadlessMatch match)
    {
        var scope = new AiDecisionScope();
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], scope);
        var commands = new AiCommandIssuer(match.State, ArgonPlayerId,
            new AiCommandSequenceSource(), _ => true, 0, scope);
        var worldModel = new WorldModel();
        worldModel.Update(world);
        return (scope, new DecisionContext(world, commands, worldModel, []));
    }

    /// <summary>Adds an operational producer for a product at the upgrade level the product needs.</summary>
    private static void AddProducer(HeadlessMatch match, ProductionDefinition product)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(product.ProducerDefinitionId);
        var producer = new Building(AiGeometry.GetPosition(new Point(50, 50)),
            definition.MaximumHitPoints, ArgonPlayerId, definition.Id, definition.SpriteId)
        {
            State = StructureState.Operational,
        };
        producer.RestoreUpgradeLevel(product.RequiredUpgradeLevel);
        match.State.Map.AddEntity(producer);
    }

    /// <summary>Adds a ground unit of any owner at a tile.</summary>
    private static MobileEntity AddUnit(HeadlessMatch match, int ownerId, int definitionId, Point tile)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        MobileEntity unit = definition.Kind == ProductionProductKind.Infantry
            ? new Infantry(AiGeometry.GetPosition(tile), definition.MaximumHitPoints, ownerId,
                definitionId, definition.SpriteId)
            : new Vehicle(AiGeometry.GetPosition(tile), definition.MaximumHitPoints, ownerId,
                definitionId, definition.SpriteId);
        match.State.Map.AddEntity(unit);
        return unit;
    }

    /// <summary>Gets the Chebyshev distance between two tiles.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));
}
