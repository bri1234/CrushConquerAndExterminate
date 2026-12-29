/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Multiplayer;
using GameCoreLib.Production;

namespace GameCoreLib.Ai;

/// <summary>Contains detached player and map observations safe to inspect outside the simulation thread.</summary>
public sealed class AiPlayerSnapshot
{
    /// <summary>Gets the completed simulation tick at capture time.</summary>
    public int Tick
    {
        get;
    }
    /// <summary>Gets the observing player identifier.</summary>
    public int PlayerId
    {
        get;
    }
    /// <summary>Gets available funds at capture time.</summary>
    public int Resources
    {
        get;
    }
    /// <summary>Gets the player's weapons technology level.</summary>
    public int WeaponsUpgradeLevel => WeaponsBuildingLevel.Get(Map.Structures, PlayerId);
    /// <summary>Gets the match technology ceiling.</summary>
    public int MaximumTechnologyLevel
    {
        get;
    }
    /// <summary>Gets the player's destruction count.</summary>
    public int Kills
    {
        get;
    }
    /// <summary>Gets the player's loss count.</summary>
    public int Losses
    {
        get;
    }
    /// <summary>Gets match participants and their relationships to this player.</summary>
    public IReadOnlyList<AiPlayerObservation> Players
    {
        get;
    }
    /// <summary>Gets the player's current production orders.</summary>
    public IReadOnlyList<AiProductionOrderObservation> Orders
    {
        get;
    }
    /// <summary>Gets all owned units, including passengers absent from the map entity list.</summary>
    public IReadOnlyList<AiMobileObservation> OwnUnits
    {
        get;
    }
    /// <summary>Gets detached terrain, visibility, and map entities.</summary>
    public AiMapSnapshot Map
    {
        get;
    }

    /// <summary>Copies immutable observations while the temporary world view is valid.</summary>
    private AiPlayerSnapshot(AiWorldView world, bool ignoreFogOfWar)
    {
        Tick = world.CurrentTick;
        PlayerId = world.PlayerId;
        Resources = world.Resources;
        MaximumTechnologyLevel = world.MaximumTechnologyLevel;
        Kills = world.Kills;
        Losses = world.Losses;
        Players = world.Players;
        Orders = world.OwnOrders;
        OwnUnits = world.OwnUnitObservations;
        Map = world.CreateMapSnapshot(ignoreFogOfWar);
    }

    /// <summary>Captures a player perspective between simulation ticks on the thread owning the state.</summary>
    /// <remarks>The returned snapshot retains no live services. Omniscient capture is for developer observation only.</remarks>
    /// <param name="state">The simulation state owned by the calling thread.</param>
    /// <param name="playerId">An existing match participant.</param>
    /// <param name="ignoreFogOfWar">Whether to include hidden map entities and terrain visibility.</param>
    /// <returns>An immutable player snapshot.</returns>
    public static AiPlayerSnapshot Capture(LockstepGameState state, int playerId, bool ignoreFogOfWar = false)
    {
        ArgumentNullException.ThrowIfNull(state);
        var scope = new AiDecisionScope();
        try
        {
            return new AiPlayerSnapshot(new AiWorldView(state, state.Production.Players[playerId], scope), ignoreFogOfWar);
        }
        finally { scope.Invalidate(); }
    }
}
