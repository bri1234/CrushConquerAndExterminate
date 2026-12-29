/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Runtime.CompilerServices;
using GameCoreLib.Ai;

// Match fixtures register factories in the deliberately single-threaded global game catalog.
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]

namespace GameAi.AiBotNeon.Tests;

/// <summary>Registers Neon before any tests create a headless match.</summary>
internal static class TestPlayerAiRegistration
{
    /// <summary>Registers the same factory used by the game and headless applications.</summary>
    [ModuleInitializer]
    internal static void Register() => PlayerAiCatalog.Register(new NeonPlayerAiFactory());
}
