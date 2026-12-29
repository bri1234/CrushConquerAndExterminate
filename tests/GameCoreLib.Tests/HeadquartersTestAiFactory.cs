/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;

namespace GameCoreLib.Tests;

/// <summary>Creates the scripted player used to verify command execution independently of a real bot.</summary>
internal sealed class HeadquartersTestAiFactory : IPlayerAiFactory
{
    /// <summary>The test-only factory identifier.</summary>
    internal const string FactoryId = "test-headquarters";

    /// <inheritdoc />
    public string Id => FactoryId;

    /// <inheritdoc />
    public string DisplayName => "Headquarters test player";

    /// <summary>Creates a fresh scripted player for one match slot.</summary>
    public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) => new HeadquartersTestAi(setup);
}
