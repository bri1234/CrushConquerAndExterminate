/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameAi.AiBotNeon.Managers.Economy;
using GameAi.AiBotNeon.Managers.Strategy;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel;
using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Verifies explicit model selection, immutable checkpoint identity and normal match integration.</summary>
public sealed class NeonModelBundleTests
{
    /// <summary>LF, CRLF and mixed line endings retain the hash of the LF JSON, including escaped text and UTF-8 bytes.</summary>
    [Theory]
    [InlineData("{\n  \"text\": \"Grüße\\r\\n\"\n}\n")]
    [InlineData("{\r\n  \"text\": \"Grüße\\r\\n\"\r\n}\r\n")]
    [InlineData("{\r\n  \"text\": \"Grüße\\r\\n\"\n}\r\n")]
    public void HashIgnoresLineEndingStyle(string json)
    {
        byte[] canonical = Encoding.UTF8.GetBytes("{\n  \"text\": \"Grüße\\r\\n\"\n}\n");
        string expected = Convert.ToHexString(SHA256.HashData(canonical));
        Assert.Equal(expected, NeonModelBundle.ComputeHash(Encoding.UTF8.GetBytes(json)));
    }

    /// <summary>A relative manifest selects both policies while each player retains independent manager state.</summary>
    [Fact]
    public void BundleRunsThroughNormalFactoryAndHeadlessLifecycle()
    {
        using var files = new ModelBundleFixture();
        var bundle = NeonModelBundle.Load(files.ManifestPath);
        var factory = new NeonPlayerAiFactory(bundle);
        var first = Assert.IsType<NeonPlayerAi>(factory.Create(Setup(1), null));
        var second = Assert.IsType<NeonPlayerAi>(factory.Create(Setup(2), null));
        Assert.NotSame(first.Commander, second.Commander);
        Assert.Equal(bundle.Id, first.ModelBundleId);
        Assert.Equal(EconomyFeatureEncoder.Count + 2, first.Commander.Managers.OfType<EconomyManager>().Single().ParameterCount);
        Assert.Equal("NeuralStrategyPolicy", first.Commander.Managers.OfType<StrategyManager>().Single().Controller.PolicyName);
        Assert.Contains(first.DescribeState(), entry => entry.Name == "Models");

        var adapter = new BundleFactory(factory);
        PlayerAiCatalog.Register(adapter);
        var level = new GameLevel(new GameMap(100, 100));
        level.AddStartPosition(new StartPosition { PosX = 320, PosY = 320 });
        level.AddStartPosition(new StartPosition { PosX = 2400, PosY = 2400 });
        var match = HeadlessMatch.Create(new HeadlessMatchSetup(level,
        [
            new HeadlessPlayerSetup(1, GameSpriteFaction.Remnants, 1, aiSelection: new(adapter.Id)),
            new HeadlessPlayerSetup(2, GameSpriteFaction.Remnants, 2),
        ]) { RandomSeed = 123 });
        for (int tick = 0; tick < 100; tick++)
        {
            match.AdvanceTick();
        }

        var result = match.CreateResult();
        Assert.Empty(result.AiFailures);
        Assert.Empty(result.DisabledPlayerIds);
        Assert.Equal(bundle.Id, Assert.IsType<NeonPlayerAi>(Assert.Single(match.ComputerPlayers)).ModelBundleId);
        Assert.Equal(NeonModelBundle.LoadEmbedded().Id, Assert.IsType<NeonPlayerAi>(new NeonPlayerAiFactory().Create(Setup(1), null)).ModelBundleId);
    }

    /// <summary>A replaced checkpoint is rejected even when its JSON is still valid.</summary>
    [Fact]
    public void ChangedCheckpointCannotReuseAnOldBundle()
    {
        using var files = new ModelBundleFixture();
        File.AppendAllText(Path.Combine(files.DirectoryPath, "economy.json"), " ");
        Assert.Throws<InvalidDataException>(() => NeonModelBundle.Load(files.ManifestPath));
    }

    /// <summary>Missing strategy weights never silently select the reference strategy.</summary>
    [Fact]
    public void BothModelsAreRequired()
    {
        using var files = new ModelBundleFixture();
        files.Manifest.Remove("StrategyModel");
        files.WriteManifest();
        Assert.Throws<InvalidDataException>(() => NeonModelBundle.Load(files.ManifestPath));
    }

    /// <summary>Unknown options cannot silently change the meaning of a bundle.</summary>
    [Fact]
    public void UnknownManifestFieldsAreRejected()
    {
        using var files = new ModelBundleFixture();
        files.Manifest["Fallback"] = "reference";
        files.WriteManifest();
        Assert.Throws<JsonException>(() => NeonModelBundle.Load(files.ManifestPath));
    }

    /// <summary>Creates a minimal valid lobby setup without consulting global bot registrations.</summary>
    private static AiPlayerSetup Setup(int player) => new(player, GameSpriteFaction.Remnants,
        MultiplayerAiSkill.Normal, new StartPosition { PosX = 320, PosY = 320 }, 123);

    /// <summary>Uses a unique test registration without replacing the ordinary Neon factory.</summary>
    private sealed class BundleFactory(NeonPlayerAiFactory factory) : IPlayerAiFactory
    {
        /// <inheritdoc/>
        public string Id => "neon-bundle-lifecycle-test";
        /// <inheritdoc/>
        public string DisplayName => "Neon bundle lifecycle test";
        /// <inheritdoc/>
        public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) => factory.Create(setup, configurationId);
    }
}
