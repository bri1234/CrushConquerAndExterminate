/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Production;

namespace GameCoreLib.Economy;

/// <summary>
/// Burns the oil of the sources that were set alight and scorches what stands around them.
/// </summary>
internal sealed class OilFireSystem
{
    private readonly GameMap _map;
    private readonly IReadOnlyDictionary<int, PlayerProductionState>? _players;
    private readonly MultiplayerMatchState? _match;
    private readonly Action<DamageableEntity>? _onDestroyed;
    private readonly SimulationEventReporter? _events;

    /// <summary>
    /// Creates the oil fire system for one map.
    /// </summary>
    /// <param name="map">The map holding the burning sources.</param>
    /// <param name="players">The production states receiving damage statistics.</param>
    /// <param name="match">The match state evaluating the damage.</param>
    /// <param name="onDestroyed">The optional synchronous notification used to retain witnessed deaths.</param>
    /// <param name="events">The optional reporter of transient simulation events.</param>
    internal OilFireSystem(
        GameMap map,
        IReadOnlyDictionary<int, PlayerProductionState>? players = null,
        MultiplayerMatchState? match = null,
        Action<DamageableEntity>? onDestroyed = null,
        SimulationEventReporter? events = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
        _players = players;
        _match = match;
        _onDestroyed = onDestroyed;
        _events = events;
    }

    /// <summary>
    /// Advances every burning source by one tick.
    /// </summary>
    internal void AdvanceTick()
    {
        OilPatch[] burning = _map.Entities
            .OfType<OilPatch>()
            .Where(oilPatch => oilPatch.IsBurning)
            .OrderBy(oilPatch => oilPatch.Id)
            .ToArray();
        if (burning.Length == 0)
        {
            return;
        }

        var damage = new DamageResolver(_map, _players, _match, _onDestroyed, _events);
        var splash = new SplashDamage(_map, damage);
        foreach (OilPatch oilPatch in burning)
        {
            if (!oilPatch.AdvanceBurnTick())
            {
                continue;
            }

            oilPatch.ExtractOil(OilPatch.BurnOilPerPulse);
            splash.ApplyPulse(
                oilPatch.Position,
                OilPatch.BurnRadiusInPixels,
                OilPatch.BurnDamagePerPulse);
            if (oilPatch.OilContent == 0)
            {
                // Release the occupied cell when the source burns out.
                oilPatch.Extinguish();
                _map.RemoveEntity(oilPatch);
            }
        }
    }
}
