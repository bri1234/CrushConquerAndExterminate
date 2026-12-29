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

using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Enums;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.CampLayout;

/// <summary>Finds the anchor a new building of the camp is constructed on.</summary>
/// <remarks>
/// <para>
/// The site selection proved with a trial layout that the core buildings fit around the headquarters: the first
/// power station, the factories, the weapons and the research building, with open tanker routes, free factory
/// doors and open camp entrances. While the headquarters stands on the site's anchor, the first building of each
/// of these definitions goes to its planned anchor. A planned anchor stays reserved for its building while no
/// building of its definition stands and no other building took its room or the apron in front of its door. An
/// anchor lost this way is given up, so that it no longer reserves room or counts in the traffic check.
/// </para>
/// <para>
/// A tower takes the first reserved tower site that the game permits now. The free tower sites stay reserved against
/// every other building, like the reserved planned anchors.
/// </para>
/// <para>
/// Every other building, and a building whose planned anchor or site the game does not permit, takes the anchor
/// closest to the headquarters that the game permits, lies in the camp's region away from chokepoints and keeps
/// its distance to every other building and reserved site. With the trial layout it must also leave the camp's
/// traffic routes open; only a bounded number of anchors is checked for that.
/// </para>
/// <para>
/// When the camp's region has no such anchor, a first fallback keeps only the chokepoint tiles themselves free and
/// checks a further bounded number of anchors. When that fails as well, the building goes to the nearest
/// position the game permits at all, so that the build order never waits for good. The returned
/// <see cref="CampSiteRule"/> tells both fallbacks apart from the regular sites.
/// </para>
/// <para>
/// Before the last fallback, no building may wall off a free spot beside the vehicle factory, planned anchors and
/// tower sites included, because the game releases the factory's vehicles there.
/// </para>
/// </remarks>
public sealed class CampSiteFinder
{
    /// <summary>The anchors whose traffic routes are checked at most per search.</summary>
    private const int MaximumTrafficChecks = 16;

    /// <summary>The site options the trial layout was made with.</summary>
    private static readonly HeadquartersSiteOptions Options = HeadquartersSiteOptions.Default;

    private readonly AiWorldView _world;
    private readonly CampBuildingSet _camp;
    private readonly RegionMap _regions;
    private readonly Point _headquarters;
    private readonly HeadquartersSite? _site;
    private readonly BuildingSiteChecker _sites;
    private readonly int _regionId;
    private readonly CampLayoutBuilding[] _occupied;
    private readonly CampLayoutBuilding[] _freeTowerSites;
    private readonly bool _allowOwnUnits;

    /// <summary>The footprint size of the vehicle that leaves a factory through the apron in front of its door.</summary>
    private readonly int _trafficSizeInTiles;

    /// <summary>The anchors that failed the traffic check, so that the fallback search does not check them again.</summary>
    private readonly HashSet<Point> _trafficFailures = [];

    /// <summary>Checks the traffic routes, created when first needed.</summary>
    private CampLayoutProbe? _probe;

    /// <summary>The cost of reaching every anchor with a tanker from the headquarters, measured with the probe.</summary>
    private AiPathCostMap? _tankerReach;

    /// <summary>Whether the camp search keeps only anchors whose dock vehicles reach.</summary>
    private bool _requiresReachableDock;

    /// <summary>Creates a finder for one decision.</summary>
    /// <param name="world">The current world view.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="regions">The terrain regions of the map.</param>
    /// <param name="headquarters">The anchor of the standing headquarters.</param>
    /// <param name="site">The chosen site, or null when the headquarters does not stand on its anchor.</param>
    /// <param name="occupied">The own structures and the sites already given out in this decision.</param>
    /// <param name="towerSites">The tower sites of the site's camp, used only with the site.</param>
    private CampSiteFinder(AiWorldView world, CampBuildingSet camp, RegionMap regions, Point headquarters,
        HeadquartersSite? site, CampLayoutBuilding[] occupied, IReadOnlyList<CampLayoutBuilding> towerSites,
        bool allowOwnUnits)
    {
        _freeTowerSites = site is null
            ? []
            : [.. towerSites.Where(tower => occupied.All(building => building.Anchor != tower.Anchor))];
        _world = world;
        _allowOwnUnits = allowOwnUnits;
        _camp = camp;
        _regions = regions;
        _headquarters = headquarters;
        _site = site;
        _occupied = occupied;
        _sites = new BuildingSiteChecker(world.Spatial, regions, Options.BuildingSpacingInTiles,
            Options.ChokepointClearanceInTiles);
        _regionId = site?.RegionId ?? _sites.GetRegionId(camp.HeadquartersDefinitionId, headquarters, 0);
        _trafficSizeInTiles = UnitDefinitionCatalog.Get(camp.MobileHeadquartersDefinitionId).NavigationSizeInTiles;
    }

