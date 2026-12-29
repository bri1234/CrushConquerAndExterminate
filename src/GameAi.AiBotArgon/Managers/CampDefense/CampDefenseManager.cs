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
using GameAi.AiBotArgon.Managers.Combat;
using GameAi.AiBotArgon.Managers.Opening;
using GameAi.AiBotArgon.Managers.Production;
using GameAi.AiBotArgon.Managers.Scout;
using GameAi.AiBotArgon.Managers.Strategy;
using GameAi.AiBotArgon.Managers.Units;
using GameAi.AiBotArgon.Perception;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.CampDefense;

/// <summary>Staffs the camp approaches, answers threats in proportion to their strength, and hunts intruders.</summary>
/// <remarks>
/// Defenders hold posts at the camp approaches, and the remaining ones wait in a reserve around the
/// headquarters; those the reserve has no room for take the free approach posts nearest to the
/// headquarters. Each approach and the inner camp form an area whose threat is measured as combat
/// strength. A threatened area receives defenders until they outmatch the threat together with the
/// area's towers; what its posts cannot hold, the gathered reserve brings. An approach that the whole
/// camp cannot match is given up, and its defenders fall back to the inner camp together. Approach
/// defenders fight within a leash around their post and their area, while the reserve hunts every
/// intruder inside the camp. Damage without a visible attacker sends one defender to look. A single strong enemy,
/// such as a bunker reward, is attacked only by all defenders around it at once, and only when they destroy it
/// together; otherwise they keep out of its reach.
/// <para>
/// This manager owns the defenders and coordinates the planners in decision order. Post planning, assignment,
/// threat assessment, engagement memory, command emission and production each retain their own state.
/// </para>
/// </remarks>
public sealed class CampDefenseManager : GameManager, IUnitOrderOwner, IUnitOwner, IProductionOrderClient
{
    private readonly UnitOrderBook _unitOrders = new();
    private readonly DefenderRecovery _recovery = new();
    private readonly TrafficLanes _lanes = new();

    /// <summary>The other managers' units sent off the lane of a vehicle driving to its site.</summary>
    private readonly TrafficYield _trafficYield = new();

    /// <summary>The defenders handed to the combat manager in the current decision.</summary>
    private readonly HashSet<Guid> _releasedUnitIds = [];
    private readonly CampDefensePosts _posts;
    private readonly CampDefenseThreats _threats;
    private readonly DefenderAssignments _assignments;
    private readonly CampDefenseOrders _orders;
    private readonly CampDefenseReinforcements _reinforcements;

    /// <summary>Creates the camp's cooperating planners while keeping unit ownership in this manager.</summary>
    public CampDefenseManager()
    {
        _posts = new CampDefensePosts(_lanes);
        _threats = new CampDefenseThreats(_posts, _recovery);
        _assignments = new DefenderAssignments(_posts, _threats, _recovery);
        _orders = new CampDefenseOrders(_posts, _threats, _assignments, _recovery);
        _reinforcements = new CampDefenseReinforcements(_posts, _threats, _assignments, _recovery);
    }

    /// <summary>Gets the identifiers of units reserved for camp defense.</summary>
    internal IReadOnlySet<Guid> AssignedUnitIds => _unitOrders.AssignedUnitIds;

    /// <summary>Gets the defenders handed to the combat manager in this decision, which it claims in the same decision.</summary>
    internal IReadOnlySet<Guid> ReleasedUnitIds => _releasedUnitIds;

    /// <summary>Gets how many defenders the camp's areas demand in this decision: their minimum and their threats.</summary>
    internal int DefenderDemand { get; private set; }

    /// <summary>Gets whether the camp wants the combat manager's units back, a squad near home included.</summary>
    /// <remarks>
    /// It does so while it has given up an approach, or while intruders stand in the inner camp and the camp lacks
    /// defenders (<see cref="LacksDefenders"/>). Intruders the camp's own defenders outmatch do not recall the army:
    /// with several enemies, a single enemy unit, often an unarmed one, stood in the inner camp in a third of the
    /// time and held a camp of hundreds of defenders and its army at home.
    /// </remarks>
    internal bool IsRecalling { get; private set; }

