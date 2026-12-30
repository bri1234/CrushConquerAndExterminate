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

using GameAi.AiBotArgon.Managers.Production;
using GameAi.AiBotArgon.Managers.Units;
using GameAi.AiBotArgon.Perception;
using GameAi.BuildingPlacement.CampLayout;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Combat;

/// <summary>Raids the enemy's oil economy with a few aircraft, away from its anti-air.</summary>
/// <remarks>
/// <list type="bullet">
/// <item><description><b>Aircraft:</b> up to <see cref="MaximumAircraft"/>, ordered one at a time in the army's class
/// once the army attacked; the faction's aircraft that deals the most damage to buildings per price. The order does
/// not wait for free resources, because the army spends them in every decision: in the first matrix of two against
/// two, no aircraft was ever ordered. It waits while an outpost is under way: the mobile headquarters needs the
/// aircraft's factory level, and on the low-oil harness of B9 the first aircraft was ordered right after the
/// vehicle in 11 runs, took half of the income it needed, and the camp's last source ran dry before the vehicle was
/// paid. An armed aircraft a technology bunker releases joins them.</description></item>
/// <item><description><b>Parking:</b> the aircraft wait on a tile near the headquarters that keeps
/// <see cref="ParkingClearanceInTiles"/> from every own structure and stays off the camp's traffic lanes. A landed
/// aircraft blocks ground vehicles; on the same harness, aircraft that waited where they had left the factory or
/// landed next to the headquarters kept the mobile headquarters of an outpost in the camp.</description></item>
/// <item><description><b>Target:</b> a remembered enemy tanker, extractor or power station, then any other building,
/// to which the straight flight from the aircraft stays farther than <see cref="AntiAirRadiusInTiles"/> from every
/// remembered enemy that can damage aircraft; the nearest first. Checking only the target let the raids on MLTI_04
/// start and break off 175 times within a minute each, because anti-air stood beside the waiting aircraft.
/// </description></item>
/// <item><description><b>Raid:</b> once <see cref="RaidSize"/> healthy aircraft wait at home, they fly to the target
/// and attack the visible tankers, extractors, power stations and other unarmed buildings around them, the oil
/// economy first. When nothing is left there they take the next target within <see cref="FollowUpRadiusInTiles"/>.
/// </description></item>
/// <item><description><b>Return:</b> as soon as an enemy that can damage aircraft is known within
/// <see cref="AntiAirRadiusInTiles"/> of the aircraft, an aircraft falls below <see cref="ReturnHealthPercent"/> of its
/// health, or no target is left. After anti-air, the next raid waits <see cref="RestTicks"/>.</description></item>
/// </list>
/// </remarks>
internal sealed class AirRaid : IProductionOrderClient
{
    /// <summary>The most aircraft the raids use.</summary>
    internal const int MaximumAircraft = 4;

    /// <summary>The fewest healthy aircraft that start a raid.</summary>
    internal const int RaidSize = 2;

    /// <summary>The distance from a known enemy that can damage aircraft within which a raid does not go.</summary>
    internal const int AntiAirRadiusInTiles = 12;

    /// <summary>The distance from the aircraft within which they attack the visible targets.</summary>
    private const int AttackRadiusInTiles = 10;

    /// <summary>The distance from the last target within which the aircraft take the next one.</summary>
    private const int FollowUpRadiusInTiles = 25;

    /// <summary>The health below which an aircraft makes the raid return, in percent.</summary>
    private const int ReturnHealthPercent = 50;

    /// <summary>The health from which an aircraft starts a raid, in percent.</summary>
    private const int ReadyHealthPercent = 75;

    /// <summary>How close to the parking tile a returning raid counts as back.</summary>
    private const int HomeRadiusInTiles = 6;

    /// <summary>How long no raid starts after one met anti-air: one minute.</summary>
    private const int RestTicks = 60 * GameRules.TicksPerSecond;

    /// <summary>The distance between two checked points of a flight.</summary>
    private const int FlightStepInTiles = 4;

    /// <summary>How long an accepted order may stay invisible before another aircraft is ordered: ten seconds.</summary>
    private const int OrderVisibleTicks = 10 * GameRules.TicksPerSecond;