    /// <summary>Finds the anchor for one building of the camp.</summary>
    /// <param name="world">The current world view.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="site">The chosen headquarters site, or null when none was found.</param>
    /// <param name="regions">The terrain regions of the map, or null when they are unknown.</param>
    /// <param name="towerSites">The tower sites reserved for the site's camp, in the order towers take them.</param>
    /// <param name="reserved">The sites already given out in this decision.</param>
    /// <param name="definitionId">The building to place.</param>
    /// <param name="allowOwnUnits">Whether own mobile units may be moved away before building.</param>
    /// <param name="requiresReachableDock">
    /// Whether the camp search keeps only anchors whose dock vehicles reach from the headquarters, for a building with
    /// a dock. On MLTI_05 a repair bay stood where no vehicle reached its entrance.
    /// </param>
    /// <returns>
    /// The anchor and the rule that chose it, or null without a standing headquarters or when the game permits no
    /// position.
    /// </returns>
    public static CampSiteChoice? Find(AiWorldView world, CampBuildingSet camp, HeadquartersSite? site,
        RegionMap? regions, IReadOnlyList<CampLayoutBuilding> towerSites, IReadOnlyList<CampLayoutBuilding> reserved,
        int definitionId, bool allowOwnUnits = false, bool requiresReachableDock = false)
    {
        if (FindHeadquarters(world, camp) is not { } headquarters)
        {
            return null;
        }

        if (regions is not null)
        {
            CampSiteFinder finder = Create(world, camp, site, regions, towerSites, reserved, headquarters,
                allowOwnUnits);
            finder._requiresReachableDock = requiresReachableDock;
            if (finder.FindPlannedAnchor(definitionId) is { } planned)
            {
                return new CampSiteChoice(planned, CampSiteRule.PlannedAnchor);
            }

            if (finder.FindTowerSite(definitionId) is { } tower)
            {
                return new CampSiteChoice(tower, CampSiteRule.TowerSite);
            }

            if (finder.Search(definitionId, awayFromChokepoints: true) is { } found)
            {
                return new CampSiteChoice(found, CampSiteRule.CampSearch);
            }

            if (finder.Search(definitionId, awayFromChokepoints: false) is { } relaxed)
            {
                return new CampSiteChoice(relaxed, CampSiteRule.RelaxedSearch);
            }
        }

        return AiBuildingPlacement.FindFreePosition(world.Spatial, definitionId, headquarters.Position, allowOwnUnits) is { } position
            ? new CampSiteChoice(AiGeometry.GetTile(position), CampSiteRule.NearestPermittedPosition)
            : null;
    }

    /// <summary>Offers up to four traffic-checked sites without changing the ordinary shared selection.</summary>
    /// <remarks>Retains planned reservations, spacing and chokepoint preferences; excludes the unchecked last fallback.</remarks>
    public static IReadOnlyList<CampSiteChoice> Shortlist(AiWorldView world, CampBuildingSet camp,
        HeadquartersSite? site, RegionMap? regions, IReadOnlyList<CampLayoutBuilding> reserved,
        int definitionId, bool allowOwnUnits)
    {
        if (regions is null || FindHeadquarters(world, camp) is not { } headquarters) return [];
        var finder = Create(world, camp, site, regions, [], reserved, headquarters, allowOwnUnits);
        finder._requiresReachableDock = true;
        var choices = new List<CampSiteChoice>();
        var excluded = new HashSet<Point>();
        if (finder.FindPlannedAnchor(definitionId) is { } planned && finder.HasReachableDock(definitionId, planned) &&
            finder.GetProbe().ValidateDefenses(finder.TrafficLayout(new(definitionId, planned)), finder._regionId, []))
        {
            choices.Add(new(planned, CampSiteRule.PlannedAnchor));
            excluded.Add(planned);
        }
        for (int i = choices.Count; i < 4; i++)
        {
            Point? next = finder.Search(definitionId, true, excluded);
            if (next is null) break;
            choices.Add(new(next.Value, CampSiteRule.CampSearch));
            excluded.Add(next.Value);
        }
        return choices;
    }

