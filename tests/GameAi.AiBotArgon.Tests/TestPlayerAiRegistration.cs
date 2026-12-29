/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Runtime.CompilerServices;
using GameCoreLib.Ai;
using GameCoreLib.Multiplayer.Lobby;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Registers Argon once when the test assembly is loaded, as the game hosts do at start-up.</summary>
internal static class TestPlayerAiRegistration
{
    /// <summary>Registers the Argon factory for headless matches created by the tests.</summary>
    [ModuleInitializer]
    internal static void Register()
    {
        PlayerAiCatalog.Register(new ArgonPlayerAiFactory());
        PlayerAiCatalog.Register(new FoggedArgonFactory());
    }
}

/// <summary>Creates an Argon player without full vision, for the tests of what it does under the fog of war.</summary>
internal sealed class FoggedArgonFactory : IPlayerAiFactory
{
    /// <summary>The identifier of this factory.</summary>
    internal const string FactoryId = "argon-fogged";

    /// <inheritdoc/>
    public AiSkillSettings GetSkillSettings(MultiplayerAiSkill skill) => ArgonPlayerAiFactory.GetSettings(skill);

    /// <inheritdoc/>
    public string Id => FactoryId;

    /// <inheritdoc/>
    public string DisplayName => "Argon (fog of war)";

    /// <inheritdoc/>
    public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) =>
        new ArgonPlayerAi(setup, ArgonConfiguration.Parse(configurationId), hasFullVision: false);
}
