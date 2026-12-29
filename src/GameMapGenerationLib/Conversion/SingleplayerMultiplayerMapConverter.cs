/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

using GameCoreLib.Entity;
using GameCoreLib.Helper;
using GameCoreLib.Map;
using GameCoreLib.SpriteFiles;
using GameMapGenerationLib.Placement;
using System.Diagnostics.CodeAnalysis;

namespace GameMapGenerationLib.Conversion;

/// <summary>
/// Converts imported singleplayer terrain into a clean eight-player multiplayer-map basis.
/// </summary>
internal static class SingleplayerMultiplayerMapConverter
{
    /// <summary>The minimum accepted width and height in map tiles.</summary>
    internal const int MinimumDimensionInTiles = 70;

    private const int NeutralPlayerId = 0;
    private const int NeutralPlayerColorIndex = 0;

    /// <summary>
    /// Converts one imported singleplayer level when its terrain supports a valid layout.
    /// </summary>
    /// <param name="source">The imported singleplayer level and tileset.</param>
    /// <param name="sourceKey">The stable source-map key used for entity identifiers.</param>
    /// <param name="converted">Receives the converted level data on success.</param>
    /// <param name="rejectionReason">Receives a user-readable rejection reason on failure.</param>
    /// <param name="cancellationToken">Aborts conversion that is no longer needed.</param>
    /// <returns>Whether a complete multiplayer basis was produced.</returns>
    internal static bool TryConvert(
        ImportedGameLevelData source,
        string sourceKey,
        [NotNullWhen(true)] out ImportedGameLevelData? converted,
        out string rejectionReason,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceKey);
        cancellationToken.ThrowIfCancellationRequested();
        GameMap sourceMap = source.Level.Map;
        if (sourceMap.WidthInTiles < MinimumDimensionInTiles ||
            sourceMap.HeightInTiles < MinimumDimensionInTiles)
        {
            converted = null;
            rejectionReason =
                $"map size {sourceMap.WidthInTiles}x{sourceMap.HeightInTiles} is below " +
                $"{MinimumDimensionInTiles}x{MinimumDimensionInTiles} tiles";
            return false;
        }

        var targetMap = new GameMap(sourceMap.WidthInTiles, sourceMap.HeightInTiles);
        targetMap.CopyTerrainFrom(sourceMap);
        var targetLevel = new GameLevel(targetMap);
        CopyTechBunkers(source.Level, targetLevel, sourceKey);

        OilPatch[] sourceOilPatches = sourceMap.Entities
            .OfType<OilPatch>()
            .OrderBy(patch => patch.Position.Y.RawValue)
            .ThenBy(patch => patch.Position.X.RawValue)
            .ThenBy(patch => patch.SpriteId)
            .ToArray();
        if (!MultiplayerMapPlacementPlanner.TryPlan(
                targetLevel,
                sourceOilPatches,
                sourceKey,
                out MultiplayerMapPlacementFailure placementFailure,
                cancellationToken))
        {
            rejectionReason = placementFailure.Message;
            converted = null;
            return false;
        }

        targetLevel.AddPlayer(new GamePlayer(
            NeutralPlayerId,
            GameSpriteFaction.None,
            NeutralPlayerColorIndex));
        converted = new ImportedGameLevelData(
            targetLevel,
            source.TilesetWidth,
            source.TilesetHeight,
            source.TilesetRgba.ToArray());
        rejectionReason = string.Empty;
        return true;
    }

    /// <summary>
    /// Copies only neutral technology bunkers from the source mission.
    /// </summary>
    /// <param name="source">The imported mission level.</param>
    /// <param name="target">The clean multiplayer level.</param>
    /// <param name="sourceKey">The stable source-map key.</param>
    private static void CopyTechBunkers(
        GameLevel source,
        GameLevel target,
        string sourceKey)
    {
        TechBunker[] sourceBunkers = source.Map.Entities
            .OfType<TechBunker>()
            .OrderBy(bunker => bunker.Position.Y.RawValue)
            .ThenBy(bunker => bunker.Position.X.RawValue)
            .ThenBy(bunker => bunker.SpriteId)
            .ToArray();
        for (int index = 0; index < sourceBunkers.Length; index++)
        {
            TechBunker sourceBunker = sourceBunkers[index];
            var bunker = new TechBunker(
                sourceBunker.Position,
                NeutralPlayerId,
                sourceBunker.SpriteId);
            Point cell = GetContainingCell(sourceBunker.Position);
            bunker.RestorePersistentState(ImportedMapEntityId.Create(
                sourceKey,
                "tech-bunker",
                cell.X,
                cell.Y,
                sourceBunker.SpriteId,
                index));
            target.Map.AddEntity(bunker);
        }
    }

    /// <summary>
    /// Resolves one non-negative world position to its containing map tile.
    /// </summary>
    /// <param name="position">The world position.</param>
    /// <returns>The containing tile coordinates.</returns>
    private static Point GetContainingCell(FixedVector2 position) => new(
        checked((int)(position.X.RawValue /
            ((long)MapTile.WidthInPixels * Fixed64.OneRaw))),
        checked((int)(position.Y.RawValue /
            ((long)MapTile.HeightInPixels * Fixed64.OneRaw))));
}
