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

using GameAi.AiBotHelium.Knowledge;
using GameAi.AiBotHelium.Orders;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Opening;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Enums;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotHelium.Economy;

/// <summary>Manages oil routes, tanker assignments and requests for additional capacity.</summary>
internal sealed class OilSupply
{
    /// <summary>The number of extractors above which no mobile extractor is ordered.</summary>
    public const int MaximumExtractors = 4;

    /// <summary>Maximum route cost for a reachable oil source.</summary>
    public const int ReachableOilRouteCost = 390;

    /// <summary>The radius of the threat measurement around an extractor in tiles.</summary>
    public const int ThreatRadiusInTiles = 10;

    /// <summary>The enemy damage against buildings from which an extractor waits for no tanker.</summary>
    public const int ThreateningDamage = 2;

    /// <summary>Route distance in Manhattan pixels per tanker.</summary>
    private const int PixelsPerTanker = 96;

    /// <summary>The fewest tankers an extractor needs.</summary>
    private const int MinimumTankers = 2;

    /// <summary>The most tankers an extractor needs.</summary>
    private const int MaximumTankers = 5;

    /// <summary>The route cost of one orthogonal step.</summary>
    private const int OrthogonalStepCost = 10;

    /// <summary>The time after which the reachable source is searched again.</summary>
    private const int RouteRefreshTicks = 30 * GameRules.TicksPerSecond;

    private readonly List<ExtractorRecord> _records = [];
    private readonly Dictionary<Guid, OilExtractorDeployment> _deployments = [];
    private readonly TankerRoutes _routes = new();
    private AiMobileObservation[] _tankers = [];
    private Dictionary<Guid, AiStructureObservation> _extractors = [];

    /// <summary>The tanker the waiting extractor gets in this decision, or null.</summary>
    private Guid? _spareTankerId;

    /// <summary>The source found within reach by the last search, or null when there was none.</summary>
    private Guid? _reachableSourceId;

    /// <summary>The headquarters anchor the last search started from, or null before the first search.</summary>
    private Point? _searchCenter;

    /// <summary>The tick of the last search.</summary>
    private int _searchTick;

    /// <summary>Gets the extractor records in the order the extractors appeared.</summary>
    public IReadOnlyList<ExtractorRecord> Records => _records;

    /// <summary>Gets the combined income rating from passive production and supplied extractors.</summary>
    public int IncomeValue
    {
        get;
        private set;
    }

    /// <summary>Gets the number of own extractors, exhausted ones included.</summary>
    public int ExtractorCount => _records.Count;

    /// <summary>Gets the number of own mobile extractors, including those in production.</summary>
    public int MobileExtractorCount
    {
        get;
        private set;
    }

    /// <summary>Gets the number of own tankers.</summary>
    public int TankerCount
    {
        get;
        private set;
    }

    /// <summary>Gets whether a tanker is in production.</summary>
    public bool IsTankerInProduction
    {
        get;
        private set;
    }

    /// <summary>Gets the extractor that waits for a tanker, or null.</summary>
    public ExtractorRecord? WaitingExtractor
    {
        get;
        private set;
    }

    /// <summary>Gets whether an extractor or one of its tankers was hit recently.</summary>
    public bool IsExtractorThreatened => ThreatenedExtractorId is not null;

    /// <summary>Gets the last extractor in record order whose structure or tanker recently took damage.</summary>
    public Guid? ThreatenedExtractorId
    {
        get;
        private set;
    }

    /// <summary>
    /// Gets whether a free source lies within reach of a mobile extractor. It is only measured while
    /// no mobile extractor exists and fewer than <see cref="MaximumExtractors"/> extractors stand,
    /// because every rule that asks needs both.
    /// </summary>
    public bool HasReachableOil
    {
        get;
        private set;
    }

    /// <summary>Updates the records and the facts of the oil chain for one decision.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="damage">The hit memory, already updated for the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="plan">The planned camp.</param>
    public void Update(AiWorldView world, Situation situation, DamageMemory damage, HeliumRoles roles, CampPlan plan)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(situation);
        ArgumentNullException.ThrowIfNull(damage);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(plan);

        CampBuildingSet camp = roles.Camp;
        Dictionary<Guid, AiStructureObservation> extractors = FindStanding(situation, camp.OilExtractorDefinitionId);
        Dictionary<Guid, AiStructureObservation> powerStations = FindStanding(situation, camp.PowerStationDefinitionId);
        AiMobileObservation[] tankers = situation.OwnUnits.Where(unit => unit.IsOilTanker).ToArray();
        UpdateRecords(extractors);
        _routes.Update(tankers, _records);
        _tankers = tankers;
        _extractors = extractors;

