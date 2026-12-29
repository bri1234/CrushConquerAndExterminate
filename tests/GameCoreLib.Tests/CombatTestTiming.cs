/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Combat;
using GameCoreLib.Entity;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Advances headless combat to a bounded firing event for projectile-focused tests.</summary>
internal static class CombatTestTiming
{
    /// <summary>Waits for the shooter's next muzzle event, failing if no shot occurs.</summary>
    internal static void FireNext(CombatSystem combat, DamageableEntity attacker)
    {
        uint before = attacker.ShotSequence;
        for (int tick = 0; tick < 512 && attacker.ShotSequence == before; tick++)
        {
            combat.AdvanceTick();
        }
        Assert.NotEqual(before, attacker.ShotSequence);
    }

    /// <summary>Finishes an active animation without advancing the following cooldown.</summary>
    internal static void FinishAnimation(CombatSystem combat, DamageableEntity attacker)
    {
        for (int tick = 0; tick < 512 && attacker.IsFiring; tick++)
        {
            combat.AdvanceTick();
        }
        Assert.False(attacker.IsFiring);
    }
}
