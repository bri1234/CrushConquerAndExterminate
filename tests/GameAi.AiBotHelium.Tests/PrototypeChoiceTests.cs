/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameAi.AiBotHelium.Orders;
using GameCoreLib.Combat;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies modular candidate utility, configuration identity, and the anti-air override.</summary>
public sealed class PrototypeChoiceTests
{
    /// <summary>Includes both chassis and module costs and durations with integer truncation.</summary>
    /// <param name="definitionId">The rated Remnants chassis.</param>
    /// <param name="expected">The manually calculated utility of the neutral radar module.</param>
    [Theory]
    [InlineData(133, 20547)]
    [InlineData(136, 26666)]
    [InlineData(139, 32467)]
    public void ModularUtilityAddsTheWeaponCostAndTime(int definitionId, long expected)
    {
        PrototypeChassisSize size = PrototypeChassisResolver.GetChassisSize(definitionId);
        var configuration = new PrototypeConfiguration(size, 9);
        Assert.Equal(expected, UnitChoice.GetUtility(definitionId, CreateEnemy(DamageClass.Vehicle), configuration));
    }

    /// <summary>Ranks different weapons on the same chassis against the actual enemy class and retains both configurations.</summary>
    /// <param name="enemyClass">The enemy target class.</param>
    /// <param name="bestWeapon">The expected preferred weapon index.</param>
    [Theory]
    [InlineData(DamageClass.Aircraft, 15)]
    [InlineData(DamageClass.Vehicle, 18)]
    public void TheMountedWeaponDeterminesThePreferredCandidate(DamageClass enemyClass, int bestWeapon)
    {
        var antiAir = new PrototypeConfiguration(PrototypeChassisSize.Medium, 15);
        var plasma = new PrototypeConfiguration(PrototypeChassisSize.Medium, 18);
        ProductionFacts facts = CreateFacts(CreateEnemy(enemyClass), [antiAir, plasma]);
        var orders = new OrderList();
        new UnitChoice().AddOrders(orders, HeliumRoles.Resolve(GameSpriteFaction.Remnants), facts);

        Assert.Equal([2, 1, 0], orders.Orders.Select(order => order.Priority));
        Assert.All(orders.Orders, order => Assert.Equal(136, order.DefinitionId));
        Assert.Equal(bestWeapon, orders.Orders[1].PrototypeConfiguration!.Value.WeaponIndex);
        Assert.Equal(bestWeapon, orders.Orders[2].PrototypeConfiguration!.Value.WeaponIndex);
        Assert.NotEqual(bestWeapon, orders.Orders[0].PrototypeConfiguration!.Value.WeaponIndex);
    }

    /// <summary>Uses the exact aircraft and own-quarter thresholds when replacing the second vehicle candidate.</summary>
    /// <param name="ownAntiAir">The own anti-air modular vehicles.</param>
    /// <param name="enemyAircraft">The enemy aircraft.</param>
    /// <param name="ownVehicles">The own armed ground vehicles.</param>
    /// <param name="unlocked">Whether the anti-air design is available.</param>
    /// <param name="expectedOverride">Whether the second candidate should be replaced.</param>
    [Theory]
    [InlineData(0, 0, 4, true, false)]
    [InlineData(0, 1, 4, true, true)]
    [InlineData(1, 1, 4, true, false)]
    [InlineData(1, 2, 4, true, true)]
    [InlineData(1, 2, 3, true, false)]
    [InlineData(0, 1, 4, false, false)]
    public void AntiAirOverrideKeepsTheOriginalBoundaries(int ownAntiAir, int enemyAircraft, int ownVehicles,
        bool unlocked, bool expectedOverride)
    {
        HeliumRoles roles = HeliumRoles.Resolve(GameSpriteFaction.Remnants);
        ProductionFacts facts = CreateFacts(CreateEnemy(DamageClass.Vehicle),
            unlocked ? [roles.AntiAirPrototypeConfiguration] : []) with
        {
            UnlockedDefinitionIds = new HashSet<int> { 53, 54, 136 },
            OwnAntiAirVehicleCount = ownAntiAir,
            EnemyAircraftCount = enemyAircraft,
            OwnVehicleCount = ownVehicles,
        };
        var orders = new OrderList();
        new UnitChoice().AddOrders(orders, roles, facts);

        HeliumOrder second = Assert.Single(orders.Orders, order => order.Priority == 2);
        Assert.Equal(expectedOverride, second.PrototypeConfiguration == roles.AntiAirPrototypeConfiguration);
    }

