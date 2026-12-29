/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Checks deployment weights and inference independently of simulation implementation changes.</summary>
public sealed class EconomyModelTests
{
    /// <summary>Packaging preserves the dynamic-demand repair checkpoint weights, schema and seed.</summary>
    [Fact]
    public void EmbeddedModelMatchesTheAcceptedCheckpoint()
    {
        using Stream stream = typeof(NeonPlayerAi).Assembly.GetManifestResourceStream("Neon.EconomyModel")!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        Assert.Equal("92891368A7886BD2B6743EEB617B811ED3890EE70554E348DBD9CE35280779E9",
            NeonModelBundle.ComputeHash(bytes.ToArray()));

        NeuralEconomyModel deployed = LoadEmbedded();

        Assert.Equal(4544, deployed.ParameterCount);
        Assert.Equal(69, deployed.FeatureCount);
        Assert.Equal(2718, deployed.Seed);
        Assert.Equal("economy-features-4", deployed.EncoderSchema);
        Assert.False(deployed.IsLegacy);
        Assert.Equal(64, deployed.HiddenUnits);
    }

    /// <summary>A deployed model can make decisions after prices and the declared rules identity change.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void DeployedModelAcceptsChangedPricesAndRules(GameSpriteFaction faction)
    {
        NeuralEconomyModel model = LoadEmbedded();
        EconomyDefinitions definitions = GameEconomyDefinitions.Capture(faction);

        EconomyProduct first = definitions.Products.Values.First();
        var changedPrices = CopyCatalog(definitions, definitions.Products.Values.Select(product =>
            product.Id == first.Id ? product with { Cost = product.Cost + 1 } : product), definitions.Identity);
        var changedRules = CopyCatalog(changedPrices, changedPrices.Products.Values, definitions.Identity + "-changed-rules");
        var scenario = new EconomyScenario
        {
            InitialResources = 26000, MaximumTicks = 1000,
            Buildings = [new(changedRules.Roles[GameAi.BuildOrder.BuildOrderRoles.Headquarters])],
        };
        var demand = new EconomyDemand([new EconomyUnitGoal(Guid.NewGuid(),
            changedRules.Roles[GameAi.BuildOrder.BuildOrderRoles.InfantryType1], 1)]);
        var episode = new EconomyLearningEpisode("changed-rules", changedRules, scenario, demand, new(0, []));
        var result = EconomyPolicyEvaluator.Evaluate(episode, new NeuralEconomyPolicy(model));
        Assert.Equal(0, result.Rejections);
    }

    /// <summary>Copies a catalog while deliberately changing one compatibility-sensitive field.</summary>
    private static EconomyDefinitions CopyCatalog(EconomyDefinitions original, IEnumerable<EconomyProduct> products,
        string identity) => new(products, original.Upgrades, original.TicksPerSecond, original.StepsPerSecond,
        original.ResourceScale, original.TankCapacity, original.MaximumQueueCount, identity, original.Rules, original.Roles);

    /// <summary>Loads the bot's actual embedded resource without relying on filesystem paths.</summary>
    private static NeuralEconomyModel LoadEmbedded()
    {
        using Stream stream = typeof(NeonPlayerAi).Assembly.GetManifestResourceStream("Neon.EconomyModel")!;
        return NeuralEconomyModel.Load(stream);
    }
}