    /// <summary>The distance from every own structure that the parking tile keeps.</summary>
    private const int ParkingClearanceInTiles = 5;

    /// <summary>The largest distance of the parking tile from the headquarters.</summary>
    private const int ParkingSearchRadiusInTiles = 20;

    /// <summary>How close to the parking tile a waiting aircraft counts as parked.</summary>
    private const int ParkingRadiusInTiles = 3;

    /// <summary>How long a parking tile is kept before it is chosen again: 30 s.</summary>
    private const int ParkingRefreshTicks = 30 * GameRules.TicksPerSecond;

    private readonly HashSet<Guid> _aircraftIds = [];
    private readonly HashSet<Guid> _knownUnitIds = [];
    private readonly SquadOrders _orders = new();
    private readonly SquadOrders _parkingOrders = new();
    private readonly RouteCostCache _routeCosts = new();
    private ProductionRequest? _request;

    /// <summary>The tile the waiting aircraft park on, or null while none is known.</summary>
    private Point? _parking;

    /// <summary>The tick the parking tile was chosen.</summary>
    private int _parkingTick;

    /// <summary>The aircraft that started the current raid; aircraft that arrive later wait at home.</summary>
    private readonly HashSet<Guid> _raidIds = [];

    /// <summary>The tile the raid flies to, or null while the aircraft wait at home.</summary>
    private Point? _target;

    /// <summary>Whether the raid flies home.</summary>
    private bool _isReturning;

    /// <summary>The tick the game accepted the last aircraft order, until the order shows up, or null.</summary>
    private int? _acceptedTick;

    /// <summary>The tick of the raids' last decision; the production manager reports results in the next one.</summary>
    private int _decisionTick;

    /// <summary>The tick from which the next raid may start.</summary>
    private int _restUntilTick;

    /// <summary>Gets the aircraft the raids use.</summary>
    internal IReadOnlySet<Guid> AircraftIds => _aircraftIds;

    /// <summary>Gets the tile the raid flies to, or null while the aircraft wait at home or fly back.</summary>
    internal Point? Target => _isReturning ? null : _target;

    /// <summary>Marks the units present at the start, so that they are never taken for new ones.</summary>
    /// <param name="world">The world view of the preparation.</param>
    /// <remarks>In a resumed match the aircraft stay unknown, so that the first update claims them.</remarks>
    internal void Prepare(AiWorldView world) =>
        _knownUnitIds.UnionWith(world.OwnUnitObservations
            .Where(unit => world.CurrentTick == 0 || unit.Kind != ProductionProductKind.Aircraft)
            .Select(unit => unit.Id));

    /// <summary>Claims new aircraft, orders the next one and leads the raid for one decision.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="owner">The combat manager, which owns the aircraft.</param>
    /// <param name="home">The own headquarters tile, near which the aircraft wait.</param>
    /// <param name="mayProduce">Whether the raids may order aircraft in this decision.</param>
    /// <param name="isOnLane">Tells whether a footprint covers a traffic lane of the camp.</param>
    internal void Update(DecisionContext context, GameManager owner, Point home, bool mayProduce,
        Func<Rectangle, bool> isOnLane)
    {
        AiWorldView world = context.World;
        _decisionTick = context.CurrentTick;
        _aircraftIds.IntersectWith(world.OwnUnitObservations.Select(unit => unit.Id));
        foreach (AiMobileObservation unit in world.OwnUnitObservations.OrderBy(unit => unit.Id))
        {
            if (_knownUnitIds.Add(unit.Id) && unit.Kind == ProductionProductKind.Aircraft &&
                CombatLoadoutResolver.TryResolve(unit.DefinitionId, unit.PrototypeConfigurationWord,
                    out CombatDefinition? combat) &&
                CombatPower.DamageRate(combat, DamageClass.Building, isAirborneTarget: false) > 0 &&
                !context.IsOwnedByAnother(owner, unit.Id))
            {
                _aircraftIds.Add(unit.Id);
            }
        }

        Produce(context, mayProduce);
        AiMobileObservation[] aircraft = [.. world.OwnUnitObservations
            .Where(unit => _aircraftIds.Contains(unit.Id) && !unit.IsServicingBomber)
            .OrderBy(unit => unit.Id)];
        if (aircraft.Length > 0)
        {
            UpdateParking(context, home, isOnLane);
        }

        Lead(context, aircraft, _parking ?? home, isOnLane);
    }

