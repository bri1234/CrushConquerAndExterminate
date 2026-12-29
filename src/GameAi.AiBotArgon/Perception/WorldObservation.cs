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

using GameCoreLib.Ai;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;

namespace GameAi.AiBotArgon.Perception;

/// <summary>
/// Holds the facts of one simulation tick, detached from the decision-scoped world view.
/// </summary>
/// <remarks>
/// The game builds a fresh <see cref="AiWorldView"/> for every decision and fills it with
/// immutable observation objects, so copying the list references costs nothing and the result
/// stays valid after the decision has ended. That is what lets <see cref="WorldModel"/> retain
/// the previous observation and derive change events by comparing it with the current one.
/// Nothing here derives knowledge or decides anything. The visible lists obey the visibility rules
/// of the game-facing observation contract; the known lists hold what the world model builds on.
/// </remarks>
public sealed class WorldObservation
{
    /// <summary>Gets the most recently completed simulation tick.</summary>
    public int Tick
    {
        get;
    }

    /// <summary>Gets the observing player's faction.</summary>
    public GameSpriteFaction Faction
    {
        get;
    }

    /// <summary>Gets the observing player's available resources.</summary>
    public int Resources
    {
        get;
    }

    /// <summary>Gets the match-specific upper limit for building and weapons technology.</summary>
    public int MaximumTechnologyLevel
    {
        get;
    }

    /// <summary>Gets the visibility rule of the match, which decides whether memory is worth keeping.</summary>
    public MultiplayerFogOfWarMode FogOfWarMode
    {
        get;
    }

    /// <summary>Gets the observing player's running production orders.</summary>
    public IReadOnlyList<AiProductionOrderObservation> OwnOrders
    {
        get;
    }

    /// <summary>Gets the observing player's living mobile units.</summary>
    public IReadOnlyList<AiMobileObservation> OwnUnits
    {
        get;
    }

    /// <summary>Gets the observing player's living structures.</summary>
    public IReadOnlyList<AiStructureObservation> OwnStructures
    {
        get;
    }

    /// <summary>Gets the living mobile units of allied players.</summary>
    public IReadOnlyList<AiMobileObservation> AlliedUnits
    {
        get;
    }

    /// <summary>Gets the living structures of allied players.</summary>
    public IReadOnlyList<AiStructureObservation> AlliedStructures
    {
        get;
    }

    /// <summary>Gets only the enemy mobile units visible at this tick.</summary>
    public IReadOnlyList<AiMobileObservation> VisibleEnemyUnits
    {
        get;
    }

    /// <summary>Gets only the enemy structures visible at this tick.</summary>
    public IReadOnlyList<AiStructureObservation> VisibleEnemyStructures
    {
        get;
    }

    /// <summary>Gets the enemy mobile units this player knows of at this tick, also those out of sight.</summary>
    public IReadOnlyList<AiMobileObservation> KnownEnemyUnits
    {
        get;
    }

    /// <summary>Gets the enemy structures this player knows of at this tick, also those out of sight.</summary>
    public IReadOnlyList<AiStructureObservation> KnownEnemyStructures
    {
        get;
    }

    /// <summary>Gets the oil sources visible at this tick.</summary>
    public IReadOnlyList<AiOilPatchObservation> VisibleOilPatches
    {
        get;
    }

    /// <summary>Gets the identifiers whose destruction this player witnessed, including earlier ticks.</summary>
    public IReadOnlySet<Guid> ObservedDestroyedEntityIds
    {
        get;
    }

    /// <summary>Copies observation references and scalar values without retaining the world view itself.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="fullView">The view of the whole map when the player sees everything, or null.</param>
    public WorldObservation(AiWorldView world, AiMapSnapshot? fullView = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        Tick = world.CurrentTick;
        Faction = world.Faction;
        Resources = world.Resources;
        MaximumTechnologyLevel = world.MaximumTechnologyLevel;
        FogOfWarMode = world.FogOfWarMode;
        OwnOrders = world.OwnOrders;
        OwnUnits = world.OwnUnitObservations;
        OwnStructures = world.OwnStructureObservations;
        AlliedUnits = world.AlliedUnitObservations;
        AlliedStructures = world.AlliedStructureObservations;
        VisibleEnemyUnits = world.VisibleEnemyUnitObservations;
        VisibleEnemyStructures = world.VisibleEnemyStructureObservations;
        KnownEnemyUnits = fullView is null
            ? world.VisibleEnemyUnitObservations
            : [.. fullView.MobileUnits.Where(unit => world.IsEnemy(unit.OwnerId))];
        KnownEnemyStructures = fullView is null
            ? world.VisibleEnemyStructureObservations
            : [.. fullView.Structures.Where(structure => world.IsEnemy(structure.OwnerId))];
        VisibleOilPatches = world.VisibleOilPatchObservations;
        ObservedDestroyedEntityIds = world.ObservedDestroyedEntityIds;
    }
}
