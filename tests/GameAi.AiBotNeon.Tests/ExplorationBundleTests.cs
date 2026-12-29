using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Exploration;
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
public sealed class ExplorationBundleTests
{
    /// <summary>The bundle activates independent spatial state and one shared knowledge object per player.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void BundleEnablesOrdinaryNeuralSpatialControl(GameSpriteFaction faction)
    {
        var bundle = NeonModelBundle.Load(Path.Combine(AppContext.BaseDirectory, "NN2", "bundle-nn5.json"));
        IPlayerAiFactory factory = new NeonPlayerAiFactory(bundle);
        var setup = new AiPlayerSetup(1, faction, MultiplayerAiSkill.Normal, new StartPosition { PosX = 640, PosY = 640 }, 5252);
        var first = (NeonPlayerAi)factory.Create(setup, null);
        var second = (NeonPlayerAi)factory.Create(setup, null);
        var a = first.Commander.Managers.OfType<ExplorationManager>().Single();
        var b = second.Commander.Managers.OfType<ExplorationManager>().Single();
        Assert.NotSame(a, b);
        Assert.NotSame(a.Knowledge, b.Knowledge);
        Assert.Null(a.TrainingPolicy);
        Assert.True(first.Commander.Managers.OfType<EconomyManager>().Single().UseSpatialSourcePermissions);
        Assert.Contains(first.Commander.Managers, manager => manager is CombatManager);
        Assert.Equal(100, factory.GetSkillSettings(GameCoreLib.Multiplayer.Lobby.MultiplayerAiSkill.Normal).CostPercent);
        Assert.Equal(100, factory.GetSkillSettings(GameCoreLib.Multiplayer.Lobby.MultiplayerAiSkill.Normal).TimePercent);
    }

    /// <summary>Incomplete prerequisite bundles and modified spatial checkpoint bytes are rejected.</summary>
    [Fact]
    public void BundleRequiresNn4AndExactSpatialHash()
    {
        string source = Path.Combine(AppContext.BaseDirectory, "NN2");
        string directory = Path.Combine(Path.GetTempPath(), "neon-nn5-bundle-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            foreach (string name in new[] { "economy.json", "strategy.json", "combat.json", "composition.json", "exploration.json", "bundle-nn5.json" })
                File.Copy(Path.Combine(source, name), Path.Combine(directory, name));
            string path = Path.Combine(directory, "bundle-nn5.json");
            var manifest = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            manifest.Remove("CompositionModel");
            manifest.Remove("CompositionSha256");
            File.WriteAllText(path, manifest.ToJsonString());
            Assert.Throws<InvalidDataException>(() => NeonModelBundle.Load(path));
            File.Copy(Path.Combine(source, "bundle-nn5.json"), path, true);
            File.AppendAllText(Path.Combine(directory, "exploration.json"), " ");
            Assert.Throws<InvalidDataException>(() => NeonModelBundle.Load(path));
        }
        finally { Directory.Delete(directory, true); }
    }
}
