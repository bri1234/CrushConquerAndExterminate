/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameAi.AiBotHelium.Orders;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies modular order execution, design reuse, budgets, and progressive payment.</summary>
public sealed class PrototypeProductionTests
{
    /// <summary>Saves a missing design, starts it in the next decision, and produces the configured vehicle for every faction.</summary>
    /// <param name="faction">The producing faction.</param>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void MissingDesignIsSavedThenProduced(GameSpriteFaction faction)
    {
        var (state, factory) = PrototypeTestScenario.Create(faction);
        PrototypeConfiguration design = HeliumRoles.Resolve(faction).AntiAirPrototypeConfiguration;
        int definitionId = PrototypeChassisResolver.GetDefinitionId(design, faction);
        var order = new HeliumOrder(2, HeliumOrderKind.Unit, definitionId, PrototypeConfiguration: design);
        var sequences = new AiCommandSequenceSource();
        var (saveIssuer, saveCommands) = PrototypeTestScenario.Issuer(state, sequences, budget: 1);
        var busy = new HashSet<Guid>();

        Assert.False(PrototypeOrderProcessor.TryStart(order, PrototypeTestScenario.World(state), saveIssuer, busy));
        Assert.Contains(factory.Id, busy);
        Assert.Equal(GameCommandKind.SavePrototypeDesign, Assert.Single(saveCommands).Kind);
        Assert.Empty(state.Production.Orders);
        Assert.Equal(0, saveIssuer.RemainingBudget);
        state.ApplyTick(1, saveCommands);

        var (startIssuer, startCommands) = PrototypeTestScenario.Issuer(state, sequences, budget: 1);
        Assert.True(PrototypeOrderProcessor.TryStart(order, PrototypeTestScenario.World(state), startIssuer, []));
        Assert.Equal(GameCommandKind.StartPrototypeProduct, Assert.Single(startCommands).Kind);
        state.ApplyTick(2, startCommands);

        ProductionOrder production = Assert.Single(state.Production.Orders);
        Assert.Equal(design.ToConfigurationWord(), production.PrototypeConfigurationWord);
        Assert.Equal(design.TotalCost, production.TotalCost);
        Assert.Equal(ProductionTiming.BaseRate(design.TotalCost, design.TotalProductionTimeSeconds), production.BaseTickRate);
        for (int tick = 0; tick < 4000 && state.Production.Orders.Count > 0; tick++)
        {
            state.Production.AdvanceTick();
        }

        Assert.Empty(state.Production.Orders);
        MobileEntity vehicle = Assert.Single(state.Map.Entities.OfType<MobileEntity>());
        Assert.Equal(definitionId, vehicle.DefinitionId);
        Assert.Equal(design.ToConfigurationWord(), vehicle.PrototypeConfigurationWord);
        Assert.True(DefinitionTraits.IsArmed(PrototypeTestScenario.World(state).OwnUnitObservations.Single()));
    }

    /// <summary>Reuses matching saved configurations on idle factories, preserving every existing design slot.</summary>
    [Fact]
    public void ExistingDesignIsReusedWithoutSavingAgain()
    {
        var (state, factory) = PrototypeTestScenario.Create();
        PrototypeConfiguration design = HeliumRoles.Resolve(GameSpriteFaction.Remnants).AntiAirPrototypeConfiguration;
        state.Production.SavePrototypeDesign(1, factory.Id, 4, design);
        var (issuer, commands) = PrototypeTestScenario.Issuer(state, new AiCommandSequenceSource());

        Assert.True(PrototypeOrderProcessor.TryStart(new HeliumOrder(2, HeliumOrderKind.Unit, 136,
            PrototypeConfiguration: design), PrototypeTestScenario.World(state), issuer, []));
        GameCommand command = Assert.Single(commands);
        Assert.Equal(GameCommandKind.StartPrototypeProduct, command.Kind);
        Assert.Equal(4, command.PrototypeDesignSlot);
    }

