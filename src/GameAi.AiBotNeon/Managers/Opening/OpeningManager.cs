using GameAi.AiBotNeon.Placement;
using GameCoreLib.Actions;
/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.BuildingPlacement.CampLayout;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameAi.BuildingPlacement.Oil;
using GameAi.BuildingPlacement.Opening;
using GameAi.TerrainAnalysis;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Enums;
using GameCoreLib.Map.Analysis;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotNeon.Managers.Opening;

/// <summary>Chooses the first camp site and deploys only the starting headquarters and oil extractor.</summary>
/// <remarks>
/// Uses the same site selection, clearance and deployment helpers as Argon. Completion requires both
/// buildings to be operational and remains permanent, even if either building is later lost.
/// </remarks>
/// <param name="randomSeed">The seed choosing among similarly rated headquarters sites.</param>
public sealed partial class OpeningManager(int randomSeed, PlacementController? placement = null) : GameManager
{
    public PlacementController? Placement => placement;
    private int _nextSiteTick;
    private string? _siteDiagnostics;
    private string? _initialSiteDiagnostics;
    private CampBuildingSet? _buildings;
    private readonly HeadquartersDeployment _headquarters = new();
    private readonly BuildingSiteClearance _extractorClearance = new();
    private readonly OilExtractorDeployment _oilExtractor = new();

    /// <summary>Gets the selected camp site, or null when no site passed the selection rules.</summary>
    public HeadquartersSite? Site { get; private set; }

    /// <summary>Gets the copied terrain regions used by the shared camp placement planner.</summary>
    public RegionMap? Regions { get; private set; }

    /// <summary>Gets the oil-source safety ratings relative to the selected camp.</summary>
    public IReadOnlyDictionary<Guid, OilPatchSafety> OilSafety { get; private set; } =
        new Dictionary<Guid, OilPatchSafety>();

    /// <summary>Gets the own units currently being moved off the headquarters footprint.</summary>
    public IReadOnlyCollection<Guid> UnitsClearingHeadquartersSite => _headquarters.ClearedUnits.Concat(_extractorClearance.ClearingUnitIds).Distinct().ToArray();

    /// <summary>Gets whether both starting buildings became operational; once true, it remains true.</summary>
    public bool IsCompleted { get; private set; }

    /// <summary>Allows replacement production after losing the starting extractor, once the headquarters can fund and produce prerequisites.</summary>
    public bool CanRunEconomy(AiWorldView world)
    {
        ArgumentNullException.ThrowIfNull(world);
        var buildings = _buildings ??= CampBuildingSet.Resolve(world.Faction);
        return IsCompleted || world.OwnStructureObservations.Any(building =>
            building.DefinitionId == buildings.HeadquartersDefinitionId && building.State == StructureState.Operational) &&
            !world.OwnStructureObservations.Any(building => building.DefinitionId == buildings.OilExtractorDefinitionId) &&
            !world.OwnUnitObservations.Any(unit => unit.DefinitionId == buildings.MobileOilExtractorDefinitionId);
    }

    /// <inheritdoc/>
    protected override void OnPrepare(AiWorldView world)
    {
        if (_restored)
        {
            _buildings = CampBuildingSet.Resolve(world.Faction);
            var map = PlacementMapSnapshot.Create(world, ignoreFogOfWar: placement is null);
            Regions = RegionMap.Create(map.WidthInTiles, map.HeightInTiles, map.GetTerrain);
            return;
        }
        if (IsCompleted) return;
        _buildings = CampBuildingSet.Resolve(world.Faction);
        CompleteWhenOperational(world, _buildings);
        PrepareSite(world, _buildings);
    }