    /// <summary>Finds the reserved tower site that <see cref="Find"/> would give a tower now.</summary>
    /// <param name="world">The current world view.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="site">The chosen headquarters site, or null when none was found.</param>
    /// <param name="regions">The terrain regions of the map.</param>
    /// <param name="towerSites">The tower sites reserved for the site's camp, in the order towers take them.</param>
    /// <param name="definitionId">The tower to place.</param>
    /// <returns>The tower site, or null when a tower would have to go elsewhere.</returns>
    public static Point? FindTowerSite(AiWorldView world, CampBuildingSet camp, HeadquartersSite? site,
        RegionMap regions, IReadOnlyList<CampLayoutBuilding> towerSites, int definitionId) =>
        FindHeadquarters(world, camp) is { } headquarters
            ? Create(world, camp, site, regions, towerSites, [], headquarters, allowOwnUnits: true)
                .FindTowerSite(definitionId)
            : null;

    /// <summary>Gets the operational headquarters the camp is built around.</summary>
    /// <param name="world">The current world view.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <returns>The headquarters with the lowest identifier, or null when none stands.</returns>
    private static AiStructureObservation? FindHeadquarters(AiWorldView world, CampBuildingSet camp) =>
        world.OwnStructureObservations
            .Where(structure => structure.DefinitionId == camp.HeadquartersDefinitionId &&
                structure.State == StructureState.Operational)
            .OrderBy(structure => structure.Id)
            .FirstOrDefault();

    /// <summary>Creates a finder for the standing camp and the sites given out in this decision.</summary>
    /// <param name="world">The current world view.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="site">The chosen headquarters site, or null when none was found.</param>
    /// <param name="regions">The terrain regions of the map.</param>
    /// <param name="towerSites">The tower sites reserved for the site's camp.</param>
    /// <param name="reserved">The sites already given out in this decision.</param>
    /// <param name="headquarters">The operational headquarters.</param>
    /// <param name="allowOwnUnits">Whether own mobile units may be moved away before building.</param>
    /// <returns>The finder.</returns>
    private static CampSiteFinder Create(AiWorldView world, CampBuildingSet camp, HeadquartersSite? site,
        RegionMap regions, IReadOnlyList<CampLayoutBuilding> towerSites, IReadOnlyList<CampLayoutBuilding> reserved,
        AiStructureObservation headquarters, bool allowOwnUnits)
    {
        Point anchor = AiGeometry.GetTile(headquarters.Position);
        CampLayoutBuilding[] occupied =
        [
            .. world.OwnStructureObservations
                .Where(structure => structure.State != StructureState.Destroying)
                .Select(structure => new CampLayoutBuilding(structure.DefinitionId,
                    AiGeometry.GetTile(structure.Position))),
            .. reserved,
        ];
        return new CampSiteFinder(world, camp, regions, anchor,
            site?.HeadquartersAnchor == anchor ? site : null, occupied, towerSites, allowOwnUnits);
    }

    /// <summary>Takes the planned anchor of the first core building when it is usable or can be cleared.</summary>
    /// <param name="definitionId">The building to place.</param>
    /// <returns>The planned anchor, or null.</returns>
    private Point? FindPlannedAnchor(int definitionId)
    {
        if (_site is null || definitionId == _camp.HeadquartersDefinitionId || definitionId == _camp.OilExtractorDefinitionId)
        {
            return null;
        }

        foreach (CampLayoutBuilding planned in _site.Layout.Where(building => building.BuildingDefinitionId == definitionId))
        {
            if (IsReserved(planned) && CanPlace(definitionId, planned.Anchor) &&
                KeepsVehicleReleasesOpen(definitionId, planned.Anchor))
            {
                return planned.Anchor;
            }
        }

        return null;
    }

    /// <summary>Takes the first tower site that is usable or can be cleared.</summary>
    /// <param name="definitionId">The building to place.</param>
    /// <returns>The tower site, or null.</returns>
    private Point? FindTowerSite(int definitionId)
    {
        if (BuildingDefinitionCatalog.Get(definitionId).Family != BuildingFamily.Tower)
        {
            return null;
        }

        foreach (CampLayoutBuilding tower in _freeTowerSites)
        {
            BuildingArea area = BuildingSiteChecker.GetArea(definitionId, tower.Anchor);
            if (!_occupied.Any(other => _sites.AreTooClose(BuildingSiteChecker.GetArea(other.BuildingDefinitionId, other.Anchor), area)) &&
                CanPlace(definitionId, tower.Anchor) && KeepsVehicleReleasesOpen(definitionId, tower.Anchor))
            {
                return tower.Anchor;
            }
        }

        return null;
    }

