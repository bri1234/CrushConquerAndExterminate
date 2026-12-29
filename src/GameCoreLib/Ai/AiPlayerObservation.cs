/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Ai;

/// <summary>
/// Describes one participant without exposing its mutable match or production state.
/// </summary>
public sealed class AiPlayerObservation
{
    /// <summary>Gets the stable player-slot identifier.</summary>
    public int PlayerId
    {
        get;
    }

    /// <summary>Gets the participant's current team identifier.</summary>
    public int TeamId
    {
        get;
    }

    /// <summary>Gets the participant's faction.</summary>
    public GameSpriteFaction Faction
    {
        get;
    }

    /// <summary>Gets the relationship to the observing player.</summary>
    public AiPlayerRelationship Relationship
    {
        get;
    }

    /// <summary>Gets whether the participant has been eliminated.</summary>
    public bool IsEliminated
    {
        get;
    }

    /// <summary>
    /// Gets whether the participant has declared an alliance with the observing player.
    /// </summary>
    /// <remarks>
    /// Without a declaration of the observer in return this is an open offer; with one, the two
    /// are allied and <see cref="Relationship"/> reports it.
    /// </remarks>
    public bool HasOfferedAlliance
    {
        get;
    }

    /// <summary>
    /// Gets whether the observing player has declared an alliance with the participant.
    /// </summary>
    public bool IsAllianceDeclared
    {
        get;
    }

    /// <summary>
    /// Gets whether the two could ally without a death match dissolving the alliance at once.
    /// </summary>
    public bool CanFormAlliance
    {
        get;
    }

    /// <summary>Creates one immutable participant observation.</summary>
    /// <param name="playerId">The stable player-slot identifier.</param>
    /// <param name="teamId">The participant's current team identifier.</param>
    /// <param name="faction">The participant's faction.</param>
    /// <param name="relationship">The relationship to the observer.</param>
    /// <param name="isEliminated">Whether the participant has been eliminated.</param>
    /// <param name="hasOfferedAlliance">Whether the participant declared an alliance with the observer.</param>
    /// <param name="isAllianceDeclared">Whether the observer declared an alliance with the participant.</param>
    /// <param name="canFormAlliance">Whether an alliance of the two would last.</param>
    internal AiPlayerObservation(
        int playerId,
        int teamId,
        GameSpriteFaction faction,
        AiPlayerRelationship relationship,
        bool isEliminated,
        bool hasOfferedAlliance = false,
        bool isAllianceDeclared = false,
        bool canFormAlliance = false)
    {
        PlayerId = playerId;
        TeamId = teamId;
        Faction = faction;
        Relationship = relationship;
        IsEliminated = isEliminated;
        HasOfferedAlliance = hasOfferedAlliance;
        IsAllianceDeclared = isAllianceDeclared;
        CanFormAlliance = canFormAlliance;
    }
}
