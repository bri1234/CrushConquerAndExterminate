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

using GameAi.AiBotArgon.Managers.Base;
using GameAi.AiBotArgon.Managers.Strategy;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Defense;
using GameAi.BuildingPlacement.Headquarters;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.CampDefense;

/// <summary>Plans camp posts and keeps their sectors and clearance caches consistent with buildings and traffic.</summary>
internal sealed class CampDefensePosts
{
    private const int ReserveSectorId = CampThreatTracker.InnerAreaId;
    /// <summary>The minimum tile distance between simultaneously occupied posts.</summary>
    internal const int MinimumSpacingInTiles = 3;
    private const int PositionRefreshTicks = 10 * GameRules.TicksPerSecond;

    /// <summary>Whether a post is clear for a unit size, known since the buildings and lanes last changed.</summary>
    /// <remarks>The posts are checked for every defender and every other post many times in one decision.</remarks>
    private readonly Dictionary<(Point Anchor, int UnitSize), bool> _clearPosts = [];
    private IReadOnlyList<DefensePosition> _positions = [];
    private IReadOnlyDictionary<int, DefenseSector> _sectors = new Dictionary<int, DefenseSector>();
    private Rectangle[] _plannedBuildings = [];
    private Rectangle[] _knownBuildings = [];
    private HeadquartersSite? _site;
    private RegionMap? _regions;
    private CampBuildingSet? _camp;
    private IReadOnlyList<TowerSite> _towerSites = [];
    private bool _positionsNeedRefresh;

    /// <summary>The posts of the last plan, with the obstacles and the buildings it was made from.</summary>
    private (ulong Fingerprint, Rectangle[] Buildings, IReadOnlyList<DefensePosition> Positions)? _plannedPositions;

    /// <summary>The defenders the configuration adds to the minimum of every approach.</summary>
    private int _extraMinimum;
    private int _lastPositionRefreshTick = int.MinValue;
    private Point _campAnchor;
    private readonly TrafficLanes _lanes;

    /// <summary>Creates the post plan using the camp's shared traffic lanes.</summary>
    internal CampDefensePosts(TrafficLanes lanes) => _lanes = lanes;

    /// <summary>Gets the currently planned posts in their stable planning order.</summary>
    internal IReadOnlyList<DefensePosition> Positions => _positions;

    /// <summary>Gets the sectors, including approaches that temporarily have no usable posts.</summary>
    internal IReadOnlyDictionary<int, DefenseSector> Sectors => _sectors;

    /// <summary>Gets the faction's camp definitions after the camp site is prepared.</summary>
    internal CampBuildingSet Camp => _camp!;

    /// <summary>Gets the headquarters anchor used to center the defense.</summary>
    internal Point CampAnchor => _campAnchor;

    /// <summary>Requests a new plan when assignments can no longer find enough clear posts.</summary>
    internal void RequestRefresh() => _positionsNeedRefresh = true;

    /// <summary>Forgets clearance results at the start of each decision.</summary>
    internal void BeginDecision() => _clearPosts.Clear();

    /// <summary>Invalidates clearance and exhausted sectors after the traffic lanes change.</summary>
    internal void TrafficChanged()
    {
        _clearPosts.Clear();
        _positionsNeedRefresh |= HasExhaustedSector();
    }

    /// <summary>Prepares the camp's fixed layout, planned obstacles and initial defense sectors.</summary>
    internal void Prepare(PreparationContext context, HeadquartersSite site, RegionMap regions)
    {
        _extraMinimum = context.Manager<StrategyManager>().ExtraAreaMinimum;
        _campAnchor = site.HeadquartersAnchor;
        CampBuildingSet camp = CampBuildingSet.Resolve(context.World.Faction);
        BaseManager baseManager = context.Manager<BaseManager>();
        _site = site;
        _regions = regions;
        _camp = camp;
        _towerSites = baseManager.PreferredTowerSites.ToArray();
        _plannedBuildings =
        [
            .. site.Layout.Select(building =>
                BuildingSiteChecker.GetBounds(building.BuildingDefinitionId, building.Anchor)),
            .. baseManager.PreferredTowerSites.Select(tower =>
                BuildingSiteChecker.GetBounds(camp.LongRangeTowerDefinitionId, tower.Anchor)),
        ];
        _positions = DefensePositionPlanner.Create(
            context.World, site, regions, camp, baseManager.PreferredTowerSites);
        _sectors = _positions.GroupBy(position => position.SectorId)
            .ToDictionary(group => group.Key,
                group => new DefenseSector(group.ToArray(), extraMinimum: _extraMinimum));
    }

