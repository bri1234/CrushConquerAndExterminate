/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers;
using GameAi.AiBotArgon.Managers.CampDefense;
using GameAi.AiBotArgon.Managers.Combat;
using GameAi.AiBotArgon.Managers.Opening;
using GameAi.AiBotArgon.Managers.Strategy;
using GameAi.AiBotArgon.Managers.Supply;
using GameAi.AiBotArgon.Perception;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies the strategy's presets, its attack decision, and the army it forms after the opening.</summary>
public sealed class StrategyTests
{
    /// <summary>The player of the passive opponent in <see cref="ArgonTestMatch"/>.</summary>
    private const int EnemyPlayerId = ArgonPlayerId + 1;

    /// <summary>Requires confirmed losses of the same opponent and time to reach the objective.</summary>
    [Fact]
    public void PursuitWindowRequiresConfirmedKillsAndExpires()
    {
        var window = new CounterAttackWindow();
        Guid first = Guid.NewGuid(), second = Guid.NewGuid(), other = Guid.NewGuid();
        window.Observe(0, [(first, 2), (second, 2), (other, 3)], new HashSet<Guid>());
        window.Observe(1, [], new HashSet<Guid> { first, other });
        window.Observe(2, [], new HashSet<Guid> { first });
        Assert.Equal(0, window.Remaining(2, 2));

        window.Observe(3, [], new HashSet<Guid> { second });
        int remaining = window.Remaining(2, 3);
        Assert.True(CounterAttackWindow.CanArrive(20, 32, remaining));
        Assert.False(CounterAttackWindow.CanArrive(100, 32, remaining));
        Assert.Equal(0, window.Remaining(3, 3));
        Assert.Equal(0, window.Remaining(2, 3 + AttackDecision.CounterAttackWindowTicks));
    }

    /// <summary>A beaten local defense can be pursued even when the global army lost less than forty percent.</summary>
    [Fact]
    public void PursuitStillRequiresLocalSuperiorityAndAReachableTarget()
    {
        var decision = new AttackDecision();
        var camp = Place(new Point(40, 40), value: 5000, defense: 6000, distance: 30);
        decision.Observe(0, Armies(10000));
        decision.Observe(100, Armies(8000));

        Assert.Null(decision.Choose([camp], 9000, 10, 0, 1.5));
        Assert.Null(decision.Choose([camp], 8999, 10, 0, 1.5, canPursue: _ => true));
        Assert.Null(decision.Choose([camp], 9000, 10, 0, 1.5, canPursue: _ => false));
        Assert.Equal((camp, "pursuit"), decision.Choose([camp], 9000, 10, 0, 1.5, canPursue: _ => true));
    }

    /// <summary>
    /// The attack priority sets the superiority, and beyond the defense priority it puts the army first, before the
    /// camp's second long-range tower. A defense
    /// priority beyond the attack priority adds a camp defender and raises the fewest units of an attack. An economy
    /// priority beyond both adds an oil route, which does not wait for the other routes' tankers and may lie a third
    /// farther away.
    /// </summary>
    [Theory]
    [InlineData("balanced", 1.5, false, 2, 0, 6, 0)]
    [InlineData("aggressive", 1.2, true, 1, 0, 6, 0)]
    [InlineData("defensive", 2.0, false, 2, 1, 30, 0)]
    [InlineData("economy", 1.5, false, 2, 0, 6, 1)]
    [InlineData("priorities:0.5:1:0", 1.35, true, 1, 0, 6, 0)]
    [InlineData("priorities:1:0.5:0", 1.75, false, 2, 1, 18, 0)]
    [InlineData("priorities:0:0.4:1", 1.38, false, 2, 0, 6, 1)]
    public void PresetsSetSuperiorityArmyTowersHomeGuardAndOilRoutes(string configurationId, double superiority,
        bool putsArmyFirst, int longRangeTowers, int extraMinimum, int minimumAttackUnits, int extraRoutes)
    {
        var strategy = new StrategyManager(ArgonConfiguration.Parse(configurationId), SkillHandicap.None);

        Assert.Equal(superiority, strategy.Superiority, precision: 6);
        Assert.Equal(putsArmyFirst, strategy.PutsArmyFirst);
        Assert.Equal(longRangeTowers, strategy.LongRangeTowers);
        Assert.Equal(extraMinimum, strategy.ExtraAreaMinimum);
        Assert.Equal(minimumAttackUnits, strategy.MinimumAttackUnits);
        Assert.Equal(extraRoutes, strategy.ExtraOilRoutes);
        Assert.Equal(extraRoutes > 0, strategy.ExpandsEarly);
        Assert.Equal(extraRoutes > 0 ? SupplyManager.LongSourceRouteCost : SupplyManager.MaximumSourceRouteCost,
            strategy.SourceRouteCost);
    }

