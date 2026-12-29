/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Runtime.CompilerServices;
using GameCoreLib.Ai;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Registers Helium once when the test assembly is loaded, as the game hosts do at start-up.</summary>
internal static class TestPlayerAiRegistration
{
    /// <summary>Registers the Helium factory and the scripted raider for headless matches created by the tests.</summary>
    [ModuleInitializer]
    internal static void Register()
    {
        PlayerAiCatalog.Register(new HeliumPlayerAiFactory());
        PlayerAiCatalog.Register(new RaiderPlayerAiFactory());
    }
}
