/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.Production;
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
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies when Argon prefers a prototype design to a regular unit.</summary>
public sealed class PrototypeChoiceTests
{
    /// <summary>The factory level that unlocks the medium chassis, the smallest one carrying anti-air.</summary>
    private const int MediumChassisLevel = 3;

    /// <summary>The weapons level that unlocks the anti-air weapon group.</summary>
    private const int PrototypeWeaponsLevel = 3;

    /// <summary>
    /// No regular vehicle hits aircraft. While the air defense is short, the factory would stand idle without the
    /// anti-air design.
    /// </summary>
    /// <param name="faction">Argon's faction.</param>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void MissingAirDefenseLetsTheFactoryBuildTheAntiAirDesign(GameSpriteFaction faction)
    {
        HeadlessMatch match = CreateWithLevels(faction, MediumChassisLevel, PrototypeWeaponsLevel);
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], new AiDecisionScope());

        IReadOnlyList<UnitCandidate> chosen = UnitChoice.Rank(world, AircraftEnemies(faction), needsGround: true, []);

        UnitCandidate factoryChoice = Assert.Single(chosen, candidate =>
            candidate.ProducerDefinitionId == CampBuildingSet.Resolve(faction).VehicleFactoryDefinitionId);
        Assert.NotNull(factoryChoice.Design);
        Assert.True(CombatLoadoutResolver.TryResolve(factoryChoice.DefinitionId, factoryChoice.ConfigurationWord,
            out CombatDefinition? combat));
        Assert.True(CombatPower.CanDamageAir(combat));
    }

    /// <summary>A factory below the level of the medium chassis offers no anti-air design yet.</summary>
    [Fact]
    public void LowFactoryLevelOffersNoDesign()
    {
        const GameSpriteFaction Faction = GameSpriteFaction.Remnants;
        HeadlessMatch match = CreateWithLevels(Faction, MediumChassisLevel - 1, PrototypeWeaponsLevel);
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], new AiDecisionScope());

        IReadOnlyList<UnitCandidate> chosen = UnitChoice.Rank(world, AircraftEnemies(Faction), needsGround: true, []);

        Assert.All(chosen, candidate => Assert.Null(candidate.Design));
    }

    /// <summary>A prototype costs too much per strength to replace a regular vehicle against ground units.</summary>
    /// <param name="faction">Argon's faction.</param>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void GroundEnemiesKeepTheRegularVehicles(GameSpriteFaction faction)
    {
        HeadlessMatch match = CreateWithLevels(faction, UpgradeEffectResolver.MaximumUpgradeLevel, UpgradeEffectResolver.MaximumUpgradeLevel);
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], new AiDecisionScope());
        EnemyKind[] enemies = [.. ProductionDefinitionCatalog.All
            .Where(product => product.Faction != faction && product.Kind == ProductionProductKind.Vehicle &&
                CombatDefinitionCatalog.TryGet(product.DefinitionId, out CombatDefinition? combat) && combat.IsArmed)
            .Select(product => new EnemyKind(CombatDefinitionCatalog.Get(product.DefinitionId), false, 1))];

        IReadOnlyList<UnitCandidate> chosen = UnitChoice.Rank(world, enemies, needsGround: true, []);

        Assert.NotEmpty(chosen);
        Assert.All(chosen, candidate => Assert.Null(candidate.Design));
    }

    /// <summary>Two pod cannons at the goal warrant a long-range vehicle even after seeing many light bikes.</summary>
    [Fact]
    public void FortifiedGoalFavorsVehiclesThatCanMatchTowerRange()
    {
        HeadlessMatch match = CreateWithLevels(GameSpriteFaction.Remnants, 5, 5);
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], new AiDecisionScope());
        var bikes = new EnemyKind(CombatDefinitionCatalog.Get(51), false, 20);
        var tower = new EnemyKind(CombatDefinitionCatalog.Get(108), false, 1);

        UnitCandidate choice = UnitChoice.Rank(world, [bikes, tower, tower], true, [])[0];

        Assert.True(CombatLoadoutResolver.TryResolve(choice.DefinitionId, choice.ConfigurationWord,
            out CombatDefinition? combat));
        Assert.True(combat.MaximumRangeInPixels >= tower.Combat.MaximumRangeInPixels);
        Assert.True(CombatPower.FiringRate(combat, DamageClass.Building, false) > 0);
    }

    /// <summary>A request for a design reserves what the design costs, not what the bare chassis costs.</summary>
    [Fact]
    public void RequestForADesignCostsTheWholeDesign()
    {
        HeadlessMatch match = CreateWithLevels(GameSpriteFaction.Remnants, MediumChassisLevel, PrototypeWeaponsLevel);
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], new AiDecisionScope());
        var design = new PrototypeConfiguration(PrototypeChassisSize.Medium, 0);
        int chassis = PrototypeChassisResolver.GetDefinitionId(GameSpriteFaction.Remnants, PrototypeChassisSize.Medium);

        int price = ProductionBudget.Price(world, new ProductionRequest(Guid.NewGuid(), ProductionRequestKind.Produce,
            chassis, 2, Design: design));

        Assert.Equal(2 * design.TotalCost, price);
    }

    /// <summary>The production manager saves a design first and starts it a decision later, up to the finished unit.</summary>
    [Fact]
    public void ProductionManagerSavesAndBuildsADesign()
    {
        const GameSpriteFaction Faction = GameSpriteFaction.Remnants;
        HeadlessMatch match = CreateWithLevels(Faction, MediumChassisLevel, PrototypeWeaponsLevel, resources: 20000);
        var design = new PrototypeConfiguration(PrototypeChassisSize.Medium, PrototypeModuleCatalog.GetWeaponIndex(5, Faction));
        int chassis = PrototypeChassisResolver.GetDefinitionId(Faction, PrototypeChassisSize.Medium);
        var client = new AcceptanceCounter();

        Production(match).Submit(
            new ProductionRequest(Guid.NewGuid(), ProductionRequestKind.Produce, chassis, 1, BudgetClass.Emergency, Design: design),
            client);
        MobileEntity? built = null;
        while (built is null)
        {
            Assert.True(match.CurrentTick < 6000, "The design was not built.");
            AdvanceDecision(match);
            built = match.State.Map.Entities.OfType<MobileEntity>().FirstOrDefault(unit =>
                unit.OwnerId == ArgonPlayerId && unit.DefinitionId == chassis);
        }

        Assert.Equal(1, client.Accepted);
        Assert.Equal(design.ToConfigurationWord(), built.PrototypeConfigurationWord);
        Assert.True(CombatLoadoutResolver.TryResolve(built, out CombatDefinition? combat));
        Assert.True(CombatPower.CanDamageAir(combat));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Counts the accepted commands of the requests it submitted.</summary>
    private sealed class AcceptanceCounter : IProductionOrderClient
    {
        /// <summary>Gets the number of accepted commands.</summary>
        internal int Accepted { get; private set; }

        /// <inheritdoc/>
        public void OnCommandResult(Guid requestId, AiCommandResult result)
        {
            Accepted += result.Accepted ? 1 : 0;
        }
    }

    /// <summary>Creates a match whose factory and weapons building stand at the given levels.</summary>
    /// <param name="faction">Argon's faction.</param>
    /// <param name="factoryLevel">The level of the vehicle factory.</param>
    /// <param name="weaponsLevel">The level of the weapons building.</param>
    /// <param name="resources">The resources every player starts with.</param>
    /// <returns>The prepared match.</returns>
    private static HeadlessMatch CreateWithLevels(GameSpriteFaction faction, int factoryLevel, int weaponsLevel,
        int resources = HeadlessMatchSetup.DefaultResources)
    {
        HeadlessMatch match = Create(HeadlessStartingForce.ProducersWithoutHeadquarters, argonFaction: faction,
            resources: resources);
        CampBuildingSet camp = CampBuildingSet.Resolve(faction);
        Building factory = match.State.Map.Entities.OfType<Building>().First(building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == camp.VehicleFactoryDefinitionId);
        factory.RestoreUpgradeLevel(factoryLevel);

        int weaponsDefinitionId = ProductionDefinitionCatalog.All.Single(product => product.Faction == faction &&
            UpgradeEffectResolver.IsFactionWideWeaponsBuilding(product.DefinitionId)).DefinitionId;
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(weaponsDefinitionId);
        var weapons = new Building(AiGeometry.GetPosition(new Point(50, 50)), definition.MaximumHitPoints,
            ArgonPlayerId, definition.Id, definition.SpriteId)
        {
            State = StructureState.Operational,
        };
        weapons.RestoreUpgradeLevel(weaponsLevel);
        match.State.Map.AddEntity(weapons);
        return match;
    }

    /// <summary>Gets an armed aircraft of another faction.</summary>
    /// <param name="faction">Argon's faction.</param>
    /// <returns>The aircraft product.</returns>
    private static ProductionDefinition ArmedAircraft(GameSpriteFaction faction) =>
        ProductionDefinitionCatalog.All.First(product => product.Faction != faction &&
            product.Kind == ProductionProductKind.Aircraft &&
            CombatDefinitionCatalog.TryGet(product.DefinitionId, out CombatDefinition? combat) && combat.IsArmed);

    /// <summary>Gets a small force of aircraft as the expected enemies.</summary>
    /// <param name="faction">Argon's faction.</param>
    /// <returns>The enemy kinds.</returns>
    private static EnemyKind[] AircraftEnemies(GameSpriteFaction faction) =>
        [new EnemyKind(CombatDefinitionCatalog.Get(ArmedAircraft(faction).DefinitionId), true, 3)];
}