    /// <summary>Chooses the parking tile again when it is old or lies on a traffic lane.</summary>
    private void UpdateParking(DecisionContext context, Point home, Func<Rectangle, bool> isOnLane)
    {
        if (_parking is Point parking && context.CurrentTick - _parkingTick < ParkingRefreshTicks &&
            !isOnLane(ParkingBounds(parking)))
        {
            return;
        }

        _parkingTick = context.CurrentTick;
        _parking = FindParking(context.World, home, isOnLane);
    }

    /// <summary>Finds the tile nearest the headquarters where the aircraft wait out of the way of the camp's vehicles.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="home">The headquarters tile.</param>
    /// <param name="isOnLane">Tells whether a footprint covers a traffic lane of the camp.</param>
    /// <returns>
    /// A tile a ground vehicle reaches from the headquarters, at least <see cref="ParkingClearanceInTiles"/> from every
    /// own structure, whose surroundings within <see cref="ParkingRadiusInTiles"/> stay off the lanes; ties broken by
    /// row and column. Null when none lies within <see cref="ParkingSearchRadiusInTiles"/>.
    /// </returns>
    private Point? FindParking(AiWorldView world, Point home, Func<Rectangle, bool> isOnLane)
    {
        // Aircraft land only where a ground vehicle could stand.
        if (UnitMovement.GroundDefinitionId(world.Faction) is not int ground)
        {
            return null;
        }

        AiSpatialQueries spatial = world.CreateSpatialQueries(ignoreFogOfWar: true);
        AiPathCostMap reach = _routeCosts.Get(spatial, "parking", ground, home,
            () => ExistingCampBuildings.FindTrafficReach(spatial, ground, home, skipEnclosedOrigins: true));
        var nearStructures = new HashSet<Point>();
        foreach (AiStructureObservation structure in world.OwnStructureObservations)
        {
            if (!BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? building))
            {
                continue;
            }

            Point anchor = AiGeometry.GetTile(structure.Position);
            Rectangle bounds = building.Footprint.GetTileBounds(anchor.X, anchor.Y);
            bounds.Inflate(ParkingClearanceInTiles, ParkingClearanceInTiles);
            for (int y = bounds.Top; y < bounds.Bottom; y++)
            {
                for (int x = bounds.Left; x < bounds.Right; x++)
                {
                    nearStructures.Add(new Point(x, y));
                }
            }
        }