        foreach (ExtractorRecord record in _records)
        {
            AiStructureObservation extractor = extractors[record.ExtractorId];
            AiMobileObservation[] own = tankers.Where(tanker => _routes.GetExtractorId(tanker) == record.ExtractorId).ToArray();
            record.TankerCount = own.Length;
            if (record.PowerStationId is Guid paired && !powerStations.ContainsKey(paired))
            {
                record.PowerStationId = null;
            }

            if (record.IsDormant)
            {
                continue;
            }

            if (IsExhausted(extractor, situation.Snapshot.OilPatches) && own.All(tanker => tanker.TankContent == 0))
            {
                record.IsDormant = true;
                record.PowerStationId = null;
                continue;
            }

            if (record.PowerStationId is null)
            {
                Pair(record, extractor, powerStations.Values);
            }
        }

        FindWaitingExtractor(situation, damage, extractors, powerStations, tankers);
        _spareTankerId = WaitingExtractor is null ? null : FindSpareTanker(tankers);
        IncomeValue = situation.PassiveIncomeValue + _records
            .Where(record => !record.IsDormant && IsOperational(record.PowerStationId, powerStations))
            .Sum(record => record.TankerCount >= record.TankerTarget ? 2 : 1);

        TankerCount = tankers.Length;
        IsTankerInProduction = world.OwnOrders.Any(order => IsRunning(order, camp.TankerDefinitionId));
        MobileExtractorCount = situation.OwnUnits.Count(unit => unit.DefinitionId == roles.MobileOilExtractorDefinitionId) +
            world.OwnOrders.Count(order => IsRunning(order, roles.MobileOilExtractorDefinitionId));
        HasReachableOil = MobileExtractorCount == 0 && ExtractorCount < MaximumExtractors &&
            FindReachableOil(world, situation, roles, plan);
    }

    /// <summary>Requests mobile extractors, power stations and tankers.</summary>
    /// <param name="orders">The order list of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="isHomeThreatened">
    /// Whether an own building, an extractor or one of its tankers, or the reserve was hit recently;
    /// a new tanker then waits unless Helium has none.
    /// </param>
    public void AddOrders(OrderList orders, Situation situation, HeliumRoles roles, bool isHomeThreatened)
    {
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(situation);
        ArgumentNullException.ThrowIfNull(roles);

        CampBuildingSet camp = roles.Camp;
        if (_records.Count == 0 && IncomeValue < 1)
        {
            if (HasReachableOil)
            {
                if (situation.CountOwn(camp.VehicleFactoryDefinitionId) == 0)
                {
                    orders.AddBuilding(100, camp.VehicleFactoryDefinitionId);
                }
                else
                {
                    orders.AddUnit(100, roles.MobileOilExtractorDefinitionId);
                }
            }
        }
        else
        {
            if (_records.Count == 1 && HasReachableOil)
            {
                orders.AddUnit(85, roles.MobileOilExtractorDefinitionId);
            }

            if (situation.CountOwn(camp.HeadquartersDefinitionId) > 0)
            {
                int priority = situation.CountOwn(camp.PowerStationDefinitionId) > 0 ? 80 : 100;
                foreach (ExtractorRecord record in _records.Where(record => !record.IsDormant && record.PowerStationId is null))
                {
                    orders.AddBuilding(priority, camp.PowerStationDefinitionId, record.ExtractorId);
                }
            }
        }

        if (WaitingExtractor is not null && _spareTankerId is null && !IsTankerInProduction &&
            (!isHomeThreatened || TankerCount == 0))
        {
            orders.AddUnit(IncomeValue > 1 ? 10 : 90, camp.TankerDefinitionId);
        }
    }

    /// <summary>Drives every mobile extractor to a free source; the opening counts on this as well.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="plan">The planned camp.</param>
    public void DeployExtractors(AiWorldView world, AiCommandIssuer commands, HeliumRoles roles, CampPlan plan)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(plan);

        AiMobileObservation[] vehicles = world.OwnUnitObservations
            .Where(unit => !unit.IsDormant && unit.DefinitionId == roles.MobileOilExtractorDefinitionId)
            .OrderBy(unit => unit.Id)
            .ToArray();
        foreach (Guid gone in _deployments.Keys.Where(id => vehicles.All(vehicle => vehicle.Id != id)).ToArray())
        {
            _deployments.Remove(gone);
        }

        foreach (AiMobileObservation vehicle in vehicles)
        {
            if (!_deployments.TryGetValue(vehicle.Id, out OilExtractorDeployment? deployment))
            {
                deployment = new OilExtractorDeployment();
                _deployments.Add(vehicle.Id, deployment);
            }

            deployment.Update(world, commands, roles.Camp, vehicle, plan.Site, plan.OilSafety);
        }
    }

    /// <summary>Maintains both tanker endpoints, gives the waiting extractor a spare tanker, and recycles exhausted extractors.</summary>
    /// <param name="commands">The command issuer of the decision.</param>
    public void ServeExtractors(AiCommandIssuer commands)
    {
        ArgumentNullException.ThrowIfNull(commands);

        if (WaitingExtractor is { } waiting && _spareTankerId is Guid spareId)
        {
            AiMobileObservation spare = _tankers.First(unit => unit.Id == spareId);
            _routes.Assign(commands, spare, waiting, _extractors[waiting.ExtractorId].OilContent > 0);
        }

        foreach (AiMobileObservation tanker in _tankers.OrderBy(unit => unit.Id))
        {
            if (tanker.Id == _spareTankerId)
            {
                continue;
            }

            ExtractorRecord? record = _records.FirstOrDefault(record => !record.IsDormant &&
                record.ExtractorId == _routes.GetExtractorId(tanker));
            if (record is not null)
            {
                _routes.Assign(commands, tanker, record, _extractors[record.ExtractorId].OilContent > 0);
            }
        }

        foreach (ExtractorRecord record in _records.Where(record => record.IsDormant))
        {
            commands.RecycleBuilding(record.ExtractorId);
        }
    }

    /// <summary>Calculates the tanker demand for a route between an extractor and a power station.</summary>
    /// <param name="extractor">The extractor position.</param>
    /// <param name="powerStation">The power station position.</param>
    /// <returns><c>clamp(Manhattan pixels / 96, 2, 5)</c>.</returns>
    public static int GetTankerTarget(FixedVector2 extractor, FixedVector2 powerStation)
    {
        long manhattanRaw = Math.Abs(extractor.X.RawValue - powerStation.X.RawValue) +
            Math.Abs(extractor.Y.RawValue - powerStation.Y.RawValue);
        long manhattanPixels = manhattanRaw >> Fixed64.FractionalBits;
        return (int)Math.Clamp(manhattanPixels / PixelsPerTanker, MinimumTankers, MaximumTankers);
    }

    /// <summary>Finds the own structures of one definition that are neither destroyed nor recycled.</summary>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="definitionId">The building definition.</param>
    /// <returns>The structures by identifier.</returns>
    private static Dictionary<Guid, AiStructureObservation> FindStanding(Situation situation, int definitionId) =>
        situation.OwnStructures
            .Where(structure => structure.DefinitionId == definitionId &&
                structure.State is not (StructureState.Destroying or StructureState.Recycling))
            .ToDictionary(structure => structure.Id);

    /// <summary>Drops the records of vanished extractors and adds records for new ones.</summary>
    /// <param name="extractors">The standing extractors.</param>
    private void UpdateRecords(Dictionary<Guid, AiStructureObservation> extractors)
    {
        _records.RemoveAll(record => !extractors.ContainsKey(record.ExtractorId));
        foreach (Guid id in extractors.Keys.Order())
        {
            if (_records.All(record => record.ExtractorId != id))
            {
                _records.Add(new ExtractorRecord(id));
            }
        }
    }

    /// <summary>Gets whether the source under an extractor and the extractor's own store are empty.</summary>
    /// <param name="extractor">The extractor.</param>
    /// <param name="patches">The oil sources of the map.</param>
    /// <returns>Whether no oil is left to fetch.</returns>
    private static bool IsExhausted(AiStructureObservation extractor, IReadOnlyList<AiOilPatchObservation> patches)
    {
        AiOilPatchObservation? source = patches
            .Where(patch => patch.IsOccupied)
            .MinBy(patch => AiGeometry.GetSquaredTileDistance(patch.Position, extractor.Position));
        return extractor.State == StructureState.Operational && extractor.OilContent == 0 &&
            source is { IsOilUnlimited: false, OilContent: 0 };
    }

    /// <summary>Pairs an extractor with the nearest finished power station that no other extractor uses.</summary>
    /// <param name="record">The extractor's record.</param>
    /// <param name="extractor">The extractor.</param>
    /// <param name="powerStations">The standing power stations.</param>
    private void Pair(ExtractorRecord record, AiStructureObservation extractor, IEnumerable<AiStructureObservation> powerStations)
    {
        AiStructureObservation? nearest = powerStations
            .Where(station => station.State == StructureState.Operational &&
                _records.All(other => other.PowerStationId != station.Id))
            .OrderBy(station => GetManhattanPixels(station.Position, extractor.Position))
            .ThenBy(station => station.Id)
            .FirstOrDefault();
        if (nearest is not null)
        {
            record.PowerStationId = nearest.Id;
            record.TankerTarget = GetTankerTarget(extractor.Position, nearest.Position);
        }
    }

    /// <summary>Finds the first supplied extractor that lacks tankers and is safe, and whether any extractor is under fire.</summary>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="damage">The hit memory of the decision.</param>
    /// <param name="extractors">The standing extractors.</param>
    /// <param name="powerStations">The standing power stations.</param>
    /// <param name="tankers">The own tankers.</param>
    private void FindWaitingExtractor(Situation situation, DamageMemory damage,
        Dictionary<Guid, AiStructureObservation> extractors, Dictionary<Guid, AiStructureObservation> powerStations,
        AiMobileObservation[] tankers)
    {
        WaitingExtractor = null;
        ThreatenedExtractorId = null;
        foreach (ExtractorRecord record in _records.Where(record => !record.IsDormant))
        {
            AiStructureObservation extractor = extractors[record.ExtractorId];
            if (damage.WasRecentlyHit(extractor.Id, situation.CurrentTick) ||
                tankers.Any(tanker => _routes.GetExtractorId(tanker) == record.ExtractorId &&
                    damage.WasRecentlyHit(tanker.Id, situation.CurrentTick)))
            {
                ThreatenedExtractorId = record.ExtractorId;
            }

            if (WaitingExtractor is not null || !IsOperational(record.PowerStationId, powerStations) ||
                record.TankerCount >= record.TankerTarget)
            {
                continue;
            }

            CombatProfile threat = situation.GetProfileNear(extractor.Position, ThreatRadiusInTiles, hostile: true);
            if (threat.GetDamage(DamageClass.Building) < ThreateningDamage)
            {
                WaitingExtractor = record;
            }
        }
    }

    /// <summary>Finds a tanker without an extractor, else one beyond the target of its extractor.</summary>
    /// <param name="tankers">The own tankers.</param>
    /// <returns>The spare tanker, or null.</returns>
    private Guid? FindSpareTanker(AiMobileObservation[] tankers)
    {
        Dictionary<Guid, ExtractorRecord> active = _records
            .Where(record => !record.IsDormant)
            .ToDictionary(record => record.ExtractorId);
        AiMobileObservation[] ordered = [.. tankers.OrderBy(tanker => tanker.Id)];
        AiMobileObservation? free = ordered.FirstOrDefault(tanker =>
            _routes.GetExtractorId(tanker) is not Guid extractor || !active.ContainsKey(extractor));
        AiMobileObservation? surplus = ordered.FirstOrDefault(tanker =>
            _routes.GetExtractorId(tanker) is Guid extractor && active.TryGetValue(extractor, out ExtractorRecord? record) &&
            record.PowerStationId is not null && record.TankerCount > record.TankerTarget);
        return (free ?? surplus)?.Id;
    }

    /// <summary>Measures whether a free source lies within <see cref="ReachableOilRouteCost"/> of the camp.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="plan">The planned camp.</param>
    /// <returns>Whether a mobile extractor reaches a free source from the camp.</returns>
    private bool FindReachableOil(AiWorldView world, Situation situation, HeliumRoles roles, CampPlan plan)
    {
        AiStructureObservation? headquarters = situation.OwnStructures
            .Where(structure => structure.DefinitionId == roles.Camp.HeadquartersDefinitionId)
            .OrderBy(structure => structure.Id)
            .FirstOrDefault();
        Point? center = headquarters is not null ? AiGeometry.GetTile(headquarters.Position) : plan.Site?.HeadquartersAnchor;
        if (center is not Point camp)
        {
            return false;
        }

        AiOilPatchObservation[] free = situation.Snapshot.OilPatches.Where(IsUsable).ToArray();
        bool expired = _searchCenter != camp || situation.CurrentTick - _searchTick >= RouteRefreshTicks;
        if (!expired && (_reachableSourceId is null || free.Any(patch => patch.Id == _reachableSourceId)))
        {
            return _reachableSourceId is not null;
        }

        _searchCenter = camp;
        _searchTick = situation.CurrentTick;
        _reachableSourceId = FindReachableSource(world, roles, camp, free);
        return _reachableSourceId is not null;
    }

    /// <summary>Finds the nearest free source from which a mobile extractor reaches the camp within the route cost.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="headquarters">The headquarters anchor.</param>
    /// <param name="free">The usable free sources.</param>
    /// <returns>The source, or null when none is within reach.</returns>
    private static Guid? FindReachableSource(AiWorldView world, HeliumRoles roles, Point headquarters,
        IEnumerable<AiOilPatchObservation> free)
    {
        Rectangle camp = BuildingDefinitionCatalog.Get(roles.Camp.HeadquartersDefinitionId).Footprint
            .GetTileBounds(headquarters.X, headquarters.Y);
        camp.Inflate(1, 1);
        int maximumTiles = ReachableOilRouteCost / OrthogonalStepCost;
        AiSpatialQueries spatial = world.CreateSpatialQueries(ignoreFogOfWar: true);
        foreach (AiOilPatchObservation patch in free
            .Select(patch => (Patch: patch, Tile: AiGeometry.GetTile(patch.Position)))
            .Where(source => GetDistanceToRectangle(source.Tile, camp) <= maximumTiles)
            .OrderBy(source => GetDistanceToRectangle(source.Tile, camp))
            .ThenBy(source => source.Patch.Id)
            .Select(source => source.Patch))
        {
            AiPathCostMap routes = spatial.FindPathCosts(roles.MobileOilExtractorDefinitionId,
                AiGeometry.GetTile(patch.Position), ReachableOilRouteCost);
            if (routes.GetReachedAnchors(camp).Any())
            {
                return patch.Id;
            }
        }

        return null;
    }

    /// <summary>Gets whether an extractor can be deployed on a source: it is free, not burning and has oil.</summary>
    /// <param name="patch">The oil source.</param>
    /// <returns>Whether the source is usable.</returns>
    private static bool IsUsable(AiOilPatchObservation patch) =>
        !patch.IsOccupied && !patch.IsBurning && (patch.IsOilUnlimited || patch.OilContent > 0);

    /// <summary>Gets the Chebyshev distance of a tile to a rectangle, the fewest steps a route needs.</summary>
    /// <param name="tile">The tile.</param>
    /// <param name="rectangle">The rectangle.</param>
    /// <returns>The distance in tiles, zero inside the rectangle.</returns>
    private static int GetDistanceToRectangle(Point tile, Rectangle rectangle)
    {
        int column = Math.Max(Math.Max(rectangle.Left - tile.X, tile.X - (rectangle.Right - 1)), 0);
        int row = Math.Max(Math.Max(rectangle.Top - tile.Y, tile.Y - (rectangle.Bottom - 1)), 0);
        return Math.Max(column, row);
    }

    /// <summary>Gets whether a paired power station is finished.</summary>
    /// <param name="powerStationId">The paired power station, or null.</param>
    /// <param name="powerStations">The standing power stations.</param>
    /// <returns>Whether the power station exists and is operational.</returns>
    private static bool IsOperational(Guid? powerStationId, Dictionary<Guid, AiStructureObservation> powerStations) =>
        powerStationId is Guid id && powerStations.TryGetValue(id, out AiStructureObservation? station) &&
        station.State == StructureState.Operational;

    /// <summary>Gets whether a production order for one product still runs.</summary>
    /// <param name="order">The own production order.</param>
    /// <param name="definitionId">The product definition.</param>
    /// <returns>Whether the order makes the product and has units left.</returns>
    private static bool IsRunning(AiProductionOrderObservation order, int definitionId) =>
        order.Kind == ProductionOrderKind.Product && order.DefinitionId == definitionId && order.RemainingCount > 0;

    /// <summary>Gets the Manhattan distance of two positions in pixels.</summary>
    /// <param name="first">The first position.</param>
    /// <param name="second">The second position.</param>
    /// <returns>The distance in whole pixels.</returns>
    private static long GetManhattanPixels(FixedVector2 first, FixedVector2 second) =>
        Math.Abs(first.X.RawValue - second.X.RawValue) + Math.Abs(first.Y.RawValue - second.Y.RawValue) >>
        Fixed64.FractionalBits;
}
