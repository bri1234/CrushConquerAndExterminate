/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Multiplayer;

/// <summary>
/// Defines the shared starting-unit formation used by map validation and match creation.
/// </summary>
internal static class StartingForceLayout
{
    private static readonly IReadOnlyDictionary<GameSpriteFaction, StartingForceMember[]> Members =
        new Dictionary<GameSpriteFaction, StartingForceMember[]>
        {
            [GameSpriteFaction.Remnants] = CreateMembers(42, 45, 6),
            [GameSpriteFaction.Ashborn] = CreateMembers(43, 46, 7),
            [GameSpriteFaction.Mechanoids] = CreateMembers(44, 47, 8),
        };

    /// <summary>
    /// Gets the formation members for one playable faction.
    /// </summary>
    /// <param name="faction">The playable faction.</param>
    /// <returns>The stable formation in entity-creation order.</returns>
    internal static IReadOnlyList<StartingForceMember> GetMembers(GameSpriteFaction faction) =>
        Members.TryGetValue(faction, out StartingForceMember[]? members)
            ? members
            : throw new ArgumentOutOfRangeException(
                nameof(faction),
                faction,
                "A starting force requires a playable faction.");

    /// <summary>
    /// Creates one faction's formation with enough space to deploy its headquarters immediately.
    /// </summary>
    private static StartingForceMember[] CreateMembers(
        int headquartersDefinitionId,
        int extractorDefinitionId,
        int infantryDefinitionId) =>
    [
        new(headquartersDefinitionId, 0, 0),
        new(extractorDefinitionId, 3, 0),
        new(infantryDefinitionId, -2, 3),
        new(infantryDefinitionId, 2, 3),
    ];
}

/// <summary>
/// Describes one unit and its tile offset inside a multiplayer starting formation.
/// </summary>
/// <param name="DefinitionId">The unit definition identifier.</param>
/// <param name="OffsetXInTiles">The horizontal tile offset from the assigned start.</param>
/// <param name="OffsetYInTiles">The vertical tile offset from the assigned start.</param>
internal readonly record struct StartingForceMember(
    int DefinitionId,
    int OffsetXInTiles,
    int OffsetYInTiles);