    /// <inheritdoc/>
    protected override void OnDecide(AiWorldView world, AiCommandIssuer commands)
    {
        _extractorClearance.BeginDecision(world.CurrentTick);
        if (IsCompleted)
        {
            return;
        }

        CampBuildingSet buildings = _buildings ??= CampBuildingSet.Resolve(world.Faction);
        if (CompleteWhenOperational(world, buildings))
        {
            return;
        }

        if (placement is not null && Site is null &&
            world.OwnStructureObservations.Any(building => building.DefinitionId == buildings.HeadquartersDefinitionId) &&
            world.OwnUnitObservations.FirstOrDefault(unit => unit.DefinitionId == buildings.MobileOilExtractorDefinitionId) is { } trapped)
        {
            Point start = AiGeometry.GetCell(trapped.Position);
            if (world.Spatial.FindPathCosts(trapped.DefinitionId, start, 0).GetCost(start) is null)
            {
                // Some deployed starts overlap the extractor's navigation footprint with the headquarters.
                // The engine can walk out of that footprint; a normal path search cannot start inside it.
                var exit = ExistingCampBuildings.FindTrafficReach(world.Spatial, trapped.DefinitionId, start);
                if (exit.GetCost(exit.Start) is not null && trapped.Destination != AiGeometry.GetPosition(exit.Start))
                {
                    var result = commands.Move(trapped.Id, AiGeometry.GetPosition(exit.Start));
                    world.Decisions.Record(Name, "ClearDeploymentOrigin", "leave an occupied initial navigation footprint",
                        trapped.Id, values: new Dictionary<string, object?> { ["accepted"] = result.Accepted, ["destination"] = exit.Start });
                }
                return;
            }
        }

        if (placement is not null && Site is null && world.CurrentTick >= _nextSiteTick)
        {
            PrepareSite(world, buildings);
            _nextSiteTick = world.CurrentTick + 160;
        }
        if (placement is not null && Site is null) return;
        OpeningInventory inventory = OpeningInventory.Take(world, buildings);
        // The extractor leaves the headquarters footprint by driving to its source, not by clearance orders.
        if (inventory.OilExtractor is null && inventory.MobileOilExtractor is { } extractor)
        {
            if (placement is null) _oilExtractor.Update(world, commands, buildings, extractor, Site, OilSafety);
            else if (!extractor.IsLeavingProducer &&
                world.VisibleOilPatchObservations.Any(patch => patch.Id == Site!.OilPatchId && !patch.IsOccupied && !patch.IsBurning && patch.OilContent > 0))
            {
                _extractorClearance.BeginDecision(world.CurrentTick);
                var bounds = BuildingSiteChecker.GetBounds(buildings.OilExtractorDefinitionId, Site!.OilExtractorAnchor);
                bounds.Inflate(1, 1);
                _extractorClearance.Clear(world, commands, bounds, world.OwnUnitObservations
                    .Where(unit => AiDeployableVehicles.IsMobileHeadquarters(unit.DefinitionId) || AiDeployableVehicles.IsMobileOilExtractor(unit.DefinitionId))
                    .Select(unit => unit.Id).ToHashSet());
                _extractorClearance.PruneOrders();
                if (extractor.PendingActionKind != UnitActionKind.DeployOilExtractor)
                    commands.DeployOilExtractor(extractor.Id, Site.OilPatchId);
            }
        }

        if (inventory.Headquarters is null && inventory.MobileHeadquarters is { } headquarters)
        {
            _headquarters.Update(world, commands, buildings, inventory,
                Site?.HeadquartersAnchor ?? AiGeometry.GetTile(headquarters.Position),
                recoverySelector: placement is null ? null : anchors => placement.Recovery(world, anchors, Site!.HeadquartersAnchor));
        }
    }

    /// <summary>Marks the opening complete only after both buildings are observed operational.</summary>
    /// <param name="world">The current world view.</param>
    /// <param name="buildings">The faction's camp building definitions.</param>
    /// <returns>Whether the opening is complete.</returns>
    private bool CompleteWhenOperational(AiWorldView world, CampBuildingSet buildings)
    {
        bool headquartersReady = world.OwnStructureObservations.Any(structure =>
            structure.DefinitionId == buildings.HeadquartersDefinitionId &&
            structure.HitPoints > 0 && structure.State == StructureState.Operational);
        bool extractorReady = world.OwnStructureObservations.Any(structure =>
            structure.DefinitionId == buildings.OilExtractorDefinitionId &&
            structure.HitPoints > 0 && structure.State == StructureState.Operational);
        if (!headquartersReady || !extractorReady)
        {
            return false;
        }

        IsCompleted = true;
        world.Decisions.Record(Name, "OpeningComplete", "headquarters and first oil extractor are operational");
        return true;
    }

