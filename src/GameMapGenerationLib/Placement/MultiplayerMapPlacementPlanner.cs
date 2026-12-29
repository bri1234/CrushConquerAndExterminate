/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Helper;
using GameCoreLib.Map;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Multiplayer;
using GameCoreLib.Navigation;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;

namespace GameMapGenerationLib.Placement;

/// <summary>
/// Places oil sources and eight fair starts on imported mission terrain by its terrain regions.
/// </summary>
/// <remarks>
/// The terrain is divided into regions that cliffs and chokepoints separate. Every region without
/// oil near its center receives an oil source there, and the largest regions that can host a
/// complete start receive one start each near their center.
/// </remarks>
internal static class MultiplayerMapPlacementPlanner
{
    internal const int RequiredPlayerCount = 8;
    internal const int MinimumStartSeparationInTiles = 15;
    internal const int MinimumOilDistanceInTiles = 5;
    internal const int MaximumOilDistanceInTiles = 21;

    private const int PreferredOilDistanceInTiles = 10;
    private const int MaximumStartOffsetInTiles = 12;
    private const int HiddenBorderInTiles = 2;
    private const int OilPatchSpriteId = 16;
    private const int NeutralPlayerId = 0;
    private static readonly FactionStartRequirements[] FactionRequirements =
        CreateFactionRequirements();
    private static readonly Point[] NavigationDirections =
    [
        new(-1, -1), new(0, -1), new(1, -1),
        new(-1, 0), new(1, 0),
        new(-1, 1), new(0, 1), new(1, 1),
    ];

    /// <summary>
    /// Adds usable source oil, supplies every terrain region with oil, and places eight starts.
    /// </summary>
    /// <param name="level">The clean target level containing terrain and tech bunkers.</param>
    /// <param name="sourceOilPatches">The oil sources imported from the mission.</param>
    /// <param name="sourceKey">The stable source-map key.</param>
    /// <param name="failure">Receives structured failure information when no complete layout exists.</param>
    /// <param name="cancellationToken">Aborts planning that is no longer needed.</param>
    /// <returns>Whether the level now has a valid eight-player layout.</returns>
    internal static bool TryPlan(
        GameLevel level,
        IReadOnlyList<OilPatch> sourceOilPatches,
        string sourceKey,
        out MultiplayerMapPlacementFailure failure,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(sourceOilPatches);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceKey);