    /// <summary>Gets whether a threat demands more defenders than the camp has, so that it wants the waiting army.</summary>
    /// <remarks>
    /// A threat demands more than an area's minimum and the camp has fewer fit defenders than its areas demand. A
    /// squad out on a sortie fights on, because it may be the cause: a squad fighting near the camp raises the
    /// threat of the area it fights in.
    /// </remarks>
    internal bool LacksDefenders { get; private set; }

    /// <summary>Gets whether a defender request waits for its command or ordered defenders have not appeared yet.</summary>
    internal bool HasProductionUnderWay => _reinforcements.HasProductionUnderWay;

    /// <summary>Gets the uncommitted price of a timely opening counter.</summary>
    internal int ResponseCost => _reinforcements.ResponseCost;

    /// <summary>Gets whether a threatened area demands more defenders than its minimum, which makes production urgent.</summary>
    internal bool IsThreatened => _reinforcements.IsThreatened;

    /// <inheritdoc/>
    IReadOnlySet<Guid> IUnitOwner.AssignedUnitIds => AssignedUnitIds;

    /// <summary>Gets the current defense positions for diagnostics.</summary>
    internal IReadOnlyDictionary<Guid, DefensePosition> AssignedPositions => _assignments.Positions;

    /// <summary>Gets the prepared defense positions for diagnostics.</summary>
    internal IReadOnlyList<DefensePosition> AvailablePositions => _posts.Positions;

    /// <summary>Gets active local threats for diagnostics.</summary>
    internal IReadOnlyDictionary<int, CampSectorThreat> ActiveThreats => _threats.Active;

    /// <summary>Gets the defenders that stay off the frontline until they have recovered.</summary>
    internal IReadOnlySet<Guid> RecoveringUnitIds => _recovery.RecoveringUnitIds;

    /// <summary>Gets the defenders currently looking for hidden attackers.</summary>
    internal IReadOnlyCollection<Guid> InvestigatingUnitIds =>
        _orders.InvestigatingUnitIds;

    /// <summary>Gets the defense production requests waiting for execution, at most one per kind of producer.</summary>
    internal IReadOnlyCollection<ProductionRequest> PendingProductions => _reinforcements.PendingProductions;

    /// <summary>Gets the approach that the reserve currently supports, if any.</summary>
    internal int? SupportedAreaId => _orders.Support.AreaId;

    /// <summary>Gets the reserve defenders that currently support an approach.</summary>
    internal IReadOnlySet<Guid> SupportingUnitIds => _orders.Support.SupporterIds;

    /// <summary>Gets whether the supporters have gathered and advance to the supported approach.</summary>
    internal bool IsSupportAdvancing => _orders.Support.IsAdvancing;

    /// <summary>Gets the approaches given up because the whole camp cannot match their threat.</summary>
    internal IReadOnlySet<int> AbandonedAreaIds => _threats.AbandonedAreas;

    /// <inheritdoc/>
    UnitOrder IUnitOrderOwner.OrderUnits(int definitionId, int count) =>
        _unitOrders.OrderUnits(definitionId, count);

    /// <inheritdoc/>
    void IUnitOrderOwner.CancelOrder(UnitOrder order) => _unitOrders.Cancel(order);

    /// <summary>Claims starting combat units and prepares camp positions after tower planning.</summary>
    /// <param name="context">The prepared world and camp plans.</param>
    protected override void OnPrepare(PreparationContext context)
    {
        _reinforcements.ObserveUnits(context.World.OwnUnitObservations.Select(unit => unit.Id));
        if (context.World.CurrentTick == 0)
        {
            // Under fog the scout manager, prepared before, takes one infantry unit as its early scout.
            Guid? earlyScout = context.Manager<ScoutManager>().EarlyScoutId;
            _unitOrders.AssignExistingUnits(context.World.OwnUnitObservations
                .Where(unit => IsCombatUnit(unit) && unit.Id != earlyScout)
                .Select(unit => unit.Id));
        }

        OpeningManager opening = context.Manager<OpeningManager>();
        if (opening.Site is not { } site || opening.Regions is not { } regions)
        {
            if (context.CurrentTick > 0)
            {
                ClaimResumedUnits(context.World, headquarters: null);
            }

            return;
        }

        if (context.CurrentTick > 0)
        {
            ClaimResumedUnits(context.World, site.HeadquartersAnchor);
        }

        _posts.Prepare(context, site, regions);
    }

