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

using GameAi.BuildingPlacement.CampLayout;
using GameAi.BuildingPlacement.Defense;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Enums;
using GameCoreLib.Map.Analysis;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotHelium.Knowledge;

/// <summary>
/// Tracks threats to the base, defense priorities, repair targets and routes to enemy buildings.
/// </summary>
internal sealed class HomeDefense
{
    /// <summary>The number of defense points at most.</summary>
    public const int MaximumDefensePoints = 4;

    /// <summary>The smallest distance between two defense points in tiles.</summary>
    public const int DefensePointSpacingInTiles = 8;

    /// <summary>Headquarters sight radius used for threat assessment.</summary>
    public const int ThreatRadiusInTiles = 20;

    /// <summary>The enemy damage at the gathering point above which a second technician is wanted.</summary>
    public const int SecondTechnicianThreat = 5;

    /// <summary>The time without building hits after which buildings of priority 80 or less may start.</summary>
    public const int QuietTicksBeforeBuilding = 10 * GameRules.TicksPerSecond;

    /// <summary>How far the back point lies behind the headquarters, in tiles.</summary>
    private const int BackDistanceInTiles = 6;

    /// <summary>The headquarters anchor the defense points belong to, or null before the first headquarters.</summary>
    private Point? _headquartersAnchor;

    private HashSet<(int DefinitionId, Point Anchor)> _campLayout = [];
    private HashSet<int> _enemyBuildingRegions = [];

    /// <summary>The tick since which no own building was hit, or null before the first decision.</summary>
    private int? _quietSinceTick;

    /// <summary>The region of the latest headquarters, or 0 before the first headquarters.</summary>
    private int _homeRegionId;

    /// <summary>The reach mask of every region from home, indexed by region identifier.</summary>
    private int[] _reachMasks = [];

    /// <summary>Gets the region of the headquarters, 0 before the first headquarters.</summary>
    public int HomeRegionId => _homeRegionId;

    /// <summary>Gets the last observed headquarters anchor, retained after its loss for reconstruction.</summary>
    public Point? LastHeadquartersAnchor
    {
        get;
        private set;
    }

    /// <summary>Remembers a deployed or constructing headquarters before it can be lost.</summary>
    /// <param name="world">The world view at preparation or during a decision.</param>
    /// <param name="roles">The role definitions of the player's faction.</param>
    public void RememberHeadquarters(AiWorldView world, HeliumRoles roles)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(roles);

