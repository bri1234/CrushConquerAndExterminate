/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Base;

/// <summary>Remembers one construction request's preferred site while units clear it.</summary>
/// <param name="definitionId">The building definition requested.</param>
/// <param name="anchor">The chosen construction anchor.</param>
/// <param name="rule">The placement rule that chose the anchor, for the decision log.</param>
/// <param name="startedTick">The decision tick on which clearing began.</param>
internal sealed class PendingBuildingSite(int definitionId, Point anchor, string rule, int startedTick)
{
    /// <summary>Gets the requested building definition.</summary>
    internal int DefinitionId { get; } = definitionId;

    /// <summary>Gets the chosen building anchor.</summary>
    internal Point Anchor { get; } = anchor;

    /// <summary>Gets the placement rule that chose the anchor.</summary>
    internal string Rule { get; } = rule;

    /// <summary>Gets the decision tick on which clearing began.</summary>
    internal int StartedTick { get; } = startedTick;

    /// <summary>Gets or sets the most recent decision in which production still needed this site.</summary>
    internal int LastSeenTick { get; set; } = startedTick;

    /// <summary>Gets or sets whether clearing has taken too long and a free alternative is preferred.</summary>
    internal bool TimedOut { get; set; }
}