    /// <summary>Claims the defenders of a resumed match and expects the combat units its running orders still produce.</summary>
    /// <remarks>
    /// A resumed match starts with new managers and units that no manager owns. The camp takes the ground combat units
    /// within <see cref="CampThreatTracker.CampRadiusInTiles"/> of its headquarters, or all of them without a camp; the
    /// combat manager takes the others as its army, and the raids take the aircraft. The combat units still to come
    /// from running orders are claimed as they leave the factory, as the camp's own are, and the camp hands its surplus
    /// to the army as usual.
    /// </remarks>
    /// <param name="world">The world view of the preparation.</param>
    /// <param name="headquarters">The camp's headquarters tile, or null without a camp site.</param>
    private void ClaimResumedUnits(AiWorldView world, Point? headquarters)
    {
        _unitOrders.AssignExistingUnits(world.OwnUnitObservations
            .Where(unit => IsCombatUnit(unit) && unit.Kind != ProductionProductKind.Aircraft &&
                (headquarters is not Point anchor ||
                 Distance(AiGeometry.GetCell(unit.Position), anchor) <= CampThreatTracker.CampRadiusInTiles))
            .Select(unit => unit.Id));
        _reinforcements.ExpectRunningOrders(world);
    }

    /// <inheritdoc/>
    protected override void OnDecide(DecisionContext context)
    {
        _releasedUnitIds.Clear();
        _posts.BeginDecision();
        _unitOrders.Update(context.World, unitId => context.IsOwnedByAnother(this, unitId));
        ClaimReturnedUnits(context);
        _reinforcements.ClaimProducedUnits(context, _unitOrders, this);
        _assignments.RemoveLostUnits(_unitOrders.AssignedUnitIds);

        if (_posts.Positions.Count == 0)
        {
            return;
        }

        bool buildingsChanged = _posts.UpdateKnownBuildings(context);
        if (_lanes.Update(context, _posts.Camp, buildingsChanged))
        {
            _posts.TrafficChanged();
        }

        OpeningManager opening = context.Manager<OpeningManager>();
        BaseManager baseManager = context.Manager<BaseManager>();
        _trafficYield.Update(context, [.. context.World.OwnUnitObservations
            .Where(unit => !_unitOrders.AssignedUnitIds.Contains(unit.Id) &&
                !opening.UnitsClearingSites.Contains(unit.Id) &&
                !baseManager.UnitsClearingBuildingSites.Contains(unit.Id) &&
                MayYield(unit))
            .OrderBy(unit => unit.Id)], _lanes);
        _posts.RefreshPositions(context);

        AiMobileObservation[] defenders = [.. context.World.OwnUnitObservations
            .Where(unit => _unitOrders.AssignedUnitIds.Contains(unit.Id))];
        _recovery.Update(context.World, defenders);
        AiMobileObservation[] units = defenders
            .Where(unit => !opening.UnitsClearingSites.Contains(unit.Id) &&
                !baseManager.UnitsClearingBuildingSites.Contains(unit.Id) &&
                !unit.IsLeavingProducer && unit.ContainerEntityId is null &&
                unit.RepairBayEntityId is null)
            .OrderBy(unit => unit.Id)
            .ToArray();

        _threats.Update(context, units, _assignments.Positions);
        DefenderDemand = _posts.Sectors.Keys.Sum(_threats.Demand);
        bool demandsMore = _posts.Sectors.Values.Any(sector =>
            _threats.Demand(sector.Id) > CampDefenseThreats.MinimumOf(sector));
        bool isCampLost = context.Manager<StrategyManager>().IsCampLost;
        LacksDefenders = !isCampLost && demandsMore && units.Count(_recovery.IsFitForFrontline) < DefenderDemand;
        IsRecalling = !isCampLost &&
            (_threats.AbandonedAreas.Count > 0 ||
             (_threats.Active.ContainsKey(CampThreatTracker.InnerAreaId) && LacksDefenders));
        if ((isCampLost || !demandsMore) && ReleaseSurplus(context, units, isCampLost))
        {
            units = [.. units.Where(unit => !_releasedUnitIds.Contains(unit.Id))];
            defenders = [.. defenders.Where(unit => !_releasedUnitIds.Contains(unit.Id))];
            _recovery.Update(context.World, defenders);
        }

        _assignments.Update(context, units, _orders.IsInvestigating);
        _orders.UpdateSupport(context, units);
        HashSet<Guid> commanded = _orders.IssueEngagementOrders(context, units);
        _orders.IssueInvestigationOrders(context, units, commanded);
        _recovery.IssueRepairOrder(context, units, commanded);
        _orders.IssuePositionOrders(context, units, commanded);
        _reinforcements.Request(context, opening, defenders, _unitOrders, this);
    }