        AiStructureObservation? headquarters = world.OwnStructureObservations
            .Where(structure => structure.DefinitionId == roles.Camp.HeadquartersDefinitionId &&
                structure.State is StructureState.Operational or StructureState.Constructing or StructureState.Transforming)
            .OrderBy(structure => structure.Id)
            .FirstOrDefault();
        if (headquarters is not null)
        {
            LastHeadquartersAnchor = AiGeometry.GetTile(headquarters.Position);
        }
    }

    /// <summary>Gets the base rectangle, or null before the first headquarters.</summary>
    public BaseRectangle? Base
    {
        get;
        private set;
    }

    /// <summary>Gets the defense points, empty without a headquarters.</summary>
    public IReadOnlyList<Point> DefensePoints
    {
        get;
        private set;
    } = [];

    /// <summary>Gets the tile behind the headquarters, opposite the entrances.</summary>
    public Point BackPoint
    {
        get;
        private set;
    }

    /// <summary>Gets the most threatened defense point, or null without a headquarters.</summary>
    public Point? GatheringPoint
    {
        get;
        private set;
    }

    /// <summary>Gets the enemy forces around the gathering point.</summary>
    public CombatProfile GatheringPointThreat
    {
        get;
        private set;
    } = new();

    /// <summary>Gets the own and allied armed forces around the gathering point.</summary>
    public CombatProfile GatheringPointDefenders
    {
        get;
        private set;
    } = new();

    /// <summary>Gets the number of technicians wanted: 1, or 2 when the gathering point is threatened.</summary>
    public int TechnicianTarget
    {
        get;
        private set;
    } = 1;

    /// <summary>Gets whether an own building other than an extractor was hit recently.</summary>
    public bool IsBuildingHit
    {
        get;
        private set;
    }

    /// <summary>Gets whether building orders of priority 80 or less may start in this decision.</summary>
    public bool AllowsLowPriorityBuildings
    {
        get;
        private set;
    }

    /// <summary>
    /// Gets the movement bits with which enemy buildings can be reached from home:
    /// 1 ground, 2 hovercraft, 4 infantry; 0 without enemy buildings or before the first headquarters.
    /// </summary>
    public int EnemyReachMask
    {
        get;
        private set;
    }

    /// <summary>Updates the defense points and the threat at home for one decision.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="damage">The hit memory, already updated for the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="regions">The region graph of the map.</param>
    public void Update(AiWorldView world, Situation situation, DamageMemory damage, HeliumRoles roles, RegionGraph regions)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(situation);
        ArgumentNullException.ThrowIfNull(damage);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(regions);

        IsBuildingHit = situation.OwnStructures.Any(structure =>
            structure.DefinitionId != roles.Camp.OilExtractorDefinitionId &&
            damage.WasRecentlyHit(structure.Id, situation.CurrentTick));
        if (_quietSinceTick is null || IsBuildingHit)
        {
            _quietSinceTick = situation.CurrentTick;
        }

        AllowsLowPriorityBuildings = situation.CurrentTick - _quietSinceTick >= QuietTicksBeforeBuilding;

        RememberHeadquarters(world, roles);
        AiStructureObservation? headquarters = situation.OwnStructures
            .Where(structure => structure.DefinitionId == roles.Camp.HeadquartersDefinitionId &&
                structure.State == StructureState.Operational)
            .OrderBy(structure => structure.Id)
            .FirstOrDefault();
        BaseRectangle? previousBase = Base;
        if (headquarters is not null)
        {
            _homeRegionId = regions.GetRegionId(headquarters.Position);
            BaseRectangle headquartersArea = BaseRectangle.Around(AiGeometry.GetTile(headquarters.Position));
            Base = Base is BaseRectangle existing
                ? new BaseRectangle(Math.Min(existing.Left, headquartersArea.Left), Math.Min(existing.Top, headquartersArea.Top),
                    Math.Max(existing.Right, headquartersArea.Right), Math.Max(existing.Bottom, headquartersArea.Bottom))
                : headquartersArea;
        }

        if (Base is BaseRectangle rectangle)
        {
            Base = MeasureBase(situation, rectangle);
        }

        MeasureReach(situation, regions);
        if (headquarters is null)
        {
            _headquartersAnchor = null;
            DefensePoints = [];
            GatheringPoint = null;
            GatheringPointThreat = new CombatProfile();
            GatheringPointDefenders = new CombatProfile();
            TechnicianTarget = 1;
            return;
        }

        Point anchor = AiGeometry.GetTile(headquarters.Position);
        HashSet<(int DefinitionId, Point Anchor)> layout = situation.OwnStructures
            .Where(structure => structure.State is not (StructureState.Destroying or StructureState.Recycling))
            .Select(structure => (structure.DefinitionId, AiGeometry.GetTile(structure.Position))).ToHashSet();
        HashSet<int> enemyRegions = Enumerable.Range(1, regions.RegionCount)
            .Where(situation.HasEnemyBuildingsIn).ToHashSet();
        if (_headquartersAnchor != anchor || previousBase != Base ||
            !_campLayout.SetEquals(layout) || !_enemyBuildingRegions.SetEquals(enemyRegions))
        {
            _headquartersAnchor = anchor;
            _campLayout = layout;
            _enemyBuildingRegions = enemyRegions;
            FindDefensePoints(world, situation, roles, regions.RegionMap, anchor);
        }

        MeasureThreat(situation);
    }

    /// <summary>Gets the movement bits with which a region can be reached from home.</summary>
    /// <param name="regionId">The region identifier.</param>
    /// <returns>The reach mask, 0 before the first headquarters.</returns>
    public int GetReachMask(int regionId) => regionId > 0 && regionId < _reachMasks.Length ? _reachMasks[regionId] : 0;

    /// <summary>Checks whether the tile lies within the base bounds extended by headquarters sight.</summary>
    /// <param name="tile">The tile.</param>
    /// <returns>Whether the tile lies in the base area; false before the first headquarters.</returns>
    public bool IsInBaseArea(Point tile) => Base?.Contains(tile, ThreatRadiusInTiles) == true;

    /// <summary>Extends the remembered base rectangle from the standing buildings without shrinking it.</summary>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="rectangle">The remembered rectangle, initially the headquarters area.</param>
    /// <returns>The base rectangle.</returns>
    private static BaseRectangle MeasureBase(Situation situation, BaseRectangle rectangle)
    {
        Point[] buildings = situation.OwnStructures
            .Where(structure => BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? definition) &&
                definition.Family == BuildingFamily.Normal)
            .OrderBy(structure => structure.Id)
            .Select(structure => AiGeometry.GetTile(structure.Position))
            .ToArray();

        bool grew = true;
        while (grew)
        {
            grew = false;
            foreach (Point building in buildings)
            {
                BaseRectangle extended = rectangle.Extend(building);
                grew |= extended != rectangle;
                rectangle = extended;
            }
        }

        return rectangle;
    }

    /// <summary>Refreshes the defense points and back point for the current camp layout and enemy regions.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="regions">The terrain regions of the map.</param>
    /// <param name="headquarters">The headquarters anchor.</param>
    private void FindDefensePoints(AiWorldView world, Situation situation, HeliumRoles roles, RegionMap regions,
        Point headquarters)
    {
        AiPathCostMap traffic = ExistingCampBuildings.FindTrafficReach(
            world.CreateSpatialQueries(ignoreFogOfWar: true), roles.Camp.MobileHeadquartersDefinitionId, headquarters);
        CampLayoutBuilding[] layout = situation.OwnStructures
            .Where(structure => structure.State is not (StructureState.Destroying or StructureState.Recycling))
            .Select(structure => new CampLayoutBuilding(structure.DefinitionId, AiGeometry.GetTile(structure.Position)))
            .ToArray();
        CampEntrance[] entrances = [.. new CampEntranceFinder(regions, traffic)
            .Find(headquarters, layout)
            .OrderBy(entrance => traffic.GetCost(entrance.Center))
            .ThenBy(entrance => entrance.Id)];

        var points = new List<Point>();
        Vector2 outward = Vector2.Zero;
        foreach (CampEntrance entrance in entrances)
        {
            if (points.Count == MaximumDefensePoints)
            {
                break;
            }

            if (points.All(point => GetSquaredDistance(point, entrance.Center) >=
                    DefensePointSpacingInTiles * DefensePointSpacingInTiles))
            {
                points.Add(entrance.Center);
                outward += entrance.Outward;
            }
        }

        DefensePoints = points.Count > 0 ? points : [headquarters];
        BackPoint = headquarters;
        if (outward != Vector2.Zero)
        {
            Vector2 back = -Vector2.Normalize(outward) * BackDistanceInTiles;
            BackPoint = new Point(
                Math.Clamp(headquarters.X + (int)MathF.Round(back.X), 0, regions.WidthInTiles - 1),
                Math.Clamp(headquarters.Y + (int)MathF.Round(back.Y), 0, regions.HeightInTiles - 1));
        }
    }

    /// <summary>Chooses the gathering point and the technician target from the forces around the defense points.</summary>
    /// <param name="situation">The facts of the decision.</param>
    private void MeasureThreat(Situation situation)
    {
        GatheringPoint = null;
        GatheringPointThreat = new CombatProfile();
        GatheringPointDefenders = new CombatProfile();
        foreach (Point point in DefensePoints)
        {
            CombatProfile hostile = situation.GetProfileNear(AiGeometry.GetPosition(point), ThreatRadiusInTiles, hostile: true);
            CombatProfile friendly = situation.GetProfileNear(AiGeometry.GetPosition(point), ThreatRadiusInTiles, hostile: false);
            if (GatheringPoint is null || hostile.DamageSum > GatheringPointThreat.DamageSum ||
                hostile.DamageSum == GatheringPointThreat.DamageSum && friendly.DamageSum < GatheringPointDefenders.DamageSum)
            {
                GatheringPoint = point;
                GatheringPointThreat = hostile;
                GatheringPointDefenders = friendly;
            }
        }

        TechnicianTarget = GatheringPointThreat.DamageSum > SecondTechnicianThreat ? 2 : 1;
    }

    /// <summary>Joins the reach masks of all regions with enemy buildings.</summary>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="regions">The region graph of the map.</param>
    private void MeasureReach(Situation situation, RegionGraph regions)
    {
        EnemyReachMask = 0;
        if (_homeRegionId == 0)
        {
            return;
        }

        _reachMasks = regions.GetReachMasks(_homeRegionId);
        for (int regionId = 1; regionId <= regions.RegionCount; regionId++)
        {
            if (situation.HasEnemyBuildingsIn(regionId))
            {
                EnemyReachMask |= _reachMasks[regionId];
            }
        }
    }

    /// <summary>Gets the squared distance between two tiles.</summary>
    /// <param name="first">The first tile.</param>
    /// <param name="second">The second tile.</param>
    /// <returns>The squared Euclidean distance in tiles.</returns>
    private static int GetSquaredDistance(Point first, Point second)
    {
        int column = first.X - second.X;
        int row = first.Y - second.Y;
        return column * column + row * row;
    }
}