    /// <summary>Updates obstacles learned from owned and previously observed enemy structures.</summary>
    /// <param name="context">The current decision.</param>
    /// <returns>Whether a building appeared or vanished.</returns>
    internal bool UpdateKnownBuildings(DecisionContext context)
    {
        Rectangle[] buildings =
        [
            .. context.World.OwnStructureObservations
                .Where(structure => BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out _))
                .Select(structure => BuildingSiteChecker.GetBounds(
                    structure.DefinitionId, AiGeometry.GetTile(structure.Position))),
            .. context.WorldModel.EnemyStructures
                .Where(structure => BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out _))
                .Select(structure => BuildingSiteChecker.GetBounds(
                    structure.DefinitionId, AiGeometry.GetTile(structure.Position))),
        ];
        buildings = buildings.OrderBy(building => building.X)
            .ThenBy(building => building.Y)
            .ThenBy(building => building.Width)
            .ThenBy(building => building.Height)
            .ToArray();
        if (_knownBuildings.SequenceEqual(buildings))
        {
            return false;
        }

        _knownBuildings = buildings;
        _clearPosts.Clear();
        _positionsNeedRefresh = HasExhaustedSector();
        return true;
    }

    /// <summary>Gets whether a sector has fewer clear posts than its minimum defenders.</summary>
    /// <returns>Whether the posts should be planned again.</returns>
    private bool HasExhaustedSector()
    {
        int referenceSize = UnitDefinitionCatalog.Get(
            _camp!.LightAssaultVehicleDefinitionId).NavigationSizeInTiles;
        return _sectors.Values.Any(sector => sector.Capacity == 0 ||
            _positions.Count(position => position.SectorId == sector.Id &&
                IsPositionClear(position, referenceSize)) < sector.Minimum);
    }

    /// <summary>Rebuilds exhausted sectors with current fog-safe queries and stable sector identifiers.</summary>
    internal void RefreshPositions(DecisionContext context)
    {
        if (!_positionsNeedRefresh || _site is null || _regions is null || _camp is null ||
            _lastPositionRefreshTick != int.MinValue &&
            context.CurrentTick - _lastPositionRefreshTick < PositionRefreshTicks)
        {
            return;
        }

        _lastPositionRefreshTick = context.CurrentTick;
        _positionsNeedRefresh = false;
        IReadOnlyList<DefensePosition> fresh = PlanPositions(context);
        var oldSectors = _sectors.Values.Where(sector => sector.Id != ReserveSectorId).ToArray();
        var mappings = new Dictionary<int, int>();
        var used = new HashSet<int>();
        foreach (IGrouping<int, DefensePosition> group in fresh
            .Where(position => position.SectorId != ReserveSectorId)
            .GroupBy(position => position.SectorId))
        {
            DefenseSector candidate = new(group.ToArray(), extraMinimum: _extraMinimum);
            DefenseSector? previous = oldSectors
                .Where(sector => !used.Contains(sector.Id))
                .OrderBy(sector => sector.Kind == candidate.Kind ? 0 : 1)
                .ThenBy(sector => Distance(sector.Center, candidate.Center))
                .FirstOrDefault();
            if (previous is null)
            {
                continue;
            }

            mappings.Add(group.Key, previous.Id);
            used.Add(previous.Id);
        }

        DefensePosition[] mapped = [.. fresh
            .Where(position => position.SectorId == ReserveSectorId ||
                mappings.ContainsKey(position.SectorId))
            .Select(position => position.SectorId == ReserveSectorId ? position :
                position with { SectorId = mappings[position.SectorId] })];
        if (!mapped.Any(position => position.SectorId == ReserveSectorId))
        {
            return;
        }

        _positions = mapped;
        var sectors = _positions.GroupBy(position => position.SectorId)
            .ToDictionary(group => group.Key, group => new DefenseSector(group.ToArray(),
                _sectors.GetValueOrDefault(group.Key), _extraMinimum));
        foreach (DefenseSector previous in oldSectors.Where(sector => !sectors.ContainsKey(sector.Id)))
        {
            sectors.Add(previous.Id, new DefenseSector(previous));
        }

        _sectors = sectors;
    }

    /// <summary>Plans the posts, unless the obstacles and the buildings are those of the last plan.</summary>
    /// <remarks>
    /// An exhausted sector asks for new posts every <see cref="PositionRefreshTicks"/>, and in a full camp it stays
    /// exhausted, so the same plan was made again and again: 5 to 20 ms each time in self-play on MLTI_07. Besides the
    /// fixed site, regions and tower sites, the plan reads only the route searches, which
    /// <see cref="AiSpatialQueries.RouteFingerprint"/> covers, and the buildings, which <see cref="_knownBuildings"/>
    /// holds and replaces only when they change. With both the same, the last plan is what a new one would be.
    /// </remarks>
    /// <param name="context">The current decision.</param>
    /// <returns>The posts of the camp's sectors and its reserve.</returns>
    private IReadOnlyList<DefensePosition> PlanPositions(DecisionContext context)
    {
        ulong fingerprint = context.World.Spatial.RouteFingerprint;
        if (_plannedPositions is { } planned && planned.Fingerprint == fingerprint &&
            ReferenceEquals(planned.Buildings, _knownBuildings))
        {
            return planned.Positions;
        }

        IReadOnlyList<DefensePosition> positions = DefensePositionPlanner.Create(
            context.World, _site!, _regions!, _camp!, _towerSites, context.World.Spatial);
        _plannedPositions = (fingerprint, _knownBuildings, positions);
        return positions;
    }

    /// <summary>Finds the clear post nearest to the headquarters, which centers the inner camp.</summary>
    /// <remarks>The center ignores the traffic lanes, so an intruder at the headquarters stays inside.</remarks>
    internal Point FindCampAccess()
    {
        int referenceSize = UnitDefinitionCatalog.Get(
            _camp!.LightAssaultVehicleDefinitionId).NavigationSizeInTiles;
        return _positions.Where(position => IsClearOfBuildings(position, referenceSize))
            .OrderBy(position => Distance(position.Anchor, _campAnchor))
            .Select(position => (Point?)position.Anchor)
            .FirstOrDefault() ?? _campAnchor;
    }

    /// <summary>Finds the clear reserve post nearest to an approach, where supporters gather.</summary>
    internal Point? FindGatheringPoint(Point staging)
    {
        int referenceSize = UnitDefinitionCatalog.Get(
            _camp!.LightAssaultVehicleDefinitionId).NavigationSizeInTiles;
        return _positions
            .Where(position => position.SectorId == ReserveSectorId && IsPositionClear(position, referenceSize))
            .OrderBy(position => Distance(position.Anchor, staging))
            .Select(position => (Point?)position.Anchor)
            .FirstOrDefault();
    }

    /// <summary>Checks that a defender may wait on a post: no building and no traffic lane overlaps it.</summary>
    internal bool IsPositionClear(DefensePosition position, int unitSize)
    {
        if (!_clearPosts.TryGetValue((position.Anchor, unitSize), out bool isClear))
        {
            isClear = IsClearOfBuildings(position, unitSize) &&
                !_lanes.Blocks(AiGeometry.GetFootprintBounds(position.Anchor, unitSize));
            _clearPosts.Add((position.Anchor, unitSize), isClear);
        }

        return isClear;
    }

    /// <summary>Checks that a post overlaps no planned or observed building.</summary>
    private bool IsClearOfBuildings(DefensePosition position, int unitSize)
    {
        Rectangle footprint = AiGeometry.GetFootprintBounds(position.Anchor, unitSize);
        return !_plannedBuildings.Any(footprint.Intersects) &&
            !_knownBuildings.Any(footprint.Intersects);
    }

    /// <summary>Counts the posts defenders can hold at the same time.</summary>
    /// <remarks>
    /// Buildings and traffic lanes take posts after planning, and assigned posts keep their spacing across sectors.
    /// The posts already held count first, because their spacing decides which other posts stay free. A defender
    /// beyond these posts would get none and stay where the factory released it, often in the way of the tankers.
    /// </remarks>
    /// <returns>The held posts and the clear posts that keep the spacing to them and to each other.</returns>
    internal int UsableCapacity(IReadOnlyDictionary<Guid, DefensePosition> assignments)
    {
        int referenceSize = UnitDefinitionCatalog.Get(
            _camp!.LightAssaultVehicleDefinitionId).NavigationSizeInTiles;
        var separated = new List<Point>(assignments.Values.Select(position => position.Anchor));
        foreach (DefensePosition position in _positions.Where(position => IsPositionClear(position, referenceSize)))
        {
            if (separated.All(anchor => Distance(anchor, position.Anchor) >= MinimumSpacingInTiles))
            {
                separated.Add(position.Anchor);
            }
        }

        return separated.Count;
    }

    /// <summary>Gets the Chebyshev distance between two unit anchors.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));
}
