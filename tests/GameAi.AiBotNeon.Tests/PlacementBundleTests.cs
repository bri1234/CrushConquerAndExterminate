using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Placement;
using GameAi.AiBotNeon.Managers.Economy;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Checks explicit spatial activation, source integration and independent shared-knowledge ownership.</summary>
public sealed class PlacementBundleTests
{
    /// <summary>The bundle activates independent spatial state and one shared knowledge object per player.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void BundleEnablesOrdinaryNeuralSpatialControl(GameSpriteFaction faction)
    {
        var bundle = NeonModelBundle.Load(Path.Combine(AppContext.BaseDirectory, "NN2", "bundle-nn6.json"));
        IPlayerAiFactory factory = new NeonPlayerAiFactory(bundle);
        var setup = new AiPlayerSetup(1, faction, MultiplayerAiSkill.Normal, new StartPosition { PosX = 640, PosY = 640 }, 5252);
        var first = (NeonPlayerAi)factory.Create(setup, null);
        var second = (NeonPlayerAi)factory.Create(setup, null);
        var a = first.Commander.Managers.OfType<GameAi.AiBotNeon.Managers.Opening.OpeningManager>().Single().Placement!;
        var b = second.Commander.Managers.OfType<GameAi.AiBotNeon.Managers.Opening.OpeningManager>().Single().Placement!;
        Assert.NotSame(a, b);
        Assert.Null(a.TrainingPolicy);
        Assert.Equal(100, factory.GetSkillSettings(GameCoreLib.Multiplayer.Lobby.MultiplayerAiSkill.Normal).CostPercent);
        Assert.Equal(100, factory.GetSkillSettings(GameCoreLib.Multiplayer.Lobby.MultiplayerAiSkill.Normal).TimePercent);
    }

    /// <summary>Incomplete prerequisite bundles and modified spatial checkpoint bytes are rejected.</summary>
    [Fact]
    public void BundleRequiresNn5AndExactSpatialHash()
    {
        string source = Path.Combine(AppContext.BaseDirectory, "NN2");
        string directory = Path.Combine(Path.GetTempPath(), "neon-nn5-bundle-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            foreach (string name in new[] { "economy.json", "strategy.json", "combat.json", "composition.json", "exploration.json", "placement.json", "bundle-nn6.json" })
                File.Copy(Path.Combine(source, name), Path.Combine(directory, name));
            string path = Path.Combine(directory, "bundle-nn6.json");
            var manifest = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            manifest.Remove("ExplorationModel");
            manifest.Remove("ExplorationSha256");
            File.WriteAllText(path, manifest.ToJsonString());
            Assert.Throws<InvalidDataException>(() => NeonModelBundle.Load(path));
            File.Copy(Path.Combine(source, "bundle-nn6.json"), path, true);
            File.AppendAllText(Path.Combine(directory, "placement.json"), " ");
            Assert.Throws<InvalidDataException>(() => NeonModelBundle.Load(path));
        }
        finally { Directory.Delete(directory, true); }
    }
}