    /// <summary>Checks whether a tile lies on a lane the camp keeps free for its traffic.</summary>
    /// <param name="tile">The tile.</param>
    /// <returns>True when units waiting on the tile would stand in the way of tankers or mobile extractors.</returns>
    internal bool IsOnTrafficLane(Point tile) => _lanes.Blocks(new Rectangle(tile.X, tile.Y, 1, 1));

    /// <summary>Gets the other managers' units that yield to a vehicle driving to its site (<see cref="TrafficYield"/>).</summary>
    internal IReadOnlyCollection<Guid> UnitsYieldingToTraffic => _trafficYield.UnitIds;

    /// <summary>Gets a number that changes whenever the lanes of the vehicles driving to their sites change.</summary>
    internal int TripLaneVersion => _lanes.TripVersion;

    /// <summary>Checks whether an area covers the lane of a mobile extractor or headquarters driving to its site.</summary>
    /// <param name="area">The tiles of the area.</param>
    /// <returns>True when units waiting there would stand in the way of such a vehicle.</returns>
    internal bool IsOnTripLane(Rectangle area) => _lanes.BlocksTrip(area);

    /// <summary>Checks whether a unit may move aside for a mobile extractor or headquarters.</summary>
    /// <param name="unit">An own unit outside the camp defense.</param>
    /// <returns>True for available ground units, including parked tankers without an active job.</returns>
    private static bool MayYield(AiMobileObservation unit) =>
        !unit.IsAirborne && unit.Kind != ProductionProductKind.Aircraft && unit.ContainerEntityId is null &&
        unit.RepairBayEntityId is null && !unit.IsLeavingProducer &&
        (!unit.IsOilTanker || unit.TankerState == TankerState.Idle && unit.Position == unit.Destination) &&
        !AiDeployableVehicles.IsMobileOilExtractor(unit.DefinitionId) &&
        !AiDeployableVehicles.IsMobileHeadquarters(unit.DefinitionId);

    /// <summary>Checks whether a unit footprint covers a lane the camp keeps free for its traffic.</summary>
    /// <param name="footprint">The tiles of the unit's footprint.</param>
    /// <returns>True when a unit waiting there would stand in the way of the camp's vehicles.</returns>
    internal bool IsOnTrafficLane(Rectangle footprint) => _lanes.Blocks(footprint);

    /// <summary>
    /// Takes back the units the combat manager returned in the previous decision and the early scout the scout manager
    /// gave back in this one.
    /// </summary>
    /// <param name="context">The current decision.</param>
    private void ClaimReturnedUnits(DecisionContext context)
    {
        Guid[] returned = [.. context.Manager<CombatManager>().ReturnedUnitIds
            .Concat(context.Manager<ScoutManager>().ReturnedUnitIds)
            .Where(unitId => !context.IsOwnedByAnother(this, unitId) &&
                context.World.OwnUnitObservations.Any(unit => unit.Id == unitId))
            .Order()];
        _unitOrders.AssignExistingUnits(returned);
        _reinforcements.ObserveUnits(returned);
    }