    /// <summary>Does not replace a design in a factory whose current product is still being produced.</summary>
    [Fact]
    public void RunningProductionKeepsItsDesign()
    {
        var (state, factory) = PrototypeTestScenario.Create();
        var plasma = new PrototypeConfiguration(PrototypeChassisSize.Small, 18);
        state.Production.SavePrototypeDesign(1, factory.Id, 0, plasma);
        ProductionOrder running = state.Production.StartPrototypeProduct(Guid.NewGuid(), 1, factory.Id, 0);
        var orders = new OrderList();
        orders.AddUnit(2, 136, HeliumRoles.Resolve(GameSpriteFaction.Remnants).AntiAirPrototypeConfiguration);
        var (issuer, commands) = PrototypeTestScenario.Issuer(state, new AiCommandSequenceSource());

        PrototypeTestScenario.Processor(state).Process(orders, PrototypeTestScenario.World(state), issuer, 2, new HomeDefense());

        Assert.Empty(commands);
        Assert.Equal(running, Assert.Single(state.Production.Orders));
        Assert.Equal(plasma, Assert.Single(state.Production.PrototypeDesigns.GetDesigns(factory.Id)).Configuration);
    }

    /// <summary>Starts a complete modular design with one resource and pays its full configurator price progressively.</summary>
    [Fact]
    public void ProductionDoesNotWaitForResourcesForTheCompleteDesign()
    {
        var (state, factory) = PrototypeTestScenario.Create(resources: 1);
        PrototypeConfiguration design = HeliumRoles.Resolve(GameSpriteFaction.Remnants).AntiAirPrototypeConfiguration;
        state.Production.SavePrototypeDesign(1, factory.Id, 0, design);
        var orders = new OrderList();
        orders.AddUnit(2, 136, design);
        var (issuer, commands) = PrototypeTestScenario.Issuer(state, new AiCommandSequenceSource());

        PrototypeTestScenario.Processor(state).Process(orders, PrototypeTestScenario.World(state), issuer, 1, new HomeDefense());

        Assert.Equal(GameCommandKind.StartPrototypeProduct, Assert.Single(commands).Kind);
        state.ApplyTick(1, commands);
        ProductionOrder production = Assert.Single(state.Production.Orders);
        Assert.Equal(design.TotalCost, production.TotalCost);
        Assert.Equal(design.ToConfigurationWord(), production.PrototypeConfigurationWord);
        Assert.True(production.RemainingCost > state.Production.Players[1].Resources);
    }

    /// <summary>Saves and produces designs in two free factories without reserving the combined price.</summary>
    [Fact]
    public void ParallelDesignsDoNotReserveTheirProductionCost()
    {
        var (state, _) = PrototypeTestScenario.Create(resources: 1);
        PrototypeTestScenario.AddBuilding(state, 78, 1, 36, 12, upgradeLevel: 3);
        PrototypeConfiguration design = HeliumRoles.Resolve(GameSpriteFaction.Remnants).AntiAirPrototypeConfiguration;
        var orders = new OrderList();
        orders.AddUnit(2, 136, design);
        orders.AddUnit(1, 136, design);
        var sequences = new AiCommandSequenceSource();
        var (saveIssuer, saveCommands) = PrototypeTestScenario.Issuer(state, sequences);
        OrderProcessor processor = PrototypeTestScenario.Processor(state);

        processor.Process(orders, PrototypeTestScenario.World(state), saveIssuer, 1, new HomeDefense());
        Assert.Equal(2, saveCommands.Count);
        Assert.All(saveCommands, command => Assert.Equal(GameCommandKind.SavePrototypeDesign, command.Kind));
        state.ApplyTick(1, saveCommands);

        var (startIssuer, startCommands) = PrototypeTestScenario.Issuer(state, sequences);
        processor.Process(orders, PrototypeTestScenario.World(state), startIssuer, 1, new HomeDefense());
        Assert.Equal(2, startCommands.Count);
        Assert.All(startCommands, command => Assert.Equal(GameCommandKind.StartPrototypeProduct, command.Kind));
        state.ApplyTick(2, startCommands);
        Assert.Equal(2, state.Production.Orders.Count);
        Assert.All(state.Production.Orders, order => Assert.Equal(design.TotalCost, order.TotalCost));
    }

