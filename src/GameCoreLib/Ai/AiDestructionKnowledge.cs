/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/
using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;

namespace GameCoreLib.Ai;

/// <summary>Retains witnessed deaths across decisions, corpse removal, and snapshot restoration.</summary>
internal sealed class AiDestructionKnowledge
{
    /// <summary>Gets confirmed identifiers per observer; absence never proves that an entity survives.</summary>
    internal Dictionary<int, HashSet<Guid>> ByPlayer { get; } = [];

    /// <summary>Records a damage-confirmed death using this tick's sight, before corpse removal or visibility rebuilding.</summary>
    internal void Record(LockstepGameState state, DamageableEntity entity)
    {
        if (!entity.IsDestroyed || entity is not (MobileEntity or StructureEntity) || entity is MobileEntity { IsLoaded: true })
        {
            return;
        }

        foreach (int player in state.Match.Players.Keys.Order())
        {
            if (!state.FogOfWar.IsEntityCurrentlyVisible(player, entity, state.Match))
            {
                continue;
            }

            if (!ByPlayer.TryGetValue(player, out var known))
            {
                ByPlayer[player] = known = [];
            }

            known.Add(entity.Id);
        }
    }
}
