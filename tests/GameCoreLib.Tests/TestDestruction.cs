/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Combat.Destruction;
using GameCoreLib.Map;

namespace GameCoreLib.Tests;

/// <summary>Drives the systems a simulation tick runs around a destroyed structure.</summary>
/// <remarks>
/// The building system owns structure lifecycles, the destruction system owns visible death
/// sequences, and a match tick runs the second before the first. A test that exercises a
/// structure death without a full match state has to run the same pair.
/// </remarks>
internal static class TestDestruction
{
    /// <summary>Advances every destruction sequence by one deterministic tick.</summary>
    /// <param name="map">The map holding the destroyed entities.</param>
    internal static void AdvanceDestruction(GameMap map) =>
        new DestructionSystem(map, new DamageResolver(map)).AdvanceTick(new CombatTickIndex(map));

    /// <summary>Advances one destruction tick and the building lifecycle tick that follows it.</summary>
    /// <param name="map">The map holding the destroyed entities.</param>
    /// <param name="buildings">The building system owning the structure lifecycles.</param>
    internal static void AdvanceTick(GameMap map, BuildingSystem buildings)
    {
        AdvanceDestruction(map);
        buildings.AdvanceTick();
    }
}
