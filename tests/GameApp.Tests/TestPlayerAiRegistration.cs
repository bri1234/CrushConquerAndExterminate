/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using System.Runtime.CompilerServices;
using GameAi.AiBotArgon;
using GameAi.AiBotHelium;
using GameAi.AiBotNeon;
using GameCoreLib.Ai;

namespace GameApp.Tests;

/// <summary>Registers the concrete computer players used by application integration tests.</summary>
internal static class TestPlayerAiRegistration
{
    /// <summary>Registers the shipped factories once when the test assembly is loaded.</summary>
    /// <remarks>
    /// <para>
    /// The set matches the application start-up, so a lobby test cycles through the same
    /// computer players a player sees.
    /// </para>
    /// <para>
    /// Two extra implementations are registered beside them: one that throws, and one that
    /// rejects unknown presets. A lobby slot is the only way into the host's failure paths — a
    /// director is created from the lobby and from nothing else — so these players have to be
    /// selectable to be tested at all. They are registered here rather than by the tests that use
    /// them because a catalog entry that appears partway through a parallel run would make every
    /// lobby test depend on when it did.
    /// </para>
    /// </remarks>
    [ModuleInitializer]
    internal static void Register()
    {
        PlayerAiCatalog.Register(new ArgonPlayerAiFactory());
        PlayerAiCatalog.Register(new HeliumPlayerAiFactory());
        PlayerAiCatalog.Register(new NeonPlayerAiFactory());
        PlayerAiCatalog.Register(new ThrowingPlayerAiFactory());
        PlayerAiCatalog.Register(new PresetPlayerAiFactory());
    }
}