    /// <summary>
    /// A defensive configuration attacks only with its larger number of units, which a lower skill level's smaller
    /// army limit caps.
    /// </summary>
    [Fact]
    public void DefensiveConfigurationAttacksOnlyWithItsLargerArmy()
    {
        var outpost = Place(new Point(60, 60), value: 1000, defense: 0, distance: 40);
        var decision = new AttackDecision(minimumUnits: AttackDecision.FullArmyUnits);
        var capped = new AttackDecision(armyLimitUnits: 15, minimumUnits: AttackDecision.FullArmyUnits);

        Assert.Null(decision.Choose([outpost], 10000, AttackDecision.FullArmyUnits - 1, 0, 2.0));
        Assert.Equal((outpost, "superior"), decision.Choose([outpost], 10000, AttackDecision.FullArmyUnits, 0, 2.0));
        Assert.Equal((outpost, "superior"), capped.Choose([outpost], 10000, 15, 0, 2.0));
    }

    /// <summary>
    /// The aggressive preset forms its army once the opening's first route delivers, while the opening still holds the
    /// camp.
    /// </summary>
    [Fact]
    public void AggressivePresetFormsTheArmyFromTheFirstDelivery()
    {
        HeadlessMatch match = Create(configurationId: "aggressive");
        OpeningManager opening = Opening(match);
        StrategyManager strategy = Player(match).Commander.Managers.OfType<StrategyManager>().Single();
        while (!opening.IsEconomyComplete && match.CurrentTick < OpeningManager.HandOverTicks)
        {
            AdvanceDecision(match);
        }

        AdvanceDecision(match);

        Assert.True(opening.IsEconomyComplete);
        Assert.False(opening.IsHandedOver);
        Assert.Equal(GamePhase.BuildUp, strategy.Phase);
        Assert.True(Player(match).Commander.Managers.OfType<CombatManager>().Single().WantsArmyProduction);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>The defensive preset raises the minimum the camp keeps at its approaches.</summary>
    [Fact]
    public void DefensivePresetRaisesTheCampMinimum()
    {
        HeadlessMatch balanced = Create();
        HeadlessMatch defensive = Create(configurationId: "defensive");
        AdvanceDecision(balanced);
        AdvanceDecision(defensive);

        Assert.True(Defense(defensive).DefenderDemand > Defense(balanced).DefenderDemand,
            $"{Defense(defensive).DefenderDemand} defenders against {Defense(balanced).DefenderDemand}");
    }

    /// <summary>
    /// The undefended outpost comes first; the army attacks with the superiority, after a sharp fall of the enemy's
    /// army, or, once it is full or resources stay unused, the weakest place it beats with the superiority, and never
    /// with fewer than six units. Except for the counter-attack, it also needs twice the strength of the enemy's known
    /// army.
    /// </summary>
    [Fact]
    public void AttackDecisionWeighsSuperiorityCounterAttackAndFullArmy()
    {
        var outpost = Place(new Point(60, 60), value: 1000, defense: 0, distance: 40);
        var camp = Place(new Point(100, 100), value: 8000, defense: 4000, distance: 80);
        var fort = Place(new Point(90, 30), value: 40000, defense: 6000, distance: 70);
        var decision = new AttackDecision();

        Assert.Equal(outpost, AttackDecision.Best([camp, outpost, fort]));
        Assert.Equal(fort, AttackDecision.Best([camp, fort]));
        Assert.Null(decision.Choose([outpost], 10000, AttackDecision.MinimumUnits - 1, 0, 1.5));
        Assert.Equal((outpost, "superior"), decision.Choose([camp, outpost], 1, AttackDecision.MinimumUnits, 0, 1.5));

        Assert.Null(decision.Choose([camp], 5999, 10, 0, 1.5));
        Assert.Equal((camp, "superior"), decision.Choose([camp], 6000, 10, 0, 1.5));
        Assert.Equal((camp, "superior"), decision.Choose([camp], 4800, 10, 0, 1.2));

        decision.Observe(0, Armies(10000));
        decision.Observe(AttackDecision.CounterAttackWindowTicks - 20, Armies(6000));
        Assert.Equal((camp, "counterAttack"), decision.Choose([camp], 4000, 10, 0, 1.5));
        Assert.Null(decision.Choose([camp], 3999, 10, 0, 1.5));
        decision.Observe(AttackDecision.CounterAttackWindowTicks + 20, Armies(6000));
        Assert.Null(decision.Choose([camp], 4000, 10, 0, 1.5));

        var citadel = Place(new Point(110, 20), value: 100000, defense: 20000, distance: 90);
        var depot = Place(new Point(30, 90), value: 10, defense: 1000, distance: 60);
        Assert.Null(decision.Choose([citadel, depot], 11999, AttackDecision.FullArmyUnits, 0, 1.5));
        Assert.Equal((depot, "fullArmy"),
            decision.Choose([citadel, depot], 12000, AttackDecision.FullArmyUnits, 0, 1.5));

        var calm = new AttackDecision();
        Assert.Null(calm.Choose([citadel, depot], 1499, AttackDecision.FullArmyUnits, 0, 1.5));
        Assert.Equal((depot, "fullArmy"), calm.Choose([citadel, depot], 1500, AttackDecision.FullArmyUnits, 0, 1.5));
        Assert.Equal((depot, "fullArmy"),
            calm.Choose([citadel, depot], 1500, 10, AttackDecision.IdleResourcesLimit + 1, 1.5));
        Assert.Null(calm.Choose([citadel, depot], 1500, 10, AttackDecision.IdleResourcesLimit, 1.5));

        var watched = new AttackDecision();
        watched.Observe(0, Armies(5000));
        Assert.Null(watched.Choose([camp], 9999, 10, 0, 1.5));
        Assert.Equal((camp, "superior"), watched.Choose([camp], 10000, 10, 0, 1.5));
    }

    /// <summary>
    /// An army at its limit attacks the weakest place it beats with the superiority, also when the enemy's known army is
    /// far stronger; below the limit, or without a beaten place, it keeps waiting. A lower skill level's smaller limit
    /// counts the same way.
    /// </summary>
    [Fact]
    public void ArmyAtItsLimitAttacksTheWeakestPlaceItBeats()
    {
        var camp = Place(new Point(100, 100), value: 8000, defense: 4000, distance: 80);
        var outpost = Place(new Point(60, 60), value: 100, defense: 2000, distance: 40);
        var decision = new AttackDecision();
        decision.Observe(0, Armies(100000));

        Assert.Null(decision.Choose([camp, outpost], 6000, AttackDecision.ArmyLimitUnits - 1, 0, 1.5));
        Assert.Equal((outpost, "armyLimit"),
            decision.Choose([camp, outpost], 6000, AttackDecision.ArmyLimitUnits, 0, 1.5));
        Assert.Equal((camp, "armyLimit"), decision.Choose([camp], 6000, AttackDecision.ArmyLimitUnits, 0, 1.5));
        Assert.Null(decision.Choose([camp], 5999, AttackDecision.ArmyLimitUnits, 0, 1.5));

        var limited = new AttackDecision(armyLimitUnits: 15);
        limited.Observe(0, Armies(100000));
        Assert.Null(limited.Choose([camp], 6000, 14, 0, 1.5));
        Assert.Equal((camp, "armyLimit"), limited.Choose([camp], 6000, 15, 0, 1.5));
    }

    /// <summary>
    /// With several enemies the army weighs only the army of the place's owner: it attacks the weak enemy's camp
    /// although all enemies together are far stronger, gathers toward the nearest enemy, and counters an enemy whose
    /// own army fell, not one whose army stays.
    /// </summary>
    [Fact]
    public void SeveralEnemiesAreWeighedOneByOne()
    {
        const int Strong = EnemyPlayerId;
        const int Weak = EnemyPlayerId + 1;
        var fortress = Place(new Point(100, 100), value: 8000, defense: 1000, distance: 40, owner: Strong);
        var village = Place(new Point(20, 100), value: 8000, defense: 1000, distance: 80, owner: Weak);
        var decision = new AttackDecision();
        decision.Observe(0, new Dictionary<int, int> { [Strong] = 20000, [Weak] = 2000 });

        Assert.Equal(22000, decision.EnemyArmy);
        Assert.Equal((village, "superior"), decision.Choose([fortress, village], 4000, 10, 0, 1.5));
        Assert.Null(decision.Choose([fortress, village], 3999, 10, 0, 1.5));
        Assert.Equal(fortress, AttackDecision.RallyCandidate([fortress, village]));

        decision.Observe(20, new Dictionary<int, int> { [Strong] = 10000, [Weak] = 2000 });
        Assert.True(decision.IsEnemyArmyBroken(Strong));
        Assert.False(decision.IsEnemyArmyBroken(Weak));
        Assert.Equal((fortress, "counterAttack"), decision.Choose([fortress, village], 1000, 10, 0, 1.5));
    }

    /// <summary>
    /// Of two enemies the army beats, the nearer one comes first, although the farther one has a place with a lower
    /// defense per value, or a lower defense for the full army; among the nearer enemy's places the choice is the
    /// same as with one enemy.
    /// </summary>
    [Fact]
    public void NearestEnemyComesFirst()
    {
        const int Near = EnemyPlayerId;
        const int Far = EnemyPlayerId + 1;
        var outpost = Place(new Point(40, 20), value: 1000, defense: 500, distance: 30, owner: Near);
        var depot = Place(new Point(50, 20), value: 4000, defense: 500, distance: 35, owner: Near);
        var village = Place(new Point(100, 100), value: 8000, defense: 500, distance: 90, owner: Far);
        var decision = new AttackDecision();
        decision.Observe(0, new Dictionary<int, int> { [Near] = 1000, [Far] = 1000 });

        Assert.Equal((depot, "superior"), decision.Choose([village, outpost, depot], 4000, 10, 0, 1.5));
        Assert.Equal(depot, AttackDecision.RallyCandidate([village, outpost, depot]));

        var camp = Place(new Point(45, 30), value: 40000, defense: 3000, distance: 32, owner: Near);
        var fort = Place(new Point(100, 90), value: 80000, defense: 3000, distance: 85, owner: Far);
        var hut = Place(new Point(90, 100), value: 100, defense: 100, distance: 88, owner: Far);
        Assert.Equal((outpost, "fullArmy"), decision.Choose([fort, hut, camp, outpost], 4000, 30, 0, 1.5));
    }

    /// <summary>
    /// An army whose camp is lost attacks the weakest place of the nearest enemy at once, without the superiority,
    /// the enemy army factor or the fewest units, but not without units.
    /// </summary>
    [Fact]
    public void LostCampAttacksTheNearestEnemyAtOnce()
    {
        const int Near = EnemyPlayerId;
        const int Far = EnemyPlayerId + 1;
        var outpost = Place(new Point(40, 20), value: 1000, defense: 5000, distance: 30, owner: Near);
        var camp = Place(new Point(45, 30), value: 40000, defense: 9000, distance: 32, owner: Near);
        var hut = Place(new Point(90, 100), value: 100, defense: 100, distance: 88, owner: Far);
        var decision = new AttackDecision();
        decision.Observe(0, new Dictionary<int, int> { [Near] = 50000, [Far] = 1000 });

        Assert.Null(decision.Choose([hut, camp, outpost], 1000, 3, 0, 1.5));
        Assert.Equal((outpost, "lastStand"), decision.Choose([hut, camp, outpost], 1000, 3, 0, 1.5, isCampLost: true));
        Assert.Null(decision.Choose([hut, camp, outpost], 0, 0, 0, 1.5, isCampLost: true));
        Assert.Null(decision.Choose([], 1000, 3, 0, 1.5, isCampLost: true));
    }

    /// <summary>
    /// An enemy's units within reach of a third player's structure fight that player and are left out of its army,
    /// while its units in the field count.
    /// </summary>
    [Fact]
    public void EnemyFightingAThirdPlayerLeavesThatArmyOut()
    {
        HeadlessMatch match = Create(thirdPlayer: true);
        AddStructure(match, CampBuildingSet.Resolve(GameSpriteFaction.Ashborn).PowerStationDefinitionId, 100, 60,
            ThirdPlayerId);
        int army = DefendingArmy(match);

        AddTank(match, new Point(100, 64));
        Assert.Equal(army, DefendingArmy(match));

        AddTank(match, new Point(60, 60));
        Assert.True(DefendingArmy(match) > army);
    }

    /// <summary>
    /// An enemy that allied with the third player during the match no longer fights it, so its units next to the
    /// partner's structures defend again: the alliances of the match decide, not the lobby teams.
    /// </summary>
    [Fact]
    public void EnemyAlliedDuringTheMatchKeepsItsArmyNearThePartner()
    {
        HeadlessMatch match = Create(thirdPlayer: true);
        AddStructure(match, CampBuildingSet.Resolve(GameSpriteFaction.Ashborn).PowerStationDefinitionId, 100, 60,
            ThirdPlayerId);
        AddTank(match, new Point(100, 64));
        int engagedArmy = DefendingArmy(match);

        match.State.Match.DeclareAlliance(EnemyPlayerId, ThirdPlayerId);
        match.State.Match.DeclareAlliance(ThirdPlayerId, EnemyPlayerId);

        Assert.True(DefendingArmy(match) > engagedArmy);
    }

    /// <summary>Creates a place of an enemy that the army may attack.</summary>
    private static AttackCandidate Place(Point tile, int value, int defense, int distance, int owner = EnemyPlayerId) =>
        new(tile, owner, value, defense, distance);

    /// <summary>Gets the ground army of the single enemy, as the attack decision observes it.</summary>
    private static Dictionary<int, int> Armies(int power) => new() { [EnemyPlayerId] = power };

    /// <summary>
    /// After the opening the army forms at the staging point, departs only once the forecast of the sortie
    /// approves the attack, and eliminates the passive starting force at its start.
    /// </summary>
    [Fact]
    public void ArmyFormsAfterTheOpeningAndEliminatesAPassiveStart()
    {
        var collector = new DecisionCollector();
        HeadlessMatch match = Create(observer: collector);
        for (int decision = 0; decision < 2500 && !match.IsComplete; decision++)
        {
            AdvanceUntilDecided(match);
        }

        Assert.True(match.IsComplete);
        Assert.Equal([ArgonPlayerId], match.CreateResult().WinningPlayerIds);
        Assert.Equal(["BuildUp", "Pressure"], collector.Strategy("Phase").Select(record => (string)record.Values["to"]!));

        AiDecisionRecord approval = collector.Strategy("ApproveAttack").First();
        Assert.Equal("forecast", approval.Values["reason"]);
        Assert.InRange((int)approval.Values["armyUnits"]!, AttackDecision.MinimumUnits, int.MaxValue);
        Assert.True((double)approval.Values["forecastNow"]! >= (double)approval.Values["forecastRequired"]!);

        AiDecisionRecord departure = collector.Decisions.First(record =>
            record.Decision == "SquadState" && (string)record.Values["to"]! == "Advancing");
        Assert.True(departure.Tick >= approval.Tick, $"departed at {departure.Tick}, approved at {approval.Tick}");
        Assert.Contains(collector.Decisions, record => record.Decision == "RequestArmy");
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// An opening that cannot complete, here without any money, hands the camp over to the strategy after 20 min:
    /// the army forms while the opening goes on.
    /// </summary>
    [Fact]
    public void StalledOpeningHandsTheCampOverAfterTwentyMinutes()
    {
        HeadlessMatch match = Create(resources: 0);
        OpeningManager opening = Opening(match);
        StrategyManager strategy = Player(match).Commander.Managers.OfType<StrategyManager>().Single();
        while (match.CurrentTick < OpeningManager.HandOverTicks)
        {
            AdvanceDecision(match);
        }

        Assert.False(opening.IsHandedOver);
        Assert.Equal(GamePhase.Opening, strategy.Phase);

        AdvanceDecision(match);
        AdvanceDecision(match);

        Assert.True(opening.IsHandedOver);
        Assert.False(opening.IsCompleted);
        Assert.Equal(GamePhase.BuildUp, strategy.Phase);
        Assert.True(Player(match).Commander.Managers.OfType<CombatManager>().Single().WantsArmyProduction);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>An undefended building far from the enemy camp is attacked before the camp with its tower.</summary>
    [Fact]
    public void UndefendedOutpostIsAttackedBeforeTheDefendedCamp()
    {
        var collector = new DecisionCollector();
        HeadlessMatch match = Create(observer: collector);
        CampBuildingSet enemy = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids);
        AddStructure(match, enemy.HeadquartersDefinitionId, 108, 104);
        AddStructure(match, enemy.GuardTowerDefinitionId, 100, 94);
        AddStructure(match, enemy.PowerStationDefinitionId, 50, 100);
        for (int decision = 0; decision < 2500 && !match.IsComplete && !collector.Strategy("ApproveAttack").Any();
             decision++)
        {
            AdvanceUntilDecided(match);
        }

        Point target = (Point)collector.Strategy("ApproveAttack").First().Values["target"]!;
        Assert.InRange(Math.Max(Math.Abs(target.X - 50), Math.Abs(target.Y - 100)), 0, 6);
    }

    /// <summary>Adds a structure of the opponent, or of another player, with its anchor at a tile.</summary>
    private static void AddStructure(HeadlessMatch match, int definitionId, int column, int row,
        int ownerId = EnemyPlayerId)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        match.State.Map.AddEntity(StructureFactory.Create(definition,
            definition.Footprint.GetAnchorPosition(column, row), ownerId));
    }

    /// <summary>Adds a tank of the opponent at a tile.</summary>
    private static void AddTank(HeadlessMatch match, Point tile)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(
            CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids).TankVehicleDefinitionId);
        match.State.Map.AddEntity(new Vehicle(AiGeometry.GetPosition(tile), definition.MaximumHitPoints,
            EnemyPlayerId, definition.DefinitionId, definition.SpriteId));
    }

    /// <summary>Gets the opponent's army that defends it, as Argon would observe it now.</summary>
    private static int DefendingArmy(HeadlessMatch match)
    {
        var scope = new AiDecisionScope();
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], scope);
        var commands = new AiCommandIssuer(match.State, ArgonPlayerId, new AiCommandSequenceSource(), _ => true, 0,
            scope);
        var worldModel = new WorldModel();
        worldModel.Update(world);
        int army = AttackDecision.DefendingArmies(new DecisionContext(world, commands, worldModel, []))
            .GetValueOrDefault(EnemyPlayerId);
        scope.Invalidate();
        return army;
    }

    /// <summary>Advances one think interval, stopping early when the match is decided.</summary>
    private static void AdvanceUntilDecided(HeadlessMatch match)
    {
        for (int tick = 0; tick < Player(match).Profile.ThinkIntervalTicks && !match.IsComplete; tick++)
        {
            match.AdvanceTick();
        }
    }

    /// <summary>Gets Argon's camp defense.</summary>
    private static CampDefenseManager Defense(HeadlessMatch match) =>
        Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
}