    /// <summary>Searches the anchor closest to the headquarters that is permitted, spaced and keeps the traffic open.</summary>
    /// <param name="definitionId">The building to place.</param>
    /// <param name="awayFromChokepoints">
    /// Whether the anchor must keep the regular clearance to the chokepoints of the camp's region. The fallback search
    /// keeps only the chokepoint tiles themselves free and skips the anchors whose traffic check already failed.
    /// </param>
    /// <returns>The anchor, or null.</returns>
    /// <remarks>
    /// The fallback stays in the camp's region: without it, a vehicle factory of Helium went in front of the north
    /// entrance of MLTI_02, outside the camp.
    /// </remarks>
    private Point? Search(int definitionId, bool awayFromChokepoints, IReadOnlySet<Point>? excluded = null)
    {
        int clearance = awayFromChokepoints
            ? Options.ChokepointClearanceInTiles
            : Options.FallbackChokepointClearanceInTiles;
        BuildingArea[] areas = _occupied.Concat(_freeTowerSites)
            .Select(building => BuildingSiteChecker.GetArea(building.BuildingDefinitionId, building.Anchor))
            .ToArray();
        CampLayoutBuilding[] planned = [.. ReservedPlannedAnchors(definitionId)];
        int checks = 0;
        foreach (Point anchor in Candidates(definitionId))
        {
            BuildingArea area = BuildingSiteChecker.GetArea(definitionId, anchor);
            if (excluded?.Contains(anchor) == true || _trafficFailures.Contains(anchor) ||
                areas.Any(other => _sites.AreTooClose(other, area)) ||
                !KeepsPlannedAnchorsFree(planned, definitionId, anchor) ||
                _regionId != 0 && _sites.GetRegionId(definitionId, anchor, clearance) != _regionId ||
                !CanPlace(definitionId, anchor) ||
                !KeepsVehicleReleasesOpen(definitionId, anchor) ||
                _requiresReachableDock && !HasReachableDock(definitionId, anchor))
            {
                continue;
            }

            if (_site is not { KeepsEntrancesOpen: true })
            {
                return anchor;
            }

            if (checks++ == MaximumTrafficChecks)
            {
                return null;
            }

            if (GetProbe().ValidateDefenses(TrafficLayout(new CampLayoutBuilding(definitionId, anchor)), _regionId, []))
            {
                return anchor;
            }

            _trafficFailures.Add(anchor);
        }

        return null;
    }

    /// <summary>Describes the camp with one more building for the traffic check.</summary>
    /// <remarks>
    /// The check follows the tanker between the first three buildings of the list: the headquarters, the power
    /// station and the extractor. These are the standing ones, the planned ones while none stands, or the new
    /// building when it is the first power station. The planned anchors still reserved and the free tower sites
    /// follow, reserving their room. A planned anchor that was lost to another building is left out: its blocked
    /// door would otherwise fail every check.
    /// </remarks>
    /// <param name="candidate">The building to add.</param>
    /// <returns>The buildings in the order the traffic check expects.</returns>
    private CampLayoutBuilding[] TrafficLayout(CampLayoutBuilding candidate)
    {
        HeadquartersSite site = _site!;
        CampLayoutBuilding powerStation = FindOccupied(_camp.PowerStationDefinitionId, site.PowerStationAnchor) ??
            (candidate.BuildingDefinitionId == _camp.PowerStationDefinitionId
                ? candidate
                : new CampLayoutBuilding(_camp.PowerStationDefinitionId, site.PowerStationAnchor));
        CampLayoutBuilding extractor = FindOccupied(_camp.OilExtractorDefinitionId, site.OilExtractorAnchor) ??
            new CampLayoutBuilding(_camp.OilExtractorDefinitionId, site.OilExtractorAnchor);
        CampLayoutBuilding[] first = [new(_camp.HeadquartersDefinitionId, _headquarters), powerStation, extractor];
        return [.. first, .. ReservedPlannedAnchors(candidate.BuildingDefinitionId).Concat(_occupied)
            .Concat(_freeTowerSites).Append(candidate).Where(building => !first.Contains(building)).Distinct()];
    }