    /// <summary>Replaces a cached slot deterministically when all slots are full and the factory is idle.</summary>
    [Fact]
    public void FullDesignStoreCanAcceptANewCandidate()
    {
        var (state, factory) = PrototypeTestScenario.Create();
        var plasma = new PrototypeConfiguration(PrototypeChassisSize.Small, 18);
        for (int slot = 0; slot < PrototypeDesignStore.SlotCount; slot++)
        {
            state.Production.SavePrototypeDesign(1, factory.Id, slot, plasma);
        }

        PrototypeConfiguration design = HeliumRoles.Resolve(GameSpriteFaction.Remnants).AntiAirPrototypeConfiguration;
        var (issuer, commands) = PrototypeTestScenario.Issuer(state, new AiCommandSequenceSource());
        Assert.False(PrototypeOrderProcessor.TryStart(new HeliumOrder(2, HeliumOrderKind.Unit, 136,
            PrototypeConfiguration: design), PrototypeTestScenario.World(state), issuer, []));

        GameCommand command = Assert.Single(commands);
        Assert.Equal(GameCommandKind.SavePrototypeDesign, command.Kind);
        Assert.Equal(0, command.PrototypeDesignSlot);
        state.ApplyTick(1, commands);
        Assert.Equal(design, state.Production.PrototypeDesigns.GetDesigns(factory.Id)[0].Configuration);
    }

    /// <summary>Never submits a design whose weapon research is unavailable.</summary>
    [Fact]
    public void LockedWeaponsDoNotConsumeACommand()
    {
        var (state, _) = PrototypeTestScenario.Create(weaponsLevel: 2);
        PrototypeConfiguration design = HeliumRoles.Resolve(GameSpriteFaction.Remnants).AntiAirPrototypeConfiguration;
        var (issuer, commands) = PrototypeTestScenario.Issuer(state, new AiCommandSequenceSource());

        Assert.False(PrototypeOrderProcessor.TryStart(new HeliumOrder(2, HeliumOrderKind.Unit, 136,
            PrototypeConfiguration: design), PrototypeTestScenario.World(state), issuer, []));
        Assert.Empty(commands);
        Assert.Equal(8, issuer.RemainingBudget);
    }

    /// <summary>Runs complete Helium decisions against an enemy air fleet and observes the produced anti-air vehicle.</summary>
    /// <param name="faction">The faction controlled by Helium.</param>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void HeliumProducesModularAntiAirAgainstEnemyAircraft(GameSpriteFaction faction)
    {
        HeadlessMatch match = HeliumTestMatch.Create(heliumFaction: faction,
            startingForce: HeadlessStartingForce.DeployedBase);
        HeliumBrain brain = HeliumTestMatch.Player(match).Brain;
        match.State.Production.Players[1].AddResources(45_000, isIncome: false);
        PrototypeTestScenario.AddBuilding(match.State, brain.Roles!.Camp.VehicleFactoryDefinitionId, 1, 5, 20, 3);
        PrototypeTestScenario.AddBuilding(match.State, brain.Roles.Camp.WeaponsBuildingDefinitionId, 1, 5, 30, 3);
        for (int index = 0; index < 4; index++)
        {
            HeliumTestMatch.AddAircraft(match, 2, 126, 90 + index * 2, 90);
        }

        PrototypeConfiguration antiAir = brain.Roles.AntiAirPrototypeConfiguration;
        int definitionId = PrototypeChassisResolver.GetDefinitionId(antiAir, faction);
        for (int decision = 0; decision < 240 && !match.State.Map.Entities.OfType<MobileEntity>().Any(unit =>
            unit.OwnerId == 1 && unit.DefinitionId == definitionId &&
            unit.PrototypeConfigurationWord == antiAir.ToConfigurationWord()); decision++)
        {
            HeliumTestMatch.AdvanceDecision(match);
        }

        Assert.Contains(match.State.Map.Entities.OfType<MobileEntity>(), unit => unit.OwnerId == 1 &&
            unit.DefinitionId == definitionId && unit.PrototypeConfigurationWord == antiAir.ToConfigurationWord());
        Assert.Empty(match.CreateResult().AiFailures);
    }
}
