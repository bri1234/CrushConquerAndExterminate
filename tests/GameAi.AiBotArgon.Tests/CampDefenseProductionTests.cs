/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers;
using GameAi.AiBotArgon.Managers.Base;
using GameAi.AiBotArgon.Managers.CampDefense;
using GameAi.AiBotArgon.Managers.Production;
using GameAi.AiBotArgon.Managers.Supply;
using GameAi.AiBotArgon.Managers.Units;
using GameAi.AiBotArgon.Perception;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Checks that defense production answers observable enemy capabilities.</summary>
public sealed class CampDefenseProductionTests
{
    /// <summary>Only a visible attack and an affordable, timely counter justify delaying research.</summary>
    [Fact]
    public void OpeningResponseNeedsARealThreatAndFreeFunds()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.ProducersWithoutHeadquarters);
        AddUnit(match, 2, 51, new Point(32, 20));
        var (scope, context) = CreateContext(match);
        var world = context.World;
        var home = new Point(20, 20);
        var threats = new Dictionary<int, CampSectorThreat>
        {
            [0] = new(100, 0, [.. world.VisibleEnemyUnitObservations], [], null),
        };

        Assert.Null(OpeningResponse.Choose(world, home, [], new Dictionary<int, CampSectorThreat>(), 5000));
        Assert.Null(OpeningResponse.Choose(world, home, [], threats, 0));
        var response = OpeningResponse.Choose(world, home, [], threats, 5000);
        Assert.NotNull(response);
        Assert.True(world.CanStart(response.DefinitionId));
        Assert.Null(OpeningResponse.Choose(world, home, world.VisibleEnemyUnitObservations, threats, 5000));
        scope.Invalidate();
    }

    /// <summary>Requests urgent defenders during the opening only once enemies reach the camp, one batch at a time.</summary>
    [Fact]
    public void AttackDuringOpeningRequestsEmergencyProduction()
    {
        HeadlessMatch match = Create(argonFaction: GameSpriteFaction.Mechanoids);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        AdvanceUntil(match, () => defense.AssignedUnitIds.Count >= 5, 30000);
        Assert.False(Opening(match).IsCompleted);

        match.State.Production.Players[ArgonPlayerId].AddResources(20000);
        AdvanceDecision(match);
        Assert.Empty(defense.ActiveThreats);
        Assert.Empty(defense.PendingProductions);

        PlaceEnemiesAtApproach(match, defense, 4);
        AdvanceDecision(match);

        Assert.NotEmpty(defense.ActiveThreats);
        Assert.False(Opening(match).IsCompleted);
        ProductionRequest request = Assert.Single(defense.PendingProductions);
        Assert.Equal(BudgetClass.Emergency, request.Class);
        Assert.Equal(3, request.Quantity);

        AdvanceDecision(match);

        Assert.Empty(defense.PendingProductions);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// An enemy army far from the camp, which threatens nothing yet, makes the camp prepare for it during the opening
    /// as an emergency (A5, the safe opening).
    /// </summary>
    [Fact]
    public void LargeEnemyArmyDuringOpeningRequestsEmergencyDefenders()
    {
        HeadlessMatch match = Create(argonFaction: GameSpriteFaction.Mechanoids);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        AdvanceUntil(match, () => defense.AssignedUnitIds.Count >= 5, 30000);
        match.State.Production.Players[ArgonPlayerId].AddResources(20000);
        AdvanceDecision(match);
        Assert.Empty(defense.PendingProductions);

        int tank = CampBuildingSet.Resolve(GameSpriteFaction.Remnants).TankVehicleDefinitionId;
        for (int index = 0; index < 16; index++)
        {
            AddUnit(match, ArgonPlayerId + 1, tank, new Point(96 + index % 4, 96 + index / 4));
        }

        AdvanceDecision(match);

        Assert.Empty(defense.ActiveThreats);
        Assert.False(Opening(match).IsHandedOver);
        ProductionRequest request = Assert.Single(defense.PendingProductions);
        Assert.Equal(BudgetClass.Emergency, request.Class);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Leaves the price of running orders alone when an attack comes during the opening.</summary>
    /// <remarks>An unfinished power station that loses its price to defenders would stop the income for good.</remarks>
    [Fact]
    public void AttackDuringOpeningSparesThePriceOfRunningOrders()
    {
        HeadlessMatch match = Create(argonFaction: GameSpriteFaction.Mechanoids);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        AdvanceUntil(match, () => defense.AssignedUnitIds.Count >= 5, 30000);
        Building factory = match.State.Map.Entities.OfType<Building>().First(building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == camp.VehicleFactoryDefinitionId);
        match.State.Production.StartProduct(Guid.NewGuid(), ArgonPlayerId, factory.Id,
            camp.ScoutVehicleDefinitionId, quantity: 30);
        match.State.Production.Players[ArgonPlayerId].AddResources(2000);

        PlaceEnemiesAtApproach(match, defense, 1);
        AdvanceDecision(match);

        Assert.NotEmpty(defense.ActiveThreats);
        Assert.Empty(defense.PendingProductions);

        match.State.Production.Players[ArgonPlayerId].AddResources(20000);
        AdvanceDecision(match);

        Assert.False(Opening(match).IsCompleted);
        Assert.NotEmpty(defense.PendingProductions);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Allows defense to request additional units once the opening is complete.</summary>
    [Fact]
    public void CompletedOpeningAllowsDefenseProduction()
    {
        HeadlessMatch match = Create(argonFaction: GameSpriteFaction.Mechanoids);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        match.State.Production.Players[ArgonPlayerId].AddResources(20000);

        AdvanceUntil(match, () => Opening(match).IsCompleted, 75000);

        Assert.NotEmpty(defense.PendingProductions);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// Without a threat, defenders leave alone the price of the power station that a mobile extractor on its way
    /// needs, because the game would pay an older defender order first. The supply manager reserves the price until
    /// the station's order runs; from then on the order's remaining cost is no longer free.
    /// </summary>
    [Fact]
    public void NormalProductionLeavesThePriceOfTheNextPowerStation()
    {
        HeadlessMatch match = Create();
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        SupplyManager supply = Player(match).Commander.Managers.OfType<SupplyManager>().Single();
        AdvanceUntil(match, () => Opening(match).IsCompleted, 75000);

        UnitDefinition definition = UnitDefinitionCatalog.Get(camp.MobileOilExtractorDefinitionId);
        match.State.Map.AddEntity(new Vehicle(AiGeometry.GetPosition(new Point(20, 8)), definition.MaximumHitPoints,
            ArgonPlayerId, camp.MobileOilExtractorDefinitionId, definition.SpriteId));
        int stationPrice = ProductionDefinitionCatalog.Get(camp.PowerStationDefinitionId).Cost;

        // Half the station's price stays free beside the running orders, enough for several defenders.
        PlayerProductionState player = match.State.Production.Players[ArgonPlayerId];
        int committed = match.State.Production.Orders.Where(order => order.PlayerId == ArgonPlayerId)
            .Sum(order => order.RemainingCost + Math.Max(0, order.RemainingCount - 1) * order.TotalCost);
        player.AddResources(Math.Max(0, committed + stationPrice / 2 - player.Resources));

        for (int decision = 0; decision < 3; decision++)
        {
            AdvanceDecision(match);
            bool stationOrdered = match.State.Production.Orders.Any(order => order.PlayerId == ArgonPlayerId &&
                order.DefinitionId == camp.PowerStationDefinitionId);
            Assert.True(stationOrdered || supply.ReservedResources >= stationPrice);
            Assert.Empty(defense.PendingProductions);
        }

        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// Resources left over after the opening build a tower on a free planned tower site and raise the defenders
    /// towards the camp's maximum, because no manager spends them otherwise. At Extreme, since the smaller army limit
    /// of a lower skill level attacks earlier and ends the match before.
    /// </summary>
    [Fact]
    public void SurplusAfterTheOpeningBuildsATowerAndMoreDefenders()
    {
        HeadlessMatch match = Create(cliff: true, skill: MultiplayerAiSkill.Extreme);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        BaseManager baseManager = Player(match).Commander.Managers.OfType<BaseManager>().Single();
        AdvanceUntil(match, () => Opening(match).IsCompleted, 75000);
        Point[] sites = [.. baseManager.PreferredTowerSites.Select(site => site.Anchor)];
        int towers = Towers(match, camp).Length;
        int defenders = defense.AssignedUnitIds.Count;
        Assert.True(sites.Length > towers, "The camp has no free tower site.");

        match.State.Production.Players[ArgonPlayerId].AddResources(20000);
        int deadline = match.CurrentTick + 6000;
        while (match.CurrentTick < deadline &&
               (Towers(match, camp).Length <= towers || defense.AssignedUnitIds.Count < defenders + 6))
        {
            AdvanceDecision(match);
        }

        StructureEntity[] built = Towers(match, camp);
        Assert.True(built.Length > towers, "No tower was built from the surplus.");
        Assert.Contains(built, tower => sites.Contains(AiGeometry.GetTile(tower.Position)));
        Assert.True(defense.AssignedUnitIds.Count >= defenders + 6, "The surplus did not raise the defenders.");
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// Against attacking vehicles, with the vehicle factory upgraded by the opening, the barracks get the level that
    /// unlocks Remnants infantry stronger per cost than every defender buildable now. Once the barracks stand at the
    /// level before the self-destructing infantry, no upgrade pays off any more and none of them is produced. A skill
    /// level that allows no higher level gets no upgrade.
    /// </summary>
    [Fact]
    public void UpgradeUnlocksAStrongerDefenderButNoSelfDestructingOne()
    {
        HeadlessMatch match = Create();
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        AdvanceUntil(match, () => Opening(match).IsCompleted, 75000);
        for (int index = 0; index < 3; index++)
        {
            AddUnit(match, ArgonPlayerId + 1, CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids)
                .LightAssaultVehicleDefinitionId, new Point(30 + index * 2, 30));
        }

        (AiDecisionScope scope, DecisionContext context) = CreateContext(match);
        var threats = new Dictionary<int, CampSectorThreat>
        {
            [0] = new CampSectorThreat(1000, 0, [.. context.World.VisibleEnemyUnitObservations], [], null),
        };
        (AiStructureObservation Factory, ProductionDefinition Fighter)? upgrade =
            CampDefenseProductionPlanner.SelectUpgrade(context, CampDefenseProductionPlanner.VisibleEnemies(threats),
            context.World.MaximumTechnologyLevel);
        (AiStructureObservation Factory, ProductionDefinition Fighter)? limited =
            CampDefenseProductionPlanner.SelectUpgrade(context, CampDefenseProductionPlanner.VisibleEnemies(threats),
            maximumLevel: 0);
        scope.Invalidate();

        Assert.Null(limited);
        Assert.NotNull(upgrade);
        Assert.Equal(camp.InfantryFactoryDefinitionId, upgrade.Value.Factory.DefinitionId);
        Assert.Equal(1, upgrade.Value.Fighter.RequiredUpgradeLevel);

        Building barracks = Assert.Single(match.State.Map.Entities.OfType<Building>(), building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == camp.InfantryFactoryDefinitionId);
        barracks.RestoreUpgradeLevel(3);
        (scope, context) = CreateContext(match);
        threats[0] = new CampSectorThreat(1000, 0, [.. context.World.VisibleEnemyUnitObservations], [], null);
        upgrade = CampDefenseProductionPlanner.SelectUpgrade(context, CampDefenseProductionPlanner.VisibleEnemies(threats),
            context.World.MaximumTechnologyLevel);
        IReadOnlyList<UnitCandidate> chosen = CampDefenseProductionPlanner.Select(context, threats, []);
        scope.Invalidate();

        Assert.Null(upgrade);
        Assert.DoesNotContain(chosen, candidate => candidate.Product.RequiredUpgradeLevel > 3);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Gets Argon's long-range towers, standing or under construction.</summary>
    /// <param name="match">The match.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <returns>The towers.</returns>
    private static StructureEntity[] Towers(HeadlessMatch match, CampBuildingSet camp) =>
        [.. match.State.Map.Entities.OfType<StructureEntity>().Where(structure =>
            structure.OwnerId == ArgonPlayerId && structure.DefinitionId == camp.LongRangeTowerDefinitionId)];

    /// <summary>Selects an air-capable unit when an aircraft threatens the camp.</summary>
    [Fact]
    public void AircraftThreatSelectsAvailableAirDefense()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.ProducersWithoutHeadquarters);
        ProductionDefinition[] airDefenders = [.. ProductionDefinitionCatalog.All
            .Where(product => product.Faction == GameSpriteFaction.Remnants &&
                product.Kind is (ProductionProductKind.Vehicle or ProductionProductKind.Infantry) &&
                CombatLoadoutResolver.TryResolve(product.DefinitionId, 0,
                    out CombatDefinition? combat) &&
                combat.WeaponIds.Select(WeaponCatalog.Get).Any(weapon =>
                    weapon.Flags.HasFlag(WeaponFlags.CanTargetAir) &&
                    weapon.GetDefaultBaseDamage(DamageClass.Aircraft) > 0))];
        Assert.NotEmpty(airDefenders);
        ProductionDefinition airDefense = airDefenders.OrderBy(product => product.Cost).First();
        BuildingDefinition producerDefinition = BuildingDefinitionCatalog.Get(airDefense.ProducerDefinitionId);
        var producer = new Building(AiGeometry.GetPosition(new Point(50, 50)),
            producerDefinition.MaximumHitPoints, ArgonPlayerId,
            producerDefinition.Id, producerDefinition.SpriteId)
        {
            State = StructureState.Operational,
        };
        producer.RestoreUpgradeLevel(airDefense.RequiredUpgradeLevel);
        match.State.Map.AddEntity(producer);

        ProductionDefinition aircraftProduct = ProductionDefinitionCatalog.All.First(product =>
            product.Faction == GameSpriteFaction.Mechanoids &&
            product.Kind == ProductionProductKind.Aircraft);
        UnitDefinition aircraftDefinition = UnitDefinitionCatalog.Get(aircraftProduct.DefinitionId);
        var enemy = new Aircraft(AiGeometry.GetPosition(new Point(20, 25)),
            aircraftDefinition.MaximumHitPoints, ArgonPlayerId + 1,
            aircraftDefinition.DefinitionId, aircraftDefinition.SpriteId);
        enemy.EnterFlightState(AircraftFlightState.Flying);
        match.State.Map.AddEntity(enemy);

        var scope = new AiDecisionScope();
        var world = new AiWorldView(match.State,
            match.State.Production.Players[ArgonPlayerId], scope);
        var commands = new AiCommandIssuer(match.State, ArgonPlayerId,
            new AiCommandSequenceSource(), _ => true, 0, scope);
        var context = new DecisionContext(world, commands, new WorldModel(), []);
        AiMobileObservation observed = Assert.Single(world.VisibleEnemyUnitObservations,
            unit => unit.Id == enemy.Id);
        Assert.True(observed.IsAirborne);
        var threats = new Dictionary<int, CampSectorThreat>
        {
            [0] = new CampSectorThreat(0, 3, [observed], [], null),
        };

        UnitCandidate? selected = CampDefenseProductionPlanner.Select(context, threats, []).FirstOrDefault();

        Assert.NotNull(selected);
        Assert.Contains(selected.DefinitionId, airDefenders.Select(product => product.DefinitionId));
        Assert.True(world.CanStart(selected.DefinitionId));
        scope.Invalidate();
    }

    /// <summary>Prefers air defense only while fewer defenders hit aircraft than the share of aircraft among the attackers.</summary>
    [Fact]
    public void AirDefenseFollowsTheShareOfAircraft()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.ProducersWithoutHeadquarters);
        ProductionDefinition airDefense = ProductionDefinitionCatalog.All
            .Where(product => product.Faction == GameSpriteFaction.Remnants &&
                product.Kind is (ProductionProductKind.Vehicle or ProductionProductKind.Infantry) &&
                CanDamageAir(product.DefinitionId))
            .OrderBy(product => product.Cost)
            .First();
        AddProducer(match, airDefense);
        for (int index = 0; index < 8; index++)
        {
            AddUnit(match, ArgonPlayerId, CampBuildingSet.Resolve(GameSpriteFaction.Remnants)
                .LightAssaultVehicleDefinitionId, new Point(30 + index, 40));
        }

        AddUnit(match, ArgonPlayerId, airDefense.DefinitionId, new Point(30, 42));
        AddUnit(match, ArgonPlayerId, airDefense.DefinitionId, new Point(32, 42));
        for (int index = 0; index < 9; index++)
        {
            AddUnit(match, ArgonPlayerId + 1, CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids)
                .LightAssaultVehicleDefinitionId, new Point(30 + index, 30));
        }

        AddFlyingAircraft(match, new Point(34, 32));

        (AiDecisionScope scope, DecisionContext context) = CreateContext(match);
        var threats = new Dictionary<int, CampSectorThreat>
        {
            [0] = new CampSectorThreat(1000, 100, [.. context.World.VisibleEnemyUnitObservations], [], null),
        };
        AiMobileObservation[] defenders = [.. context.World.OwnUnitObservations];
        AiMobileObservation[] groundDefenders = [.. defenders.Where(unit => !CanDamageAir(unit.DefinitionId))];
        Assert.Contains(threats[0].VisibleEnemies, enemy => enemy.IsAirborne);
        Assert.True(defenders.Length - groundDefenders.Length >= 2);

        IReadOnlyList<UnitCandidate> withoutAirDefense =
            CampDefenseProductionPlanner.Select(context, threats, groundDefenders);
        IReadOnlyList<UnitCandidate> withAirDefense =
            CampDefenseProductionPlanner.Select(context, threats, defenders);

        Assert.NotEmpty(withoutAirDefense);
        Assert.All(withoutAirDefense, product => Assert.True(CanDamageAir(product.DefinitionId)));
        Assert.Contains(withAirDefense, product => !CanDamageAir(product.DefinitionId));
        scope.Invalidate();
    }

    /// <summary>Lets the infantry factory build beside the vehicle factory when its best unit is worth it.</summary>
    [Fact]
    public void BothFactoriesBuildAgainstAGroundAttack()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.ProducersWithoutHeadquarters);
        ProductionDefinition enemyInfantry = ProductionDefinitionCatalog.All.First(product =>
            product.Faction == GameSpriteFaction.Mechanoids && product.Kind == ProductionProductKind.Infantry &&
            CombatDefinitionCatalog.TryGet(product.DefinitionId, out CombatDefinition? combat) &&
            combat.IsArmed && combat.HasUsableRange);
        for (int index = 0; index < 6; index++)
        {
            AddUnit(match, ArgonPlayerId + 1, enemyInfantry.DefinitionId, new Point(30 + index, 30));
        }

        (AiDecisionScope scope, DecisionContext context) = CreateContext(match);
        var threats = new Dictionary<int, CampSectorThreat>
        {
            [0] = new CampSectorThreat(1000, 0, [.. context.World.VisibleEnemyUnitObservations], [], null),
        };

        IReadOnlyList<UnitCandidate> selected = CampDefenseProductionPlanner.Select(context, threats, []);

        Assert.Equal(2, selected.Select(product => product.ProducerDefinitionId).Distinct().Count());
        Assert.All(selected, product => Assert.True(context.World.CanStart(product.DefinitionId)));
        scope.Invalidate();
    }

    /// <summary>Creates a decision context for Argon outside its own decision cycle.</summary>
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
    private static void AddUnit(HeadlessMatch match, int ownerId, int definitionId, Point tile)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        MobileEntity unit = ProductionDefinitionCatalog.Get(definitionId).Kind == ProductionProductKind.Infantry
            ? new Infantry(AiGeometry.GetPosition(tile), definition.MaximumHitPoints, ownerId,
                definitionId, definition.SpriteId)
            : new Vehicle(AiGeometry.GetPosition(tile), definition.MaximumHitPoints, ownerId,
                definitionId, definition.SpriteId);
        match.State.Map.AddEntity(unit);
    }

    /// <summary>Places enemy vehicles on the posts of the first camp approach.</summary>
    private static void PlaceEnemiesAtApproach(HeadlessMatch match, CampDefenseManager defense, int count)
    {
        int sectorId = defense.AvailablePositions.First(position =>
            position.Kind != DefensePositionKind.Reserve).SectorId;
        UnitDefinition definition = UnitDefinitionCatalog.Get(
            CampBuildingSet.Resolve(GameSpriteFaction.Remnants).LightAssaultVehicleDefinitionId);
        foreach (DefensePosition post in defense.AvailablePositions
            .Where(position => position.SectorId == sectorId)
            .Take(count))
        {
            match.State.Map.AddEntity(new Vehicle(AiGeometry.GetPosition(post.Anchor),
                definition.MaximumHitPoints, ArgonPlayerId + 1,
                definition.DefinitionId, definition.SpriteId));
        }
    }

    /// <summary>Advances the match until the expected opening milestone appears.</summary>
    private static void AdvanceUntil(HeadlessMatch match, Func<bool> condition, int maximumTicks)
    {
        while (!condition())
        {
            Assert.True(match.CurrentTick < maximumTicks, "The expected opening milestone was not reached.");
            AdvanceDecision(match);
        }
    }
}
