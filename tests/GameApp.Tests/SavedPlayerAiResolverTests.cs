/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon;
using GameApp.Networking;
using GameCoreLib.Ai;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameApp.Tests;

/// <summary>Verifies deterministic computer-player fallback used only during resume.</summary>
public sealed class SavedPlayerAiResolverTests
{
    /// <summary>An unavailable saved factory falls back to the shipped legacy implementation.</summary>
    [Fact]
    public void MissingFactoryUsesLegacyDefault()
    {
        IPlayerAi player = SavedPlayerAiResolver.Create(
            new PlayerAiSelection("removed-ai", "old-preset"),
            CreateSetup(),
            out PlayerAiSelection resolved);

        Assert.IsType<ArgonPlayerAi>(player);
        Assert.Equal(ArgonPlayerAiFactory.FactoryId, resolved.FactoryId);
        Assert.Null(resolved.ConfigurationId);
    }

    /// <summary>An unavailable preset retains the selected factory and uses its default.</summary>
    [Fact]
    public void MissingPresetUsesSelectedFactoryDefault()
    {
        IPlayerAi player = SavedPlayerAiResolver.Create(
            new PlayerAiSelection(PresetPlayerAiFactory.FactoryId, "removed-preset"),
            CreateSetup(),
            out PlayerAiSelection resolved);

        Assert.IsType<PresetPlayerAiFactory.PassivePlayerAi>(player);
        Assert.Equal(PresetPlayerAiFactory.FactoryId, resolved.FactoryId);
        Assert.Null(resolved.ConfigurationId);
    }

    /// <summary>A valid saved selection is reconstructed without applying a fallback.</summary>
    [Fact]
    public void AvailablePresetIsRetained()
    {
        var saved = new PlayerAiSelection(PresetPlayerAiFactory.FactoryId, PresetPlayerAiFactory.KnownPreset);

        IPlayerAi player = SavedPlayerAiResolver.Create(saved, CreateSetup(), out var resolved);

        Assert.IsType<PresetPlayerAiFactory.PassivePlayerAi>(player);
        Assert.Same(saved, resolved);
    }

    /// <summary>Creates the deterministic slot data reconstructed from a saved snapshot.</summary>
    private static AiPlayerSetup CreateSetup() => new(
        playerId: 2,
        GameSpriteFaction.Remnants,
        MultiplayerAiSkill.Normal,
        new StartPosition { PosX = 320, PosY = 320 },
        randomSeed: 7712,
        new Dictionary<int, StartPosition>
        {
            [1] = new() { PosX = 320, PosY = 320 },
            [2] = new() { PosX = 1600, PosY = 1600 },
        });
}