    /// <summary>
    /// Hands the fit defenders beyond the areas' demand and <see cref="DefenderRelease.ReleaseMargin"/> to the combat manager while it
    /// wants units and the camp does not recall them, the strongest first and only as many as the army has room for.
    /// A lost camp hands over every unit the army accepts.
    /// </summary>
    /// <remarks>
    /// The caller hands nothing over while a threat demands more than an area's minimum: a demand that rises again
    /// would take the units back at once. The army then forms from its own production.
    /// </remarks>
    /// <param name="context">The current decision.</param>
    /// <param name="units">The defenders available for orders.</param>
    /// <param name="isCampLost">Whether the player has lost its camp (<see cref="StrategyManager.IsCampLost"/>).</param>
    /// <returns>True when defenders were handed over.</returns>
    private bool ReleaseSurplus(DecisionContext context, IReadOnlyList<AiMobileObservation> units, bool isCampLost)
    {
        CombatManager combat = context.Manager<CombatManager>();
        if (!combat.WantsUnits || IsRecalling)
        {
            return false;
        }

        AiMobileObservation[] candidates = isCampLost
            ? [.. units.Where(combat.Accepts)]
            : [.. units.Where(unit => _recovery.IsFitForFrontline(unit) && !_orders.Support.SupporterIds.Contains(unit.Id) &&
                !_orders.IsInvestigating(unit.Id) && combat.Accepts(unit))];
        int room = isCampLost ? candidates.Length : combat.Room(combat.AssignedUnitIds.Count);
        Guid[] released = DefenderRelease.Select(candidates, isCampLost, DefenderDemand, room);
        if (released.Length == 0)
        {
            return false;
        }

        _unitOrders.Release(released);
        _releasedUnitIds.UnionWith(released);
        _assignments.RemoveLostUnits(_unitOrders.AssignedUnitIds);
        Record(context.World, "ReleaseDefenders", isCampLost ? "the camp is lost, so every unit joins the army"
                : "combat wants units and the camp keeps its demand and a margin",
            values: new Dictionary<string, object?>
            {
                ["released"] = released.Length,
                ["kept"] = units.Count - released.Length,
                ["demand"] = isCampLost ? -DefenderRelease.ReleaseMargin : DefenderDemand,
            });
        return true;
    }

    /// <inheritdoc/>
    internal override void DescribeState(ICollection<AiStateEntry> entries)
    {
        entries.Add(State("CampDefense", new Dictionary<string, object?>
        {
            ["sectors"] = _posts.Sectors.Count,
            ["positions"] = _posts.Positions.Count,
            ["assignedDefenders"] = _unitOrders.AssignedUnitIds.Count,
            ["recoveringDefenders"] = _recovery.RecoveringUnitIds.Count,
            ["defenderDemand"] = DefenderDemand,
            ["lacksDefenders"] = LacksDefenders,
            ["isRecalling"] = IsRecalling,
            ["threatenedAreas"] = _threats.DescribeThreats(),
            ["abandonedAreaIds"] = _threats.AbandonedAreas.Order().ToArray(),
            ["supportedAreaId"] = _orders.Support.AreaId,
        }));

        foreach (AiMobileObservation unit in _recovery.Observed)
        {
            entries.Add(State("Recovering", new Dictionary<string, object?>
            {
                ["unitId"] = unit.Id,
                ["healthPercent"] = DefenderRecovery.HealthPercent(unit),
                ["repairBayState"] = unit.RepairBayState.ToString(),
                ["blockedTicks"] = unit.BlockedMovementTicks,
                ["tile"] = AiGeometry.GetTile(unit.Position),
            }));
        }

        foreach (ProductionRequest request in _reinforcements.PendingProductions)
        {
            entries.Add(State("PendingDefenders", new Dictionary<string, object?>
            {
                ["requestId"] = request.Id,
                ["definitionId"] = request.DefinitionId,
                ["quantity"] = request.Quantity,
                ["class"] = request.Class.ToString(),
            }));
        }
    }

    /// <summary>Gets whether a mobile unit has a usable combat weapon.</summary>
    private static bool IsCombatUnit(AiMobileObservation unit) =>
        CombatLoadoutResolver.TryResolve(unit.DefinitionId, unit.PrototypeConfigurationWord,
            out CombatDefinition? definition) && definition.IsArmed && definition.HasUsableRange;

    /// <summary>Gets the Chebyshev distance between two unit anchors.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));

    /// <inheritdoc/>
    void IProductionOrderClient.OnCommandResult(Guid requestId, AiCommandResult result) =>
        _reinforcements.OnCommandResult(requestId, result);
}
