/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Numerics;

namespace GameAi.AiBotHelium.Military;

/// <summary>Controls activation by deadline or optional enemy sightings.</summary>
internal static class DormantUnitActivation
{
    /// <summary>Activates waiting owned level units through validated simulation commands.</summary>
    public static void Run(AiWorldView world, AiCommandIssuer commands, AiMapSnapshot snapshot)
    {
        foreach (AiMobileObservation unit in world.OwnUnitObservations)
        {
            if (commands.RemainingBudget == 0)
            {
                return;
            }

            if (unit.ActivationTick is not int deadline || unit.HitPoints <= 0 || unit.ContainerEntityId is not null)
            {
                continue;
            }

            int sight = CombatDefinitionCatalog.Get(unit.DefinitionId).SightRangeInTiles;
            bool seesEnemy = unit.WakeOnEnemySight &&
                (snapshot.MobileUnits.Any(enemy => enemy.Relationship == AiPlayerRelationship.Enemy &&
                    IsWithinSight(unit.Position, enemy.Position, sight)) ||
                snapshot.Structures.Any(enemy => enemy.Relationship == AiPlayerRelationship.Enemy &&
                    IsWithinSight(unit.Position, enemy.Position, sight)));
            if (world.CurrentTick >= deadline || seesEnemy)
            {
                commands.ActivateUnit(unit.Id);
            }
        }
    }

    /// <summary>Checks squared world distance without floating-point rounding.</summary>
    private static bool IsWithinSight(FixedVector2 observer, FixedVector2 target, int tiles)
    {
        long dx = (observer.X.RawValue >> Fixed64.FractionalBits) - (target.X.RawValue >> Fixed64.FractionalBits);
        long dy = (observer.Y.RawValue >> Fixed64.FractionalBits) - (target.Y.RawValue >> Fixed64.FractionalBits);
        long radius = tiles * 32L;
        return dx * dx + dy * dy <= radius * radius;
    }
}
