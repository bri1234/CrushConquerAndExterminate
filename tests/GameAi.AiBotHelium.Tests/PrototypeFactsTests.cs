/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameAi.AiBotHelium.Orders;
using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies faction unlocks, load capacity, and own modular anti-air counters.</summary>
public sealed class PrototypeFactsTests
{
    /// <summary>Collects only unlocked, load-compatible chassis and weapons of the player's faction.</summary>
    /// <param name="faction">The producing faction.</param>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void CandidatesObeyFactionResearchAndLoadCapacity(GameSpriteFaction faction)
    {
        var (state, _) = PrototypeTestScenario.Create(faction, factoryLevel: 4, weaponsLevel: 5);
        ProductionFacts facts = PrototypeTestScenario.Collect(state);

        Assert.NotEmpty(facts.PrototypeCandidates);
        Assert.Contains(HeliumRoles.Resolve(faction).AntiAirPrototypeConfiguration, facts.PrototypeCandidates);
        Assert.DoesNotContain(facts.PrototypeCandidates, design => design.ChassisSize == PrototypeChassisSize.Small &&
            PrototypeModuleCatalog.GetWeaponGroup(design.WeaponIndex) == 5);
        Assert.All(facts.PrototypeCandidates, design =>
        {
            Assert.True(design.IsWithinLoadCapacity);
            Assert.Equal(PrototypeSupportModules.None, design.SupportModules);
            Assert.Equal(PrototypeModuleCatalog.GetFactionColumn(faction), design.WeaponIndex % 3);
        });
        if (faction != GameSpriteFaction.Remnants)
        {
            Assert.DoesNotContain(facts.PrototypeCandidates,
                design => PrototypeModuleCatalog.GetWeaponGroup(design.WeaponIndex) is 9 or 10);
        }
    }

    /// <summary>Needs both chassis and weapons research and excludes an anti-air module that the small chassis cannot carry.</summary>
    /// <param name="factoryLevel">The factory upgrade level.</param>
    /// <param name="weaponsLevel">The weapons research level.</param>
    /// <param name="hasCandidates">Whether any prototype designs are expected.</param>
    /// <param name="hasAntiAir">Whether the medium anti-air design is expected.</param>
    [Theory]
    [InlineData(0, 5, false, false)]
    [InlineData(5, 0, false, false)]
    [InlineData(1, 3, true, false)]
    [InlineData(3, 2, true, false)]
    [InlineData(3, 3, true, true)]
    public void ChassisAndWeaponResearchMustBothBeAvailable(int factoryLevel, int weaponsLevel,
        bool hasCandidates, bool hasAntiAir)
    {
        var (state, _) = PrototypeTestScenario.Create(factoryLevel: factoryLevel, weaponsLevel: weaponsLevel);
        ProductionFacts facts = PrototypeTestScenario.Collect(state);
        Assert.Equal(hasCandidates, facts.PrototypeCandidates.Count > 0);
        Assert.Equal(hasAntiAir, facts.PrototypeCandidates.Contains(
            HeliumRoles.Resolve(GameSpriteFaction.Remnants).AntiAirPrototypeConfiguration));
    }

    /// <summary>Counts anti-air modules on every chassis size while excluding ordinary ground weapons.</summary>
    [Fact]
    public void OwnAntiAirCounterReadsTheMountedModule()
    {
        var (state, _) = PrototypeTestScenario.Create();
        AddPrototype(state, PrototypeChassisSize.Medium, 15, 30);
        AddPrototype(state, PrototypeChassisSize.Large, 15, 35);
        AddPrototype(state, PrototypeChassisSize.Small, 18, 40);
        ProductionFacts facts = PrototypeTestScenario.Collect(state);

        Assert.Equal(3, facts.OwnVehicleCount);
        Assert.Equal(2, facts.OwnAntiAirVehicleCount);
    }

    /// <summary>
    /// Includes neutral modular designs in the vehicle quota and advances rotation once when they appear.
    /// </summary>
    [Fact]
    public void NeutralModularVehiclesCountAndRotateProduction()
    {
        var (state, _) = PrototypeTestScenario.Create();
        AddPrototype(state, PrototypeChassisSize.Small, 9, 30);
        Situation situation = PrototypeTestScenario.CreateSituation(state);
        Assert.False(DefinitionTraits.IsArmed(Assert.Single(situation.OwnUnits)));

        ProductionFacts facts = PrototypeTestScenario.Collect(state);
        Assert.Equal(1, facts.OwnVehicleCount);
        Assert.Equal(0, facts.OwnAntiAirVehicleCount);

        var choice = new UnitChoice();
        choice.CountNewUnits(situation);
        Assert.Equal(1, choice.Rotation);
        choice.CountNewUnits(PrototypeTestScenario.CreateSituation(state));
        Assert.Equal(1, choice.Rotation);

        AddPrototype(state, PrototypeChassisSize.Small, 18, 35);
        choice.CountNewUnits(PrototypeTestScenario.CreateSituation(state));
        Assert.Equal(2, choice.Rotation);
    }

    /// <summary>Adds a prototype with a stable identifier and its actual mounted module.</summary>
    /// <param name="state">The authoritative state.</param>
    /// <param name="size">The chassis size.</param>
    /// <param name="weapon">The mounted weapon index.</param>
    /// <param name="column">The spawn column making the identifier unique.</param>
    private static void AddPrototype(LockstepGameState state, PrototypeChassisSize size, int weapon, int column)
    {
        int definitionId = PrototypeChassisResolver.GetDefinitionId(GameSpriteFaction.Remnants, size);
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        var vehicle = new Vehicle(GameCoreLib.Numerics.FixedVector2.FromPixels(column * 32, 30 * 32),
            definition.MaximumHitPoints, 1, definitionId, definition.SpriteId);
        vehicle.RestorePersistentState(new Guid(column, 0, 0, "PROTOTST"u8.ToArray()));
        vehicle.RestoreProductionState(0, new PrototypeConfiguration(size, weapon).ToConfigurationWord());
        state.Map.AddEntity(vehicle);
    }
}
