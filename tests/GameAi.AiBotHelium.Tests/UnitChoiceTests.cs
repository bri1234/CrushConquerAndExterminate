/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameAi.AiBotHelium.Orders;
using GameCoreLib.Combat;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies the counter utility and the list protocol of the unit choice.</summary>
/// <remarks>
/// The Remnants Machine Shop builds the Dirt Bike (51), Hover Buggy (52), ATV (53),
/// Viper Tank (54), Barrage Craft (55), Ironclad (56), Behemoth (57), Falcon (124)
/// and Condor (127). The Barracks train the Machine Gunner (6), Grenadier (9),
/// Flamer (12), Rocketeer (15) and Laser Rifleman (18).
/// </remarks>
public sealed class UnitChoiceTests
{
    /// <summary>The Remnants' units up to factory and barracks level 2.</summary>
    private static readonly int[] LevelTwoUnits = [6, 9, 12, 51, 52, 53, 54];

    /// <summary>The Remnants' units up to factory and barracks level 3.</summary>
    private static readonly int[] LevelThreeUnits = [6, 9, 12, 15, 51, 52, 53, 54, 55];

    /// <summary>Every Remnants unit.</summary>
    private static readonly int[] AllUnits = [6, 9, 12, 15, 18, 24, 51, 52, 53, 54, 55, 56, 57, 124, 127, 130];

    private static readonly HeliumRoles Roles = HeliumRoles.Resolve(GameSpriteFaction.Remnants);

    /// <summary>Two Mechanoids fighters 126 and two bombers 129.</summary>
    private static readonly CombatProfile AircraftEnemy = CreateEnemy((126, 2), (129, 2));

    /// <summary>Rates two units against a single enemy machine gunner as calculated by hand.</summary>
    /// <remarks>
    /// The enemy totals of one machine gunner [93, 18, 18, 9, 1] with 450 hit points scale to the
    /// damage [257, 50, 50, 25, 3] and the hit points [257, 52, 52, 52, 52], sum 465. The machine
    /// gunner covers 257·93 + 52·(18 + 18 + 9 + 1) = 26293, so (26293 / 465) · 450 / 257 · 100000 /
    /// (100 + 10) = 56 · 450 / 257 · 100000 / 110 = 98 · 100000 / 110 = 89090. The jeep [399, 159,
    /// 159, 27, 1] with 1250 hit points covers 120535: (120535 / 465) · 1250 / 50 · 100000 / (300 +
    /// 15) = 259 · 1250 / 50 · 100000 / 315 = 2055555.
    /// </remarks>
    /// <param name="definitionId">The rated unit.</param>
    /// <param name="expected">The utility calculated by hand.</param>
    [Theory]
    [InlineData(6, 89090)]
    [InlineData(53, 2055555)]
    public void TheUtilityFollowsTheOriginalFormula(int definitionId, long expected)
    {
        Assert.Equal(expected, UnitChoice.GetUtility(definitionId, CreateEnemy(6, 1)));
    }

    /// <summary>
    /// Counters enemy infantry with the jeep and the machine gunner, and enemy vehicles with the
    /// Viper and the grenadier, ordering the best twice and the second once at rotation 0.
    /// </summary>
    /// <param name="enemyId">The enemy unit.</param>
    /// <param name="enemyCount">The number of enemy units.</param>
    /// <param name="vehicleBest">The expected best vehicle.</param>
    /// <param name="vehicleSecond">The expected second vehicle.</param>
    /// <param name="infantryBest">The expected best infantry.</param>
    /// <param name="infantrySecond">The expected second infantry.</param>
    [Theory]
    [InlineData(8, 10, 53, 54, 6, 9)] // Mechanoids seeder infantry
    [InlineData(68, 6, 54, 52, 9, 12)] // Mechanoids robot tanks
    public void EachFactoryCountersTheEnemyClass(int enemyId, int enemyCount, int vehicleBest, int vehicleSecond,
        int infantryBest, int infantrySecond)
    {
        ProductionFacts facts = CreateFacts(CreateEnemy(enemyId, enemyCount), LevelTwoUnits);

        Assert.Equal(
            [(2, vehicleSecond), (2, infantrySecond), (1, vehicleBest), (1, infantryBest), (0, vehicleBest), (0, infantryBest)],
            GetOrders(new UnitChoice(), facts));
    }

    /// <summary>Counters enemy fighters and bombers with the own fighter and the rocket launcher.</summary>
    [Fact]
    public void AgainstAircraftTheFighterAndTheRocketLauncherLead()
    {
        ProductionFacts facts = CreateFacts(AircraftEnemy, AllUnits) with
        {
            EnemyAircraftCount = 4,
            OwnAntiAirInfantryCount = 1,
        };

        Assert.Equal([(2, 57), (2, 18), (1, 124), (1, 15), (0, 124), (0, 15)], GetOrders(new UnitChoice(), facts));
    }