        var area = new Rectangle(home.X - ParkingSearchRadiusInTiles, home.Y - ParkingSearchRadiusInTiles,
            2 * ParkingSearchRadiusInTiles + 1, 2 * ParkingSearchRadiusInTiles + 1);
        return reach.GetReachedAnchors(area)
            .Select(reached => reached.Anchor)
            .Where(tile => !nearStructures.Contains(tile) && !isOnLane(ParkingBounds(tile)))
            .OrderBy(tile => Distance(tile, home))
            .ThenBy(tile => tile.Y)
            .ThenBy(tile => tile.X)
            .Select(tile => (Point?)tile)
            .FirstOrDefault();
    }

    /// <summary>Gets the tiles around the parking tile on which waiting aircraft count as parked.</summary>
    private static Rectangle ParkingBounds(Point parking) =>
        new(parking.X - ParkingRadiusInTiles, parking.Y - ParkingRadiusInTiles, 2 * ParkingRadiusInTiles + 1,
            2 * ParkingRadiusInTiles + 1);

    /// <summary>Orders one aircraft at a time while fewer than <see cref="MaximumAircraft"/> exist.</summary>
    private void Produce(DecisionContext context, bool mayProduce)
    {
        AiWorldView world = context.World;
        ProductionManager production = context.Manager<ProductionManager>();
        int? definitionId = mayProduce ? BestAircraft(world) : null;
        int ordered = world.OwnOrders
            .Where(order => order.Kind == ProductionOrderKind.Product && order.DefinitionId == definitionId)
            .Sum(order => order.RemainingCount);
        if (ordered > 0 || context.CurrentTick - _acceptedTick > OrderVisibleTicks)
        {
            _acceptedTick = null;
        }

        // The accepted order shows up a few ticks later; until then a new request would order a second aircraft.
        if (definitionId is not int aircraftId || _aircraftIds.Count + ordered >= MaximumAircraft ||
            _request is null && (ordered > 0 || _acceptedTick is not null))
        {
            if (_request is not null)
            {
                production.Cancel(_request.Id);
                _request = null;
            }

            return;
        }

        if (_request is null)
        {
            _request = new ProductionRequest(Guid.NewGuid(), ProductionRequestKind.Produce, aircraftId, 1,
                BudgetClass.Army);
            world.Decisions.Record(nameof(CombatManager), "RequestAircraft",
                "the army attacked and the raids have fewer aircraft than they use", _request.Id,
                values: new Dictionary<string, object?>
                {
                    ["definitionId"] = aircraftId,
                    ["aircraft"] = _aircraftIds.Count,
                });
        }

        production.Submit(_request, this);
    }

    /// <summary>Gets the lowest vehicle factory level at which the faction has an aircraft for the raids.</summary>
    /// <param name="faction">The faction.</param>
    /// <returns>The level, or null when the faction has no aircraft that damages buildings.</returns>
    internal static int? AircraftLevel(GameSpriteFaction faction) =>
        ProductionDefinitionCatalog.All
            .Where(product => product.Faction == faction && product.Kind == ProductionProductKind.Aircraft &&
                CombatDefinitionCatalog.TryGet(product.DefinitionId, out CombatDefinition? combat) &&
                CombatPower.DamageRate(combat, DamageClass.Building, isAirborneTarget: false) > 0)
            .Select(product => (int?)product.RequiredUpgradeLevel)
            .Min();

    /// <summary>Gets the startable aircraft of the faction with the most damage to buildings per price.</summary>
    private static int? BestAircraft(AiWorldView world) =>
        ProductionDefinitionCatalog.All
            .Where(product => product.Faction == world.Faction && product.Kind == ProductionProductKind.Aircraft &&
                world.CanStart(product.DefinitionId) &&
                CombatDefinitionCatalog.TryGet(product.DefinitionId, out CombatDefinition? combat) &&
                CombatPower.DamageRate(combat, DamageClass.Building, isAirborneTarget: false) > 0)
            .OrderByDescending(product => (long)CombatPower.DamageRate(CombatDefinitionCatalog.Get(product.DefinitionId),
                DamageClass.Building, isAirborneTarget: false) * 1000 / Math.Max(1, product.Cost))
            .ThenBy(product => product.DefinitionId)
            .Select(product => (int?)product.DefinitionId)
            .FirstOrDefault();

    /// <summary>Starts, leads and ends the raid; the aircraft wait and come back to the parking tile.</summary>
    private void Lead(DecisionContext context, AiMobileObservation[] aircraft, Point parking,
        Func<Rectangle, bool> isOnLane)
    {
        AiWorldView world = context.World;
        _raidIds.IntersectWith(aircraft.Select(unit => unit.Id));
        AiMobileObservation[] raid = [.. aircraft.Where(unit => _raidIds.Contains(unit.Id))];
        AiMobileObservation[] waiting = [.. aircraft.Where(unit => !_raidIds.Contains(unit.Id))];
        Point[] antiAir = AntiAir(context.WorldModel);
        if (_target is Point target && raid.Length > 0)
        {
            Point center = Center(raid);
            if (!_isReturning)
            {
                string? reason = antiAir.Any(tile => Distance(tile, center) <= AntiAirRadiusInTiles)
                    ? AntiAirReason
                    : raid.Any(unit => HealthPercent(unit) < ReturnHealthPercent)
                        ? "an aircraft is badly damaged"
                        : null;
                if (reason is null)
                {
                    RaidTarget(context, raid, center, target, antiAir);
                    Park(context, waiting, parking, isOnLane);
                    return;
                }

                Return(world, reason, center);
                if (reason == AntiAirReason)
                {
                    _restUntilTick = context.CurrentTick + RestTicks;
                }
            }

            if (Distance(center, parking) > HomeRadiusInTiles)
            {
                _orders.Move(context, raid, parking);
                Park(context, waiting, parking, isOnLane);
                return;
            }
        }

        _isReturning = false;
        _target = null;
        _raidIds.Clear();
        AiMobileObservation[] ready = [.. aircraft.Where(unit => HealthPercent(unit) >= ReadyHealthPercent)];
        Point? next = ready.Length >= RaidSize && context.CurrentTick >= _restUntilTick
            ? ChooseTarget(context.WorldModel, Center(ready), antiAir, null)
            : null;
        if (next is null)
        {
            Park(context, aircraft, parking, isOnLane);
            return;
        }

        _target = next;
        _raidIds.UnionWith(ready.Select(unit => unit.Id));
        world.Decisions.Record(nameof(CombatManager), "StartRaid",
            "enough healthy aircraft wait and an enemy oil economy lies away from its anti-air",
            values: new Dictionary<string, object?> { ["target"] = next, ["aircraft"] = ready.Length });
        _orders.ResetMove();
        _orders.Move(context, ready, next.Value);
        Park(context, [.. aircraft.Where(unit => !_raidIds.Contains(unit.Id))], parking, isOnLane);
    }

    /// <summary>Lets the aircraft outside the raid wait at the parking tile, off the camp's traffic lanes.</summary>
    private void Park(DecisionContext context, IReadOnlyList<AiMobileObservation> aircraft, Point parking,
        Func<Rectangle, bool> isOnLane) =>
        _parkingOrders.Move(context, [.. aircraft.Where(unit =>
            Distance(AiGeometry.GetTile(unit.Position), parking) > ParkingRadiusInTiles ||
            isOnLane(AiGeometry.GetFootprintBounds(AiGeometry.GetTile(unit.Position),
                UnitDefinitionCatalog.Get(unit.DefinitionId).NavigationSizeInTiles)))], parking);

    /// <summary>Gets the average tile of some aircraft.</summary>
    private static Point Center(IReadOnlyList<AiMobileObservation> aircraft) =>
        new((int)aircraft.Average(unit => AiGeometry.GetTile(unit.Position).X),
            (int)aircraft.Average(unit => AiGeometry.GetTile(unit.Position).Y));

    /// <summary>Attacks the visible targets around the aircraft, or flies on to the target or the next one.</summary>
    private void RaidTarget(DecisionContext context, AiMobileObservation[] aircraft, Point center, Point target,
        Point[] antiAir)
    {
        IReadOnlyList<SquadTarget> visible = [.. SquadTargeting.FindCandidates(context.World, center, aircraft,
                AttackRadiusInTiles)
            .Where(candidate => candidate.Unit is { } unit
                ? unit.IsOilTanker
                : CombatPower.Of(candidate.Structure!, againstAir: true) == 0)
            .OrderBy(candidate => IsOilEconomy(candidate) ? 0 : 1)];
        if (visible.Count > 0)
        {
            _orders.Attack(context, aircraft, visible);
            return;
        }

        if (Distance(center, target) <= SquadTargeting.EngagementRadiusInTiles / 2)
        {
            Point? next = ChooseTarget(context.WorldModel, center, antiAir, FollowUpRadiusInTiles);
            if (next is null || next == target)
            {
                Return(context.World, "no target is left near the raid", center);
                return;
            }

            _target = next;
            target = next.Value;
        }

        _orders.Move(context, aircraft, target);
    }

    /// <summary>The reason a raid returns from anti-air.</summary>
    private const string AntiAirReason = "an enemy that can damage aircraft is near";

    /// <summary>Lets the raid fly home.</summary>
    private void Return(AiWorldView world, string reason, Point center)
    {
        _isReturning = true;
        _orders.ResetMove();
        world.Decisions.Record(nameof(CombatManager), "EndRaid", reason,
            values: new Dictionary<string, object?> { ["target"] = _target, ["center"] = center });
    }

    /// <summary>
    /// Chooses the nearest remembered enemy tanker or building that the aircraft reach away from anti-air, the oil
    /// economy first.
    /// </summary>
    /// <param name="model">The world model with the remembered enemies.</param>
    /// <param name="from">The tile the aircraft fly from, from which the distance counts.</param>
    /// <param name="antiAir">The tiles of the remembered enemies that can damage aircraft.</param>
    /// <param name="radius">The largest distance from <paramref name="from"/>, or null for any.</param>
    /// <returns>The target tile, or null when none qualifies.</returns>
    private static Point? ChooseTarget(WorldModel model, Point from, Point[] antiAir, int? radius)
    {
        IEnumerable<(Point Tile, bool IsOil)> structures = model.EnemyStructures
            .Where(structure => CombatPower.Of(structure, againstAir: true) == 0)
            .Select(structure => (AiGeometry.GetTile(structure.Position), IsOilEconomy(structure.DefinitionId)));
        IEnumerable<(Point Tile, bool IsOil)> tankers = model.EnemyUnits
            .Where(unit => !unit.IsPositionStale && AiEconomy.IsTanker(unit.DefinitionId))
            .Select(unit => (AiGeometry.GetTile(unit.Position), true));
        return structures.Concat(tankers)
            .Where(candidate => (radius is null || Distance(candidate.Tile, from) <= radius) &&
                IsClearFlight(from, candidate.Tile, antiAir))
            .OrderBy(candidate => candidate.IsOil ? 0 : 1)
            .ThenBy(candidate => Distance(candidate.Tile, from))
            .ThenBy(candidate => candidate.Tile.Y)
            .ThenBy(candidate => candidate.Tile.X)
            .Select(candidate => (Point?)candidate.Tile)
            .FirstOrDefault();
    }

    /// <summary>Checks that a straight flight stays farther than the anti-air radius from every known anti-air.</summary>
    /// <param name="from">The tile the flight starts on.</param>
    /// <param name="to">The tile the flight ends on.</param>
    /// <param name="antiAir">The tiles of the remembered enemies that can damage aircraft.</param>
    /// <returns>Whether every checked point of the flight, both ends included, is clear.</returns>
    private static bool IsClearFlight(Point from, Point to, Point[] antiAir)
    {
        int steps = Math.Max(1, Distance(from, to) / FlightStepInTiles);
        for (int step = 0; step <= steps; step++)
        {
            var point = new Point(from.X + (to.X - from.X) * step / steps, from.Y + (to.Y - from.Y) * step / steps);
            if (antiAir.Any(tile => Distance(tile, point) <= AntiAirRadiusInTiles))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets the tiles of the remembered enemies that can damage aircraft.</summary>
    private static Point[] AntiAir(WorldModel model) =>
    [
        .. model.EnemyStructures.Where(structure => CombatPower.Of(structure, againstAir: true) > 0)
            .Select(structure => AiGeometry.GetTile(structure.Position)),
        .. model.EnemyUnits.Where(unit => !unit.IsPositionStale && CombatPower.Of(unit, againstAir: true) > 0)
            .Select(unit => AiGeometry.GetTile(unit.Position)),
    ];

    /// <summary>Checks whether a candidate belongs to the oil economy: a tanker, an extractor or a power station.</summary>
    private static bool IsOilEconomy(SquadTarget candidate) =>
        candidate.Unit?.IsOilTanker ?? IsOilEconomy(candidate.Structure!.DefinitionId);

    /// <summary>Checks whether a building takes oil from a source or from tankers.</summary>
    internal static bool IsOilEconomy(int definitionId) =>
        BuildingDefinitionCatalog.TryGet(definitionId, out BuildingDefinition? building) &&
        (building.AcceptsOilDeliveries || building.RequiresOilPatch);

    /// <summary>Gets a unit's health in percent.</summary>
    private static int HealthPercent(AiMobileObservation unit) =>
        (int)((long)unit.HitPoints * 100 / Math.Max(1, unit.MaximumHitPoints));

    /// <summary>Gets the Chebyshev distance between two tiles.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));

    /// <inheritdoc/>
    void IProductionOrderClient.OnCommandResult(Guid requestId, AiCommandResult result)
    {
        if (result.Accepted && _request?.Id == requestId)
        {
            _request = null;
            _acceptedTick = _decisionTick;
        }
    }
}