    /// <summary>Finds a standing or reserved building of one definition, the one on its planned anchor first.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="planned">The planned anchor.</param>
    /// <returns>The building nearest to its planned anchor, or null.</returns>
    private CampLayoutBuilding? FindOccupied(int definitionId, Point planned) =>
        _occupied
            .Where(building => building.BuildingDefinitionId == definitionId)
            .OrderBy(building => BuildingSiteChecker.GetChebyshevDistance(building.Anchor, planned))
            .ThenBy(building => building.Anchor.Y)
            .ThenBy(building => building.Anchor.X)
            .Cast<CampLayoutBuilding?>()
            .FirstOrDefault();

    /// <summary>Lists the planned anchors still reserved for their core buildings, except those of one definition.</summary>
    /// <param name="definitionId">The building to place, whose own planned anchors are not reserved against it.</param>
    /// <returns>The reserved planned anchors, or none without a trial layout.</returns>
    private IEnumerable<CampLayoutBuilding> ReservedPlannedAnchors(int definitionId) =>
        _site is null
            ? []
            : _site.Layout.Where(planned => planned.BuildingDefinitionId != definitionId && IsReserved(planned));

    /// <summary>Gets whether a planned anchor is still reserved for the first building of its definition.</summary>
    /// <param name="planned">The planned building.</param>
    /// <returns>Whether no building of its definition stands and no other building blocks it.</returns>
    /// <remarks>
    /// Only the first building of a definition takes its planned anchor. An anchor whose room or door another building
    /// took can never be used: on MLTI_02 the power station of an expansion stood in front of the planned microbot
    /// factory's door, every traffic check of the camp failed on that door, and the factory went beside the
    /// headquarters, between the headquarters and the first power station.
    /// <para>
    /// A building beside its target, such as that power station, may take a planned anchor on purpose. Keeping the
    /// planned anchors free pushed such power stations away from their extractors and cost income on MLTI_02, while the
    /// building of a lost anchor finds another site of the camp.
    /// </para>
    /// </remarks>
    private bool IsReserved(CampLayoutBuilding planned) =>
        !_occupied.Any(building => building.BuildingDefinitionId == planned.BuildingDefinitionId) &&
        !_occupied.Any(building => Blocks(building, planned));

    /// <summary>Gets whether a building keeps clear of every given planned anchor.</summary>
    /// <param name="planned">The reserved planned anchors.</param>
    /// <param name="definitionId">The building.</param>
    /// <param name="anchor">The building's anchor tile.</param>
    /// <returns>Whether the building blocks none of the planned anchors.</returns>
    private bool KeepsPlannedAnchorsFree(IEnumerable<CampLayoutBuilding> planned, int definitionId, Point anchor)
    {
        var building = new CampLayoutBuilding(definitionId, anchor);
        return !planned.Any(reserved => Blocks(building, reserved));
    }

    /// <summary>Gets whether a building takes the room of a planned building or stands in front of its door.</summary>
    /// <param name="building">The standing or new building.</param>
    /// <param name="planned">The planned building.</param>
    /// <returns>Whether both lie too close, or the building covers the apron of the planned factory.</returns>
    private bool Blocks(CampLayoutBuilding building, CampLayoutBuilding planned)
    {
        BuildingArea area = BuildingSiteChecker.GetArea(building.BuildingDefinitionId, building.Anchor);
        return _sites.AreTooClose(BuildingSiteChecker.GetArea(planned.BuildingDefinitionId, planned.Anchor), area) ||
            IsFactory(planned.BuildingDefinitionId) &&
            CampLayoutAccess.GetApron(planned, _trafficSizeInTiles).Area.Intersects(area.Occupied);
    }

    /// <summary>Gets whether a building is one of the camp's unit-producing factories.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <returns>Whether the building is a factory.</returns>
    private bool IsFactory(int definitionId) =>
        definitionId == _camp.VehicleFactoryDefinitionId || definitionId == _camp.InfantryFactoryDefinitionId;