    /// <summary>Replaces the second barracks candidate with the rocket launcher against more than four aircraft per own one.</summary>
    /// <param name="ownAntiAirInfantry">The own rocket launchers.</param>
    /// <param name="enemyAircraft">The enemy aircraft.</param>
    /// <param name="expectedSecond">The expected second barracks candidate.</param>
    [Theory]
    [InlineData(0, 0, 9)]
    [InlineData(0, 1, 15)]
    [InlineData(1, 4, 9)]
    [InlineData(1, 5, 15)]
    public void TheRocketLauncherReplacesTheSecondInfantryAgainstAircraft(int ownAntiAirInfantry, int enemyAircraft,
        int expectedSecond)
    {
        ProductionFacts facts = CreateFacts(CreateEnemy(8, 10), LevelThreeUnits) with
        {
            EnemyAircraftCount = enemyAircraft,
            OwnAntiAirInfantryCount = ownAntiAirInfantry,
        };

        Assert.Contains((2, expectedSecond), GetOrders(new UnitChoice(), facts));
        Assert.DoesNotContain((2, expectedSecond == 9 ? 15 : 9), GetOrders(new UnitChoice(), facts));
    }

    /// <summary>Starts the barracks list with the basic infantry and the vehicle list empty.</summary>
    [Fact]
    public void TheStartEntriesFillMissingPlaces()
    {
        ProductionFacts facts = CreateFacts(CreateEnemy(8, 10), [6, 53]);

        Assert.Equal([(2, 6), (1, 53), (1, 6), (0, 53), (0, 6)], GetOrders(new UnitChoice(), facts));
    }

    /// <summary>Shifts the priorities by one for every new combat unit and ignores units it has seen.</summary>
    [Fact]
    public void EveryNewCombatUnitRotatesThePriorities()
    {
        var choice = new UnitChoice();
        Guid first = Guid.NewGuid();
        Guid second = Guid.NewGuid();
        Guid third = Guid.NewGuid();
        ProductionFacts facts = CreateFacts(CreateEnemy(8, 10), LevelTwoUnits) with { BarracksCount = 0 };

        choice.CountNewUnits([first]);
        Assert.Equal(1, choice.Rotation);
        Assert.Equal([(2, 53), (1, 53), (0, 54)], GetOrders(choice, facts));

        choice.CountNewUnits([first, second, third]);
        Assert.Equal(0, choice.Rotation);
        choice.CountNewUnits([second]);
        Assert.Equal(0, choice.Rotation);
    }

    /// <summary>Orders the second candidate a second time with more than three factories of its kind.</summary>
    [Fact]
    public void MoreThanThreeFactoriesOrderTheSecondCandidateTwice()
    {
        ProductionFacts facts = CreateFacts(CreateEnemy(8, 10), LevelTwoUnits) with
        {
            VehicleFactoryCount = 4,
            BarracksCount = 0,
        };

        Assert.Equal([(2, 54), (1, 53), (0, 53), (0, 54)], GetOrders(new UnitChoice(), facts));
    }

    /// <summary>Pauses the barracks at four infantry per vehicle unless something at home was hit.</summary>
    /// <param name="infantry">The own infantry.</param>
    /// <param name="vehicles">The own vehicles.</param>
    /// <param name="isHomeThreatened">Whether something at home was hit recently.</param>
    /// <param name="paused">Whether the barracks are expected to pause.</param>
    [Theory]
    [InlineData(7, 2, false, false)]
    [InlineData(8, 2, false, true)]
    [InlineData(8, 2, true, false)]
    [InlineData(8, 0, false, false)]
    public void TheBarracksPauseAtFourInfantryPerVehicle(int infantry, int vehicles, bool isHomeThreatened, bool paused)
    {
        ProductionFacts facts = CreateFacts(CreateEnemy(8, 10), LevelTwoUnits) with
        {
            OwnInfantryCount = infantry,
            OwnVehicleCount = vehicles,
            IsHomeThreatened = isHomeThreatened,
        };

        Assert.Equal(paused, UnitChoice.IsInfantryPaused(facts));
        Assert.Equal(paused, !GetOrders(new UnitChoice(), facts).Any(order => order.DefinitionId == 6));
    }

    /// <summary>
    /// Leaves out aircraft when more than a quarter of the enemy combatants are anti-air, or when
    /// Helium has half as many aircraft as vehicles and every class reaches the enemy.
    /// </summary>
    /// <param name="antiAir">The enemy anti-air among eight combatants.</param>
    /// <param name="ownAircraft">The own aircraft beside four own vehicles.</param>
    /// <param name="reachMask">The reach mask of the enemy buildings.</param>
    /// <param name="banned">Whether aircraft are expected to stay out.</param>
    [Theory]
    [InlineData(2, 0, 7, false)]
    [InlineData(3, 0, 7, true)]
    [InlineData(0, 2, 7, true)]
    [InlineData(0, 2, 3, false)]
    public void StrongAntiAirOrEnoughAircraftKeepAircraftOut(int antiAir, int ownAircraft, int reachMask, bool banned)
    {
        ProductionFacts facts = CreateFacts(AircraftEnemy, AllUnits) with
        {
            EnemyCombatantCount = 8,
            EnemyAntiAirCount = antiAir,
            OwnVehicleCount = 4,
            OwnAircraftCount = ownAircraft,
            EnemyReachMask = reachMask,
        };

        Assert.Equal(banned, UnitChoice.AreAircraftBanned(facts));
        Assert.Equal(banned, !GetOrders(new UnitChoice(), facts).Any(order => order.DefinitionId == 124));
    }