    /// <summary>Gets the faction's medium chassis and anti-air module.</summary>
    /// <param name="faction">The producing faction.</param>
    /// <param name="definitionId">The expected medium chassis.</param>
    /// <param name="weaponIndex">The expected faction-specific anti-air module.</param>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants, 136, 15)]
    [InlineData(GameSpriteFaction.Ashborn, 137, 16)]
    [InlineData(GameSpriteFaction.Mechanoids, 138, 17)]
    public void AntiAirDesignMatchesTheOriginalFactionTable(GameSpriteFaction faction, int definitionId, int weaponIndex)
    {
        PrototypeConfiguration design = HeliumRoles.Resolve(faction).AntiAirPrototypeConfiguration;
        Assert.Equal(PrototypeChassisSize.Medium, design.ChassisSize);
        Assert.Equal(weaponIndex, design.WeaponIndex);
        Assert.Equal(definitionId, PrototypeChassisResolver.GetDefinitionId(design, faction));
        Assert.Equal(PrototypeSupportModules.None, design.SupportModules);
    }

    /// <summary>
    /// Applies the normal movement filter to modular candidates while allowing the anti-air defense override.
    /// </summary>
    [Fact]
    public void ModularAttackCandidatesNeedAReachableEnemy()
    {
        HeliumRoles roles = HeliumRoles.Resolve(GameSpriteFaction.Remnants);
        ProductionFacts facts = CreateFacts(CreateEnemy(DamageClass.Vehicle), [roles.AntiAirPrototypeConfiguration]) with
        {
            EnemyReachMask = RegionGraph.WaterEdgeMask,
        };
        var orders = new OrderList();
        new UnitChoice().AddOrders(orders, roles, facts);
        Assert.Empty(orders.Orders);

        new UnitChoice().AddOrders(orders, roles, facts with { EnemyAircraftCount = 1 });
        HeliumOrder defensiveOrder = Assert.Single(orders.Orders);
        Assert.Equal(roles.AntiAirPrototypeConfiguration, defensiveOrder.PrototypeConfiguration);
    }

    /// <summary>Creates an enemy profile with ten damage against ground vehicles and one hundred hit points in one class.</summary>
    /// <param name="targetClass">The enemy class to counter.</param>
    /// <returns>The profile used for hand calculations and counter selection.</returns>
    private static CombatProfile CreateEnemy(DamageClass targetClass)
    {
        var enemy = new CombatProfile();
        enemy.Add(new Effectiveness(1, 10, 1, 1, 1), targetClass, 100);
        return enemy;
    }

    /// <summary>Creates facts for one idle vehicle factory and the medium Remnants chassis.</summary>
    /// <param name="enemy">The enemy combat profile.</param>
    /// <param name="designs">The available chassis and module combinations.</param>
    /// <returns>The candidate selection inputs.</returns>
    private static ProductionFacts CreateFacts(CombatProfile enemy, IReadOnlyList<PrototypeConfiguration> designs) => new()
    {
        EnemyForces = enemy,
        UnlockedDefinitionIds = new HashSet<int> { 136 },
        PrototypeCandidates = designs,
        EnemyReachMask = RegionGraph.AllMovementMask,
        VehicleFactoryCount = 1,
        OwnVehicleCount = 4,
        IncomeValue = 2,
    };
}
