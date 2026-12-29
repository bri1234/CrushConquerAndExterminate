using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Managers.Strategy;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Checks strict NN4 activation and independent per-player state through the normal factory.</summary>
public sealed class CompositionBundleTests
{
    /// <summary>Composition requires the combat model and its own exact checkpoint checksum.</summary>
    [Fact]
    public void CompositionRequiresCombatAndMatchingHash()
    {
        using var files = new ModelBundleFixture();
        new NeuralCompositionModel(1, new double[NeuralCompositionModel.FeatureCount + 2], 42)
            .Save(Path.Combine(files.DirectoryPath, "composition.json"));
        files.Manifest["CompositionModel"] = "composition.json";
        files.Manifest["CompositionSha256"] = files.Hash("composition.json");
        files.WriteManifest();
        Assert.Throws<InvalidDataException>(() => NeonModelBundle.Load(files.ManifestPath));
        new NeuralCombatModel(1, new double[NeuralCombatModel.FeatureCount + 2], 42)
            .Save(Path.Combine(files.DirectoryPath, "combat.json"));
        files.Manifest["CombatModel"] = "combat.json";
        files.Manifest["CombatSha256"] = files.Hash("combat.json");
        files.WriteManifest();
        Assert.NotNull(NeonModelBundle.Load(files.ManifestPath).CompositionModel);
        File.AppendAllText(Path.Combine(files.DirectoryPath, "composition.json"), " ");
        Assert.Throws<InvalidDataException>(() => NeonModelBundle.Load(files.ManifestPath));
    }

    /// <summary>The accepted NN4 bundle enables neural composition without an offline teacher or production cheats.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void AcceptedBundleUsesIndependentNeuralControllers(GameSpriteFaction faction)
    {
        var bundle = NeonModelBundle.Load(Path.Combine(AppContext.BaseDirectory, "NN2", "bundle-nn4.json"));
        IPlayerAiFactory factory = new NeonPlayerAiFactory(bundle);
        var setup = new AiPlayerSetup(1, faction, MultiplayerAiSkill.Normal, new StartPosition { PosX = 320, PosY = 320 }, 42);
        var first = (NeonPlayerAi)factory.Create(setup, null);
        var second = (NeonPlayerAi)factory.Create(setup, null);
        var a = first.Commander.Managers.OfType<StrategyManager>().Single().Composition!;
        var b = second.Commander.Managers.OfType<StrategyManager>().Single().Composition!;
        Assert.NotNull(a);
        Assert.NotSame(a, b);
        Assert.Null(a.TrainingPolicy);
        Assert.Null(b.TrainingPolicy);
        Assert.Equal(100, factory.GetSkillSettings(GameCoreLib.Multiplayer.Lobby.MultiplayerAiSkill.Normal).CostPercent);
        Assert.Equal(100, factory.GetSkillSettings(GameCoreLib.Multiplayer.Lobby.MultiplayerAiSkill.Normal).TimePercent);
    }
}