    /// <summary>
    /// Chooses only hovercraft when water separates the enemy, and infantry only once a transporter
    /// can carry it.
    /// </summary>
    /// <param name="transporters">The own transporters.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void OnlyUnitsThatReachTheEnemyAreChosen(int transporters)
    {
        ProductionFacts facts = CreateFacts(CreateEnemy(8, 10), LevelThreeUnits) with
        {
            EnemyReachMask = RegionGraph.WaterEdgeMask,
            TransporterCount = transporters,
        };

        (int Priority, int DefinitionId)[] orders = GetOrders(new UnitChoice(), facts);

        Assert.Equal([52, 55], orders.Select(order => order.DefinitionId).Where(IsVehicle).Distinct().Order());
        Assert.Equal(transporters > 0, orders.Any(order => !IsVehicle(order.DefinitionId)));
    }

    /// <summary>Builds the candidate lists regardless of income; the processor alone gates execution.</summary>
    /// <param name="incomeValue">The income value.</param>
    /// <param name="resources">The resources Helium owns.</param>
    [Theory]
    [InlineData(2, 0)]
    [InlineData(1, 0)]
    [InlineData(1, 3000)]
    [InlineData(1, 3001)]
    [InlineData(0, 0)]
    public void CandidateSelectionDoesNotWaitForIncome(int incomeValue, int resources)
    {
        ProductionFacts facts = CreateFacts(CreateEnemy(8, 10), LevelTwoUnits) with
        {
            IncomeValue = incomeValue,
            Resources = resources,
        };

        Assert.NotEmpty(GetOrders(new UnitChoice(), facts));
    }

    /// <summary>Gets whether a Remnants unit comes from the vehicle factory.</summary>
    /// <param name="definitionId">The unit definition.</param>
    /// <returns>Whether the vehicle factory produces it.</returns>
    private static bool IsVehicle(int definitionId) =>
        ProductionDefinitionCatalog.Get(definitionId).ProducerDefinitionId == Roles.Camp.VehicleFactoryDefinitionId;

    /// <summary>Creates the scaled enemy totals of a group of equal units.</summary>
    /// <param name="definitionId">The enemy unit.</param>
    /// <param name="count">The number of enemy units.</param>
    /// <returns>The enemy totals with damage and hit points each scaled to 1 to 257.</returns>
    private static CombatProfile CreateEnemy(int definitionId, int count) => CreateEnemy((definitionId, count));

    /// <summary>Creates the scaled enemy totals of several groups of equal units.</summary>
    /// <param name="groups">The enemy unit and the number of units of every group.</param>
    /// <returns>The enemy totals with damage and hit points each scaled to 1 to 257.</returns>
    private static CombatProfile CreateEnemy(params (int DefinitionId, int Count)[] groups)
    {
        var enemy = new CombatProfile();
        foreach ((int definitionId, int count) in groups)
        {
            for (int index = 0; index < count; index++)
            {
                enemy.Add(
                    Effectiveness.ForDefinition(definitionId),
                    DefinitionTraits.GetTargetClass(definitionId, DamageClass.Vehicle),
                    UnitDefinitionCatalog.Get(definitionId).MaximumHitPoints);
            }
        }

        return enemy.CreateNormalized();
    }

    /// <summary>
    /// Creates the facts of a camp with one vehicle factory, one barracks and four vehicles, whose units
    /// reach the enemy buildings with every movement class.
    /// </summary>
    /// <param name="enemy">The scaled enemy totals.</param>
    /// <param name="unlocked">The unlocked units.</param>
    /// <returns>The facts.</returns>
    private static ProductionFacts CreateFacts(CombatProfile enemy, int[] unlocked) => new()
    {
        EnemyForces = enemy,
        EnemyCombatantCount = 10,
        HasEnemyBuildings = true,
        EnemyReachMask = RegionGraph.AllMovementMask,
        UnlockedDefinitionIds = unlocked.ToHashSet(),
        VehicleFactoryCount = 1,
        BarracksCount = 1,
        OwnVehicleCount = 4,
        IncomeValue = 2,
    };

    /// <summary>Lets a unit choice order and lists its orders.</summary>
    /// <param name="choice">The unit choice.</param>
    /// <param name="facts">The facts of the decision.</param>
    /// <returns>The priority and unit of every order, highest priority first.</returns>
    private static (int Priority, int DefinitionId)[] GetOrders(UnitChoice choice, ProductionFacts facts)
    {
        var orders = new OrderList();
        choice.AddOrders(orders, Roles, facts);
        return orders.Orders.Select(order => (order.Priority, order.DefinitionId)).ToArray();
    }
}