    /// <summary>Lists the anchors around the headquarters, closest first.</summary>
    /// <param name="definitionId">The building to place.</param>
    /// <returns>The anchors within the traffic check's radius, ordered by the distance of the footprint centers.</returns>
    private IEnumerable<Point> Candidates(int definitionId)
    {
        Rectangle headquarters = BuildingSiteChecker.GetBounds(_camp.HeadquartersDefinitionId, _headquarters);
        int radius = Options.ConnectivityRadiusInTiles;
        var candidates = new List<(Point Anchor, long Distance)>();
        for (int row = Math.Max(0, _headquarters.Y - radius); row <= Math.Min(_regions.HeightInTiles - 1, _headquarters.Y + radius); row++)
        {
            for (int column = Math.Max(0, _headquarters.X - radius); column <= Math.Min(_regions.WidthInTiles - 1, _headquarters.X + radius); column++)
            {
                var anchor = new Point(column, row);
                Rectangle bounds = BuildingSiteChecker.GetBounds(definitionId, anchor);
                // Doubled centre coordinates keep the distance integral for odd footprint sizes.
                long horizontal = 2L * bounds.Left + bounds.Width - (2L * headquarters.Left + headquarters.Width);
                long vertical = 2L * bounds.Top + bounds.Height - (2L * headquarters.Top + headquarters.Height);
                candidates.Add((anchor, horizontal * horizontal + vertical * vertical));
            }
        }

        return candidates
            .OrderBy(candidate => candidate.Distance)
            .ThenBy(candidate => candidate.Anchor.Y)
            .ThenBy(candidate => candidate.Anchor.X)
            .Select(candidate => candidate.Anchor);
    }

    /// <summary>Checks an anchor with construction range, optionally treating own units as movable.</summary>
    /// <param name="definitionId">The building to place.</param>
    /// <param name="anchor">The anchor tile.</param>
    /// <returns>Whether the game permits the construction.</returns>
    private bool CanPlace(int definitionId, Point anchor) =>
        (_allowOwnUnits
            ? _world.Spatial.EvaluateBuildingPlacementAfterMovingOwnUnits(definitionId, GetPosition(definitionId, anchor))
            : _world.Spatial.EvaluateBuildingPlacement(definitionId, GetPosition(definitionId, anchor))) ==
        AiBuildingPlacementStatus.CanPlace;

    /// <summary>Checks that one more building leaves a way out to every vehicle the camp's factory releases.</summary>
    /// <param name="definitionId">The building to place.</param>
    /// <param name="anchor">The anchor tile.</param>
    /// <returns>Whether no free spot beside the vehicle factory becomes walled off.</returns>
    /// <remarks>
    /// The game releases a vehicle beside the factory, not on the apron below its door. A tower that closed such a
    /// spot on MLTI_05 trapped every later vehicle of the factory, among them a mobile extractor.
    /// </remarks>
    private bool KeepsVehicleReleasesOpen(int definitionId, Point anchor) =>
        GetProbe().KeepsVehicleReleasesOpen(
        [
            new CampLayoutBuilding(_camp.HeadquartersDefinitionId, _headquarters),
            .. _occupied,
            new CampLayoutBuilding(definitionId, anchor),
        ]);

    /// <summary>Checks whether vehicles reach the dock of a building from the headquarters.</summary>
    /// <param name="definitionId">The building to place.</param>
    /// <param name="anchor">The anchor tile.</param>
    /// <returns>Whether the building has no dock or a tanker reaches its approach tile.</returns>
    private bool HasReachableDock(int definitionId, Point anchor)
    {
        if (!AiDocking.TryGetApproachTile(definitionId, anchor, out Point approach))
        {
            return true;
        }

        GetProbe();
        return _tankerReach!.GetCost(approach) is not null;
    }

    /// <summary>Gets the traffic check, measuring the routes of the tanker and of the camp's vehicles once.</summary>
    /// <returns>The probe that validates the camp's traffic routes.</returns>
    private CampLayoutProbe GetProbe()
    {
        if (_probe is null)
        {
            AiPathCostMap traffic = ExistingCampBuildings.FindTrafficReach(_world.Spatial,
                _camp.MobileHeadquartersDefinitionId, _headquarters);
            AiPathCostMap tankers = _world.Spatial.FindPathCosts(_camp.TankerDefinitionId, traffic.Start, int.MaxValue);
            _tankerReach = tankers;
            _probe = new CampLayoutProbe(_sites, _regions, tankers, traffic, _world.MapView.GetTerrain, _camp, Options);
        }

        return _probe;
    }

    /// <summary>Gets the world position that constructs a building on an anchor.</summary>
    /// <param name="definitionId">The building.</param>
    /// <param name="anchor">The anchor tile.</param>
    /// <returns>The footprint-aligned building position.</returns>
    public static FixedVector2 GetPosition(int definitionId, Point anchor) =>
        BuildingDefinitionCatalog.Get(definitionId).Footprint.GetAnchorPosition(anchor.X, anchor.Y);
}
