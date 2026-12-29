/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Verifies that Neon's economic definitions hold what the game really charges at its skill level.</summary>
public sealed class ProductionFactorTests
{
    /// <summary>A cost factor that differs from every configured skill level, so that a change of them does not matter.</summary>
    private const int CostPercent = 70;

    /// <summary>A time factor that differs from the cost factor, so that a mixed-up factor shows.</summary>
    private const int TimePercent = 55;

    /// <summary>Products and upgrades carry the prices and rates the game gives a player with these factors.</summary>
    /// <param name="faction">The player's faction.</param>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void DefinitionsHoldTheRealPricesAndRates(GameSpriteFaction faction)
    {
        var player = new PlayerProductionState(NeonTestMatch.PlayerId, faction, 1000,
            productionCostPercent: CostPercent, productionTimePercent: TimePercent);
        EconomyDefinitions definitions = GameEconomyDefinitions.Capture(
            new AiWorldView(NeonTestMatch.Create(faction).State, player, new AiDecisionScope()));

        foreach (ProductionDefinition product in ProductionDefinitionCatalog.All.Where(product =>
            product.Faction == faction && product.Kind != ProductionProductKind.Prototype))
        {
            int cost = player.GetProductionCost(product.Cost);
            int seconds = player.GetProductionTimeSeconds(product.ProductionTimeSeconds);
            EconomyProduct described = definitions.Products[product.DefinitionId];
            Assert.Equal(cost, described.Cost);
            Assert.Equal(ProductionTiming.BaseRate(cost, seconds), described.BaseRate);
            Assert.Equal(seconds * GameRules.TicksPerSecond, described.DurationTicks);
        }

        for (int level = 0; level <= UpgradeEffectResolver.MaximumUpgradeLevel; level++)
        {
            int cost = player.GetProductionCost(UpgradeEffectResolver.GetUpgradeCost(level));
            int seconds = player.GetProductionTimeSeconds(UpgradeEffectResolver.GetUpgradeTimeSeconds(level));
            Assert.Equal(cost, definitions.Upgrades[level].Cost);
            Assert.Equal(ProductionTiming.BaseRate(cost, seconds), definitions.Upgrades[level].BaseRate);
        }
    }

    /// <summary>At normal production a player's definitions equal the catalog, on which the models were trained.</summary>
    [Fact]
    public void NormalProductionKeepsTheCatalogDefinitions()
    {
        const GameSpriteFaction Faction = GameSpriteFaction.Ashborn;
        var player = new PlayerProductionState(NeonTestMatch.PlayerId, Faction, 1000);
        EconomyDefinitions definitions = GameEconomyDefinitions.Capture(
            new AiWorldView(NeonTestMatch.Create(Faction).State, player, new AiDecisionScope()));

        Assert.Equal(GameEconomyDefinitions.Capture(Faction).Identity, definitions.Identity);
    }

    /// <summary>What Neon's definitions say a product costs is what the first order of a real match at Extreme costs.</summary>
    [Fact]
    public void OrdersOfARealMatchCostWhatTheDefinitionsSay()
    {
        const int PlayerId = NeonTestMatch.PlayerId;
        const GameSpriteFaction Faction = GameSpriteFaction.Remnants;
        HeadlessMatch match = CreateMatch(Faction, MultiplayerAiSkill.Extreme);
        PlayerProductionState player = match.State.Production.Players[PlayerId];
        Assert.NotEqual(100, player.ProductionCostPercent);
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => View(match, player).OwnOrders.Any(order =>
            order.Kind == ProductionOrderKind.Product), 6000), "Neon started no production.");

        AiWorldView world = View(match, player);
        EconomyDefinitions definitions = GameEconomyDefinitions.Capture(world);
        foreach (AiProductionOrderObservation order in world.OwnOrders.Where(order => order.Kind == ProductionOrderKind.Product))
        {
            Assert.Equal(definitions.Products[order.DefinitionId].Cost, order.TotalCost);
        }

        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Creates a small match of the embedded Neon against a passive opponent.</summary>
    /// <param name="faction">Neon's faction.</param>
    /// <param name="skill">Neon's skill level.</param>
    /// <returns>The prepared match.</returns>
    private static HeadlessMatch CreateMatch(GameSpriteFaction faction, MultiplayerAiSkill skill)
    {
        var level = new GameLevel(new GameMap(128, 128));
        foreach (int home in new[] { 20, 100 })
        {
            level.AddStartPosition(new StartPosition { PosX = home * MapTile.WidthInPixels, PosY = home * MapTile.HeightInPixels });
            level.Map.AddEntity(new OilPatch(FixedVector2.FromPixels((home + 12) * MapTile.WidthInPixels,
                (home + 6) * MapTile.HeightInPixels), 0, 16, new Guid(home, 0, 0, new byte[8])));
        }

        return HeadlessMatch.Create(new HeadlessMatchSetup(level,
        [
            new HeadlessPlayerSetup(NeonTestMatch.PlayerId, faction, 1, skill, new PlayerAiSelection("neon")),
            new HeadlessPlayerSetup(2, faction, 2),
        ])
        {
            Resources = 26000,
            RandomSeed = 21080101,
            StartingForce = HeadlessStartingForce.Standard,
            StartPositionIndices = new Dictionary<int, int> { [NeonTestMatch.PlayerId] = 0, [2] = 1 },
        });
    }

    /// <summary>Creates a view of one player for the current state of a match.</summary>
    /// <param name="match">The match.</param>
    /// <param name="player">The player.</param>
    /// <returns>The world view.</returns>
    private static AiWorldView View(HeadlessMatch match, PlayerProductionState player) =>
        new(match.State, player, new AiDecisionScope());
}