        GameMap map = level.Map;
        int retainedSourceOilCount = 0;
        var rejectedSourceOil = new Dictionary<OilPlacementRejection, int>();
        foreach (OilPatch sourceOilPatch in sourceOilPatches)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (TryAddOilPatch(
                map,
                sourceOilPatch.Position,
                sourceOilPatch.SpriteId,
                sourceKey,
                "source-oil",
                out OilPlacementRejection oilRejection))
            {
                retainedSourceOilCount++;
            }
            else
            {
                Increment(rejectedSourceOil, oilRejection);
            }
        }

        RegionMap regionMap = RegionMap.Create(map);

        // Oil sources do not block movement, so the reach stays valid while oil is added.
        var navigationMap = new UnitNavigationMap(map);
        ExtractorReach[] reaches = GetExtractorReach(navigationMap, cancellationToken);
        (int generatedOilCount, int unsuppliedRegionCount) = SupplyRegionsWithOil(
            map,
            regionMap,
            reaches,
            sourceKey,
            cancellationToken);

        IReadOnlyList<Point>? starts = FindStartPositions(
            map,
            regionMap,
            navigationMap,
            reaches,
            out StartSearchDiagnostics startDiagnostics,
            cancellationToken);
        if (starts is null)
        {
            failure = new MultiplayerMapPlacementFailure(
                MultiplayerMapPlacementFailureKind.NoStartingLayout,
                DescribeStartFailure(startDiagnostics) +
                $"; source oil patches: {sourceOilPatches.Count}, retained: " +
                $"{retainedSourceOilCount}, rejected: " +
                $"{sourceOilPatches.Count - retainedSourceOilCount}" +
                FormatOilFailures(rejectedSourceOil) +
                $"; generated oil patches: {generatedOilCount}; regions without a valid oil " +
                $"site: {unsuppliedRegionCount}");
            return false;
        }

        foreach (Point start in starts.OrderBy(position => position.Y)
                     .ThenBy(position => position.X))
        {
            level.AddStartPosition(new StartPosition
            {
                PosX = checked(start.X * MapTile.WidthInPixels),
                PosY = checked(start.Y * MapTile.HeightInPixels),
            });
        }

        failure = MultiplayerMapPlacementFailure.None;
        return true;
    }

    /// <summary>
    /// Places an authored layout after checking each faction's deployment and access to every well.
    /// The first eight wells are paired with the eight starts in the same order.
    /// </summary>
    internal static void PlaceAuthoredLayout(GameLevel level, string name, Point[] starts, Point[] wells)
    {
        if (starts.Length != RequiredPlayerCount || wells.Length < starts.Length)
            throw new ArgumentException($"{name} requires eight starting positions and their oil sources.");

        var map = level.Map;
        var navigation = new UnitNavigationMap(map);
        var reaches = GetExtractorReach(navigation, CancellationToken.None);
        foreach (Point well in wells)
        {
            if (!TryAddOilPatch(map, ToWorldPosition(well), OilPatchSpriteId, name, "well", out var reason))
                throw new InvalidOperationException($"{name} cannot place oil at {well}: {reason}");
            if (!AreConnected(reaches, starts[0], well))
                throw new InvalidOperationException($"{name} has an unreachable well at {well}.");
        }

        var rules = new BuildingPlacementRules(map);
        var accepted = new List<Point>();
        for (int i = 0; i < starts.Length; i++)
        {
            Point start = starts[i];
            if (!TryAcceptStart(map, navigation, rules, reaches, [wells[i]], accepted, start, out var reason))
                throw new InvalidOperationException($"{name} cannot start at {start}: {reason}");
            if (!AreConnected(reaches, starts[0], start))
                throw new InvalidOperationException($"{name} has an isolated base at {start}.");

            accepted.Add(start);
            level.AddStartPosition(new StartPosition
            {
                PosX = start.X * MapTile.WidthInPixels,
                PosY = start.Y * MapTile.HeightInPixels,
            });
        }
    }

    /// <summary>Computes the connected ground areas for every faction's extractor vehicle.</summary>
    private static ExtractorReach[] GetExtractorReach(UnitNavigationMap navigation, CancellationToken cancellationToken) =>
        FactionRequirements.Select(requirements => new ExtractorReach(
            requirements.ExtractorOffset,
            BuildComponents(navigation, requirements.ExtractorVehicle, cancellationToken))).ToArray();

    /// <summary>
    /// Derives what every playable faction needs from a start position and its oil source.
    /// </summary>
    /// <returns>One requirement set per playable faction, in faction order.</returns>
    /// <remarks>
    /// Nothing here names a definition. A drillrig is the building that needs an oil source, a
    /// headquarters is the one a vehicle deploys into anywhere, and both belong to the faction of
    /// the vehicle they are deployed from. A faction added to the catalogs therefore widens this
    /// validation on its own, instead of leaving it silently checking the factions it used to know.
    /// </remarks>
    private static FactionStartRequirements[] CreateFactionRequirements() =>
        BuildingDefinitionCatalog.All
            .Where(definition =>
                definition.RequiresOilPatch &&
                definition.DeploymentVehicleDefinitionId.HasValue)
            .Select(CreateRequirements)
            .OrderBy(requirements => requirements.Faction)
            .ToArray();

    /// <summary>
    /// Collects one faction's requirements around the drillrig its extractor deploys into.
    /// </summary>
    /// <param name="extractor">The building a mobile oil extractor turns into.</param>
    /// <returns>The requirement set of the faction that extractor belongs to.</returns>
    private static FactionStartRequirements CreateRequirements(BuildingDefinition extractor)
    {
        int extractorVehicleId = extractor.DeploymentVehicleDefinitionId!.Value;
        GameSpriteFaction faction = GetFaction(extractorVehicleId);
        IReadOnlyList<StartingForceMember> startingForce = StartingForceLayout.GetMembers(faction);
        StartingForceMember extractorMember = startingForce.Single(member =>
            member.DefinitionId == extractorVehicleId);
        return new FactionStartRequirements(
            faction,
            BuildingDefinitionCatalog.All.Single(definition =>
                !definition.RequiresOilPatch &&
                definition.DeploymentVehicleDefinitionId.HasValue &&
                definition.SupportsCreationMethod(BuildingCreationMethod.DirectConstruction) &&
                GetFaction(definition.DeploymentVehicleDefinitionId.Value) == faction),
            extractor,
            UnitDefinitionCatalog.Get(extractorVehicleId),
            startingForce,
            new Point(extractorMember.OffsetXInTiles, extractorMember.OffsetYInTiles));
    }

    /// <summary>
    /// Gets the faction one producible vehicle belongs to.
    /// </summary>
    /// <param name="vehicleDefinitionId">The vehicle's entity-definition identifier.</param>
    /// <returns>The faction that produces it.</returns>
    private static GameSpriteFaction GetFaction(int vehicleDefinitionId) =>
        ProductionDefinitionCatalog.Get(vehicleDefinitionId).Faction;

    /// <summary>
    /// Adds one oil source only when all faction extractors can use its footprint.
    /// </summary>
    private static bool TryAddOilPatch(
        GameMap map,
        FixedVector2 position,
        int spriteId,
        string sourceKey,
        string idKind,
        out OilPlacementRejection rejection)
    {
        Point anchor = UnitNavigationGrid.GetContainingCell(position);
        if (!CanPlaceOilPatch(map, anchor, out rejection))
        {
            return false;
        }

        var oilPatch = new OilPatch(position, NeutralPlayerId, spriteId);
        oilPatch.RestorePersistentState(ImportedMapEntityId.Create(
            sourceKey,
            idKind,
            anchor.X,
            anchor.Y,
            spriteId));
        map.AddEntity(oilPatch);
        rejection = OilPlacementRejection.None;
        return true;
    }

    /// <summary>
    /// Checks one prospective oil anchor without mutating the map or allocating a probe entity.
    /// </summary>
    private static bool CanPlaceOilPatch(
        GameMap map,
        Point anchor,
        out OilPlacementRejection rejection)
    {
        Rectangle bounds = UnitNavigationGrid.GetFootprintBounds(
            anchor,
            OilPatch.FootprintSizeInTiles);
        if (!UnitNavigationGrid.IsInsideMap(map, bounds))
        {
            rejection = new OilPlacementRejection(OilPlacementFailure.OutsideMap);
            return false;
        }

        if (map.Entities.OfType<OilPatch>().Any(existing =>
                existing.GetFootprintBounds().Intersects(bounds)))
        {
            rejection = new OilPlacementRejection(OilPlacementFailure.OverlapsOilPatch);
            return false;
        }

        var placementRules = new BuildingPlacementRules(map);
        FixedVector2 position = ToWorldPosition(anchor);
        foreach (FactionStartRequirements requirements in FactionRequirements)
        {
            if (!placementRules.CanPlaceOnProspectiveOil(requirements.Extractor, position))
            {
                rejection = new OilPlacementRejection(
                    OilPlacementFailure.ExtractorBlocked,
                    requirements.Faction);
                return false;
            }
        }

        rejection = OilPlacementRejection.None;
        return true;
    }

    /// <summary>
    /// Adds one oil source near the center of every region that has none within reach of it.
    /// </summary>
    /// <param name="map">The level map receiving the generated oil.</param>
    /// <param name="regionMap">The terrain regions of the map.</param>
    /// <param name="reaches">Where each faction's extractor can drive.</param>
    /// <param name="sourceKey">The stable source-map key.</param>
    /// <param name="cancellationToken">Aborts planning that is no longer needed.</param>
    /// <returns>The generated oil count and the number of regions without a valid oil site.</returns>
    private static (int GeneratedOilCount, int UnsuppliedRegionCount) SupplyRegionsWithOil(
        GameMap map,
        RegionMap regionMap,
        ExtractorReach[] reaches,
        string sourceKey,
        CancellationToken cancellationToken)
    {
        int generatedOilCount = 0;
        int unsuppliedRegionCount = 0;
        foreach (TerrainRegion region in regionMap.Regions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (map.Entities.OfType<OilPatch>().Any(patch =>
                    regionMap.GetRegionId(patch.AnchorCell.X, patch.AnchorCell.Y) == region.Id &&
                    GetSquaredDistance(patch.AnchorCell, region.CenterTile) <=
                    Square(MaximumOilDistanceInTiles)))
            {
                continue;
            }

            if (FindRegionOilAnchor(map, regionMap, region, reaches) is Point anchor &&
                TryAddOilPatch(
                    map,
                    ToWorldPosition(anchor),
                    OilPatchSpriteId,
                    sourceKey,
                    "generated-oil",
                    out _))
            {
                generatedOilCount++;
            }
            else
            {
                unsuppliedRegionCount++;
            }
        }

        return (generatedOilCount, unsuppliedRegionCount);
    }

    /// <summary>
    /// Finds the valid oil anchor in one region whose distance to the region center comes closest
    /// to the preferred oil distance.
    /// </summary>
    /// <param name="map">The level map the oil would be added to.</param>
    /// <param name="regionMap">The terrain regions of the map.</param>
    /// <param name="region">The region that needs oil.</param>
    /// <param name="reaches">Where each faction's extractor can drive.</param>
    /// <returns>The oil anchor cell, or null when the region offers no valid oil site.</returns>
    /// <remarks>
    /// The oil keeps the minimum oil distance from the center, so that its construction exclusion
    /// zone leaves the headquarters site near the center free.
    /// </remarks>
    private static Point? FindRegionOilAnchor(
        GameMap map,
        RegionMap regionMap,
        TerrainRegion region,
        ExtractorReach[] reaches)
    {
        Point center = region.CenterTile;
        IEnumerable<Point> candidates = GetRegionTilesAround(
                regionMap,
                region,
                MaximumOilDistanceInTiles)
            .Where(anchor =>
                GetSquaredDistance(anchor, center) >= Square(MinimumOilDistanceInTiles))
            .OrderBy(anchor => Math.Abs(
                GetSquaredDistance(anchor, center) - Square(PreferredOilDistanceInTiles)));
        foreach (Point anchor in candidates)
        {
            if (AreConnected(reaches, center, anchor) && CanPlaceOilPatch(map, anchor, out _))
            {
                return anchor;
            }
        }

        return null;
    }

    /// <summary>
    /// Places one start in each of the largest regions that can host a complete start.
    /// </summary>
    /// <param name="map">The level map with all oil sources in place.</param>
    /// <param name="regionMap">The terrain regions of the map.</param>
    /// <param name="navigationMap">The movement rules of the map.</param>
    /// <param name="reaches">Where each faction's extractor starts and where it can drive.</param>
    /// <param name="diagnostics">Receives the counters of the search.</param>
    /// <param name="cancellationToken">Aborts planning that is no longer needed.</param>
    /// <returns>The eight starts, or null when fewer regions can host one.</returns>
    private static IReadOnlyList<Point>? FindStartPositions(
        GameMap map,
        RegionMap regionMap,
        UnitNavigationMap navigationMap,
        ExtractorReach[] reaches,
        out StartSearchDiagnostics diagnostics,
        CancellationToken cancellationToken)
    {
        var placementRules = new BuildingPlacementRules(map);
        Point[] oilAnchors = map.Entities.OfType<OilPatch>()
            .Select(patch => patch.AnchorCell)
            .ToArray();
        var starts = new List<Point>(RequiredPlayerCount);
        var placementFailures = new Dictionary<StartPlacementRejection, int>();
        int regionsWithoutOilCount = 0;
        int checkedTileCount = 0;
        TerrainRegion[] regionsBySize = regionMap.Regions
            .OrderByDescending(candidate => candidate.TileCount)
            .ThenBy(candidate => candidate.Id)
            .ToArray();
        foreach (TerrainRegion region in regionsBySize)
        {
            if (starts.Count == RequiredPlayerCount)
            {
                break;
            }

            cancellationToken.ThrowIfCancellationRequested();
            Point[] regionOil = oilAnchors
                .Where(anchor => regionMap.GetRegionId(anchor.X, anchor.Y) == region.Id)
                .ToArray();
            if (regionOil.Length == 0)
            {
                regionsWithoutOilCount++;
                continue;
            }

            IEnumerable<Point> candidates = GetRegionTilesAround(
                    regionMap,
                    region,
                    MaximumStartOffsetInTiles)
                .OrderBy(position => GetSquaredDistance(position, region.CenterTile));
            foreach (Point position in candidates)
            {
                checkedTileCount++;
                if (TryAcceptStart(
                        map,
                        navigationMap,
                        placementRules,
                        reaches,
                        regionOil,
                        starts,
                        position,
                        out StartPlacementRejection rejection))
                {
                    starts.Add(position);
                    break;
                }

                Increment(placementFailures, rejection);
            }
        }

        diagnostics = new StartSearchDiagnostics(
            regionMap.Regions.Count,
            starts.Count,
            regionsWithoutOilCount,
            checkedTileCount,
            placementFailures);
        return starts.Count == RequiredPlayerCount ? starts : null;
    }

    /// <summary>
    /// Checks one start tile against the other starts, the faction rules, and the region's oil.
    /// </summary>
    /// <param name="map">The level map with all oil sources in place.</param>
    /// <param name="navigationMap">The movement rules of the map.</param>
    /// <param name="placementRules">The building placement rules of the map.</param>
    /// <param name="reaches">Where each faction's extractor starts and where it can drive.</param>
    /// <param name="regionOil">The oil anchors inside the start's region.</param>
    /// <param name="starts">The starts already placed in larger regions.</param>
    /// <param name="position">The prospective start tile.</param>
    /// <param name="rejection">Receives the first rule the tile breaks.</param>
    /// <returns>Whether the tile is a valid start.</returns>
    private static bool TryAcceptStart(
        GameMap map,
        UnitNavigationMap navigationMap,
        BuildingPlacementRules placementRules,
        ExtractorReach[] reaches,
        IReadOnlyList<Point> regionOil,
        IReadOnlyList<Point> starts,
        Point position,
        out StartPlacementRejection rejection)
    {
        if (starts.Any(existing =>
                GetSquaredDistance(existing, position) < Square(MinimumStartSeparationInTiles)))
        {
            rejection = new StartPlacementRejection(StartPlacementFailure.TooCloseToStart);
            return false;
        }

        if (!IsValidStart(map, navigationMap, placementRules, position, out rejection))
        {
            return false;
        }

        if (!regionOil.Any(oil =>
                GetSquaredDistance(position, oil) >= Square(MinimumOilDistanceInTiles) &&
                GetSquaredDistance(position, oil) <= Square(MaximumOilDistanceInTiles) &&
                SharesOilComponent(reaches, position, oil)))
        {
            rejection = new StartPlacementRejection(StartPlacementFailure.OilUnreachable);
            return false;
        }

        rejection = StartPlacementRejection.None;
        return true;
    }

    /// <summary>
    /// Checks borders, starting-unit footprints, and headquarters deployment for every faction.
    /// </summary>
    private static bool IsValidStart(
        GameMap map,
        UnitNavigationMap navigationMap,
        BuildingPlacementRules placementRules,
        Point position,
        out StartPlacementRejection rejection)
    {
        if (position.X < HiddenBorderInTiles || position.Y < HiddenBorderInTiles ||
            position.X >= map.WidthInTiles - HiddenBorderInTiles ||
            position.Y >= map.HeightInTiles - HiddenBorderInTiles)
        {
            rejection = new StartPlacementRejection(StartPlacementFailure.HiddenBorder);
            return false;
        }

        foreach (FactionStartRequirements requirements in FactionRequirements)
        {
            foreach (StartingForceMember member in requirements.StartingForce)
            {
                var cell = new Point(
                    position.X + member.OffsetXInTiles,
                    position.Y + member.OffsetYInTiles);
                if (!navigationMap.IsCellPassable(
                        UnitDefinitionCatalog.Get(member.DefinitionId),
                        cell))
                {
                    rejection = new StartPlacementRejection(
                        StartPlacementFailure.StartingForceBlocked,
                        requirements.Faction);
                    return false;
                }
            }

            FixedVector2 worldPosition = ToWorldPosition(position);
            BuildingDefinition headquarters = requirements.Headquarters;
            if (!placementRules.CanPlace(headquarters, worldPosition, ignoredEntity: null) ||
                !placementRules.TryGetFootprintBounds(
                    headquarters,
                    worldPosition,
                    out _))
            {
                rejection = new StartPlacementRejection(
                    StartPlacementFailure.HeadquartersBlocked,
                    requirements.Faction);
                return false;
            }
        }

        rejection = StartPlacementRejection.None;
        return true;
    }

    /// <summary>
    /// Gets the tiles of one region within a radius around its center.
    /// </summary>
    /// <param name="regionMap">The terrain regions of the map.</param>
    /// <param name="region">The region whose tiles are collected.</param>
    /// <param name="radiusInTiles">The largest Euclidean distance from the region center.</param>
    /// <returns>The region tiles in row-major order.</returns>
    private static List<Point> GetRegionTilesAround(
        RegionMap regionMap,
        TerrainRegion region,
        int radiusInTiles)
    {
        Point center = region.CenterTile;
        int lastRow = Math.Min(regionMap.HeightInTiles - 1, center.Y + radiusInTiles);
        int lastColumn = Math.Min(regionMap.WidthInTiles - 1, center.X + radiusInTiles);
        var tiles = new List<Point>();
        for (int row = Math.Max(0, center.Y - radiusInTiles); row <= lastRow; row++)
        {
            for (int column = Math.Max(0, center.X - radiusInTiles); column <= lastColumn; column++)
            {
                var tile = new Point(column, row);
                if (regionMap.GetRegionId(column, row) == region.Id &&
                    GetSquaredDistance(tile, center) <= Square(radiusInTiles))
                {
                    tiles.Add(tile);
                }
            }
        }

        return tiles;
    }

    /// <summary>
    /// Creates connected-component labels for one unit definition.
    /// </summary>
    private static ComponentMap BuildComponents(
        UnitNavigationMap navigationMap,
        UnitDefinition definition,
        CancellationToken cancellationToken)
    {
        var result = new ComponentMap(
            navigationMap.WidthInTiles,
            navigationMap.HeightInTiles);
        int component = 0;
        for (int row = 0; row < navigationMap.HeightInTiles; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int column = 0; column < navigationMap.WidthInTiles; column++)
            {
                var start = new Point(column, row);
                if (result[start] >= 0 || !navigationMap.IsCellPassable(definition, start))
                {
                    continue;
                }

                result[start] = component;
                var queue = new Queue<Point>();
                queue.Enqueue(start);
                while (queue.TryDequeue(out Point current))
                {
                    foreach (Point direction in NavigationDirections)
                    {
                        var next = new Point(
                            current.X + direction.X,
                            current.Y + direction.Y);
                        if (!result.IsInside(next) || result[next] >= 0 ||
                            !navigationMap.CanTraverse(definition, current, next))
                        {
                            continue;
                        }

                        result[next] = component;
                        queue.Enqueue(next);
                    }
                }

                component++;
            }
        }

        return result;
    }

    /// <summary>
    /// Gets whether every faction's extractor can drive between two tiles.
    /// </summary>
    /// <param name="reaches">Where each faction's extractor can drive.</param>
    /// <param name="first">The first tile.</param>
    /// <param name="second">The second tile.</param>
    /// <returns>Whether both tiles share one passable component for every faction.</returns>
    private static bool AreConnected(ExtractorReach[] reaches, Point first, Point second)
    {
        foreach (ExtractorReach reach in reaches)
        {
            int component = reach.Components[first];
            if (component < 0 || component != reach.Components[second])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Gets whether every faction's extractor reaches one oil source from where it starts.
    /// </summary>
    /// <param name="reaches">Where each faction's extractor starts and where it can drive.</param>
    /// <param name="start">The prospective start position in tiles.</param>
    /// <param name="oil">The anchor cell of the oil source.</param>
    /// <returns>Whether each faction's drill cell and the oil share a passable component.</returns>
    /// <remarks>
    /// A faction is asked about its own extractor on its own formation offset, so a faction whose
    /// extractor crosses different terrain, or starts somewhere else in the formation, is judged
    /// by its own reach rather than by another faction's.
    /// </remarks>
    private static bool SharesOilComponent(ExtractorReach[] reaches, Point start, Point oil)
    {
        foreach (ExtractorReach reach in reaches)
        {
            int drillComponent = reach.Components[new Point(
                start.X + reach.StartOffset.X,
                start.Y + reach.StartOffset.Y)];
            if (drillComponent < 0 || drillComponent != reach.Components[oil])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Creates the detailed rejection message for an unsuccessful start-position search.
    /// </summary>
    private static string DescribeStartFailure(StartSearchDiagnostics diagnostics) =>
        $"only {diagnostics.PlacedStartCount} of {RequiredPlayerCount} starts could be placed " +
        $"in distinct terrain regions; regions: {diagnostics.RegionCount}, without oil: " +
        $"{diagnostics.RegionsWithoutOilCount}; start tiles checked: " +
        $"{diagnostics.CheckedTileCount}; start rejections" +
        FormatStartFailures(diagnostics.PlacementFailures);

    /// <summary>Formats oil-placement rejection counters for a log message.</summary>
    private static string FormatOilFailures(
        IReadOnlyDictionary<OilPlacementRejection, int> failures) =>
        $" [outside map: {GetOilCount(failures, OilPlacementFailure.OutsideMap)}, " +
        $"overlapping oil: {GetOilCount(failures, OilPlacementFailure.OverlapsOilPatch)}" +
        string.Concat(FactionRequirements.Select(requirements =>
            $", {requirements.Faction} extractor blocked: " +
            GetOilCount(
                failures,
                OilPlacementFailure.ExtractorBlocked,
                requirements.Faction))) +
        "]";

    /// <summary>Formats start-placement rejection counters for a log message.</summary>
    private static string FormatStartFailures(
        IReadOnlyDictionary<StartPlacementRejection, int> failures) =>
        $" [closer than {MinimumStartSeparationInTiles} tiles to another start: " +
        $"{GetStartCount(failures, StartPlacementFailure.TooCloseToStart)}, " +
        $"hidden border: {GetStartCount(failures, StartPlacementFailure.HiddenBorder)}, " +
        "starting force blocked (" +
        FormatByFaction(failures, StartPlacementFailure.StartingForceBlocked) +
        "), headquarters blocked (" +
        FormatByFaction(failures, StartPlacementFailure.HeadquartersBlocked) +
        $"), no reachable region oil within {MinimumOilDistanceInTiles}-" +
        $"{MaximumOilDistanceInTiles} tiles: " +
        $"{GetStartCount(failures, StartPlacementFailure.OilUnreachable)}]";

    /// <summary>Lists one faction-specific start rejection counter for every faction.</summary>
    private static string FormatByFaction(
        IReadOnlyDictionary<StartPlacementRejection, int> failures,
        StartPlacementFailure failure) =>
        string.Join(", ", FactionRequirements.Select(requirements =>
            $"{requirements.Faction}: " +
            GetStartCount(failures, failure, requirements.Faction)));

    /// <summary>Gets one oil-placement counter or zero when the rejection has not occurred.</summary>
    private static int GetOilCount(
        IReadOnlyDictionary<OilPlacementRejection, int> failures,
        OilPlacementFailure failure,
        GameSpriteFaction faction = GameSpriteFaction.None) =>
        GetCount(failures, new OilPlacementRejection(failure, faction));

    /// <summary>Gets one start-placement counter or zero when the rejection has not occurred.</summary>
    private static int GetStartCount(
        IReadOnlyDictionary<StartPlacementRejection, int> failures,
        StartPlacementFailure failure,
        GameSpriteFaction faction = GameSpriteFaction.None) =>
        GetCount(failures, new StartPlacementRejection(failure, faction));

    /// <summary>Increments one diagnostic rejection counter.</summary>
    private static void Increment<T>(Dictionary<T, int> counters, T key)
        where T : notnull => counters[key] = GetCount(counters, key) + 1;

    /// <summary>Gets one diagnostic counter or zero when it has not occurred.</summary>
    private static int GetCount<T>(IReadOnlyDictionary<T, int> counters, T key)
        where T : notnull => counters.TryGetValue(key, out int count) ? count : 0;

    /// <summary>
    /// Calculates squared Euclidean tile distance.
    /// </summary>
    private static long GetSquaredDistance(Point first, Point second) =>
        Square((long)first.X - second.X) + Square((long)first.Y - second.Y);

    /// <summary>
    /// Converts one map-tile anchor to world pixels.
    /// </summary>
    private static FixedVector2 ToWorldPosition(Point point) => FixedVector2.FromPixels(
        checked(point.X * MapTile.WidthInPixels),
        checked(point.Y * MapTile.HeightInPixels));

    /// <summary>
    /// Squares one integer without narrowing it.
    /// </summary>
    private static long Square(long value) => value * value;

    /// <summary>
    /// Describes what one playable faction needs from a start position and its oil source.
    /// </summary>
    /// <param name="Faction">The playable faction.</param>
    /// <param name="Headquarters">The building the faction's mobile headquarters deploys into.</param>
    /// <param name="Extractor">The drillrig the faction's mobile extractor deploys into.</param>
    /// <param name="ExtractorVehicle">The extractor itself, whose terrain decides reachability.</param>
    /// <param name="StartingForce">The formation the faction starts a multiplayer match with.</param>
    /// <param name="ExtractorOffset">The formation tile the extractor starts on.</param>
    private sealed record FactionStartRequirements(
        GameSpriteFaction Faction,
        BuildingDefinition Headquarters,
        BuildingDefinition Extractor,
        UnitDefinition ExtractorVehicle,
        IReadOnlyList<StartingForceMember> StartingForce,
        Point ExtractorOffset);

    /// <summary>Pairs one faction's extractor start offset with the ground it can cover.</summary>
    /// <param name="StartOffset">The formation tile that faction's extractor starts on.</param>
    /// <param name="Components">The navigation components that extractor can drive within.</param>
    private readonly record struct ExtractorReach(Point StartOffset, ComponentMap Components);

    /// <summary>Identifies which rule one oil patch breaks.</summary>
    private enum OilPlacementFailure
    {
        None,
        OutsideMap,
        OverlapsOilPatch,
        ExtractorBlocked,
    }

    /// <summary>Identifies which rule one prospective start position breaks.</summary>
    private enum StartPlacementFailure
    {
        None,
        TooCloseToStart,
        HiddenBorder,
        StartingForceBlocked,
        HeadquartersBlocked,
        OilUnreachable,
    }

    /// <summary>Names one oil-placement rejection and the faction it belongs to.</summary>
    /// <param name="Failure">The rule the anchor broke.</param>
    /// <param name="Faction">The faction whose extractor is blocked, none for the shared rules.</param>
    private readonly record struct OilPlacementRejection(
        OilPlacementFailure Failure,
        GameSpriteFaction Faction = GameSpriteFaction.None)
    {
        /// <summary>Gets the rejection that stands for a usable anchor.</summary>
        internal static OilPlacementRejection None => new(OilPlacementFailure.None);
    }

    /// <summary>Names one start-placement rejection and the faction it belongs to.</summary>
    /// <param name="Failure">The rule the position broke.</param>
    /// <param name="Faction">The faction the position fails, none for the shared rules.</param>
    private readonly record struct StartPlacementRejection(
        StartPlacementFailure Failure,
        GameSpriteFaction Faction = GameSpriteFaction.None)
    {
        /// <summary>Gets the rejection that stands for a usable start position.</summary>
        internal static StartPlacementRejection None => new(StartPlacementFailure.None);
    }

    /// <summary>Summarizes one start search over the terrain regions.</summary>
    /// <param name="RegionCount">The number of terrain regions.</param>
    /// <param name="PlacedStartCount">The number of starts that could be placed.</param>
    /// <param name="RegionsWithoutOilCount">The searched regions that contain no oil source.</param>
    /// <param name="CheckedTileCount">The number of checked start tiles.</param>
    /// <param name="PlacementFailures">The rejection counters of the checked start tiles.</param>
    private readonly record struct StartSearchDiagnostics(
        int RegionCount,
        int PlacedStartCount,
        int RegionsWithoutOilCount,
        int CheckedTileCount,
        IReadOnlyDictionary<StartPlacementRejection, int> PlacementFailures);

    /// <summary>Stores connected-component labels in row-major coordinates.</summary>
    private sealed class ComponentMap
    {
        private readonly int[,] _components;

        /// <summary>Creates an initially unlabeled component map.</summary>
        internal ComponentMap(int width, int height)
        {
            _components = new int[width, height];
            for (int row = 0; row < height; row++)
            {
                for (int column = 0; column < width; column++)
                {
                    _components[column, row] = -1;
                }
            }
        }

        /// <summary>Gets or sets one component label.</summary>
        internal int this[Point point]
        {
            get => _components[point.X, point.Y];
            set => _components[point.X, point.Y] = value;
        }

        /// <summary>Gets whether a point lies within the component map.</summary>
        internal bool IsInside(Point point) =>
            (uint)point.X < (uint)_components.GetLength(0) &&
            (uint)point.Y < (uint)_components.GetLength(1);
    }
}