    /// <summary>Uses Argon's site-selection inputs and oil-source ratings, adopting an existing camp if present.</summary>
    /// <param name="world">The world view borrowed for preparation.</param>
    /// <param name="buildings">The faction's camp building definitions.</param>
    private void PrepareSite(AiWorldView world, CampBuildingSet buildings)
    {
        HeadquartersSiteOptions options = HeadquartersSiteOptions.Default;
        AiSpatialQueries spatial = world.CreateSpatialQueries(ignoreFogOfWar: placement is null);
        IReadOnlyDictionary<int, Point> existing = ExistingCampBuildings.Find(
            world.OwnStructureObservations, buildings, options.ConnectivityRadiusInTiles);
        AiPathCostMap travelCosts;
        if (existing.TryGetValue(buildings.HeadquartersDefinitionId, out Point headquarters))
        {
            travelCosts = ExistingCampBuildings.FindTrafficReach(spatial,
                buildings.MobileHeadquartersDefinitionId, headquarters);
        }
        else if (world.OwnUnitObservations.FirstOrDefault(unit =>
                     AiDeployableVehicles.IsMobileHeadquarters(unit.DefinitionId)) is { } vehicle)
        {
            travelCosts = spatial.FindPathCosts(buildings.MobileHeadquartersDefinitionId,
                AiGeometry.GetCell(vehicle.Position), int.MaxValue);
        }
        else
        {
            Site = null;
            OilSafety = new Dictionary<Guid, OilPatchSafety>();
            world.Decisions.Record(Name, "SelectSite", "no headquarters and no mobile headquarters");
            return;
        }

        PlacementMapSnapshot map = PlacementMapSnapshot.Create(world, ignoreFogOfWar: placement is null);
        RegionMap regions = RegionMap.Create(map.WidthInTiles, map.HeightInTiles, map.GetTerrain);
        Regions = regions;
        IReadOnlyList<TerrainRegionEvaluation> evaluations = TerrainRegionEvaluator.Evaluate(regions);
        /// <summary>Uses the same legality and lane probe for each source in the neural shortlist.</summary>
        HeadquartersSiteSelector CreateSelector(IReadOnlyList<AiOilPatchObservation> patches) => new(spatial, map.GetTerrain, regions, evaluations,
            patches, buildings, travelCosts, options, randomSeed, existing,
            enemyUnits: world.VisibleEnemyUnitObservations,
            enemyStructures: world.VisibleEnemyStructureObservations,
            extractorReach: placement is not null && world.OwnUnitObservations.FirstOrDefault(unit =>
                unit.DefinitionId == buildings.MobileOilExtractorDefinitionId) is { } mobileExtractor
                ? spatial.FindPathCosts(mobileExtractor.DefinitionId, AiGeometry.GetCell(mobileExtractor.Position), int.MaxValue) : null,
            minimumCandidates: placement is null ? 1 : 4);
        var selector = CreateSelector(map.OilPatches);
        if (placement is null) Site = selector.Select().Selected;
        else
        {
            var sites = new List<HeadquartersSite>();
            var diagnostics = new List<string>();
            foreach (var patch in map.OilPatches.Where(patch => !patch.IsBurning && patch.OilContent > 0 &&
                (!patch.IsOccupied || existing.ContainsKey(buildings.OilExtractorDefinitionId)))
                .OrderBy(patch => travelCosts.GetCost(AiGeometry.GetTile(patch.Position)) ?? int.MaxValue).ThenBy(patch => patch.Id).Take(2))
            {
                var selection = selector.SelectSource(patch.Id);
                var candidates = selection.Candidates;
                diagnostics.Add($"{patch.Id}: pairs={selection.PairCheckCount}, probes={selection.LayoutProbeCount}, candidates={candidates.Count}, rejections={string.Join(',', selection.Rejections.Select(rejection => rejection.Failure).Distinct())}");
                sites.AddRange(candidates.Take(4));

            }
            _siteDiagnostics = string.Join("; ", diagnostics);
            _initialSiteDiagnostics ??= _siteDiagnostics;
            Site = placement.Opening(world, sites);
        }
        OilSafety = Site is { } site ? selector.RateOilSources(site) : new Dictionary<Guid, OilPatchSafety>();
        RecordSite(world, existing.Count > 0);
    }

    /// <summary>Explains the selected site or the fallback to the starting position.</summary>
    /// <param name="world">The current world view.</param>
    /// <param name="hasExistingCamp">Whether the selection adopted buildings already standing.</param>
    private void RecordSite(AiWorldView world, bool hasExistingCamp)
    {
        if (Site is not { } site)
        {
            world.Decisions.Record(Name, "SelectSite", "no site passed the selection rules; use deployment fallback");
            return;
        }

        world.Decisions.Record(Name, "SelectSite",
            hasExistingCamp ? "best site around the existing camp" : "best rated site",
            site.OilPatchId, values: new Dictionary<string, object?>
            {
                ["headquarters"] = site.HeadquartersAnchor,
                ["oilExtractor"] = site.OilExtractorAnchor,
                ["powerStation"] = site.PowerStationAnchor,
                ["total"] = site.Rating.Total,
                ["travelDistance"] = site.TravelDistanceInTiles,
                ["tankerDistance"] = site.TankerDistanceInTiles,
            });
    }

    /// <inheritdoc/>
    internal override void DescribeState(ICollection<AiStateEntry> entries)
    {
        entries.Add(new(Name, "Opening", new Dictionary<string, object?>
        {
            ["completed"] = IsCompleted,
            ["siteSearch"] = _siteDiagnostics,
            ["initialSiteSearch"] = _initialSiteDiagnostics,
            ["placementDecisions"] = placement?.Decisions,
            ["placementAlternatives"] = placement?.AlternativeDecisions,
            ["headquarters"] = Site?.HeadquartersAnchor,
            ["deploymentAnchor"] = _headquarters.Anchor,
            ["oilSource"] = _oilExtractor.Source ?? Site?.OilPatchId,
            ["clearingUnits"] = UnitsClearingHeadquartersSite.Count,
        }));
    }
}
