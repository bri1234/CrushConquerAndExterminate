/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;

namespace GameCoreLib.Ai;

/// <summary>
/// Provides bounded spatial rule queries using only information legal for one AI player.
/// </summary>
/// <remarks>
/// One instance is valid only during its synchronous <see cref="IPlayerAi.Think"/> call and must
/// not be retained or shared with another thread. Returned paths and evaluations are immutable and
/// may be retained.
/// </remarks>
public sealed class AiSpatialQueries
{
    /// <summary>Counts path searches on this thread for synchronous simulation benchmarks.</summary>
    public static long PathSearches => AiPathfinder.PathSearches;

    private readonly AiSpatialKnowledge _knowledge;
    private readonly AiPathfinder _paths;
    private readonly AiPlacementQueries _placement;
    private readonly AiCombatQueries _combat;

    /// <summary>
    /// Creates the query service for one decision snapshot.
    /// </summary>
    /// <param name="state">The current authoritative state.</param>
    /// <param name="playerId">The observing player identifier.</param>
    /// <param name="mapView">The immutable terrain and visibility snapshot.</param>
    /// <param name="decisionScope">The synchronous decision lifetime.</param>
    /// <param name="ignoreFogOfWar">
    /// Whether every entity counts as known and every tile as observable.
    /// </param>
    internal AiSpatialQueries(
        LockstepGameState state,
        int playerId,
        AiMapView mapView,
        AiDecisionScope decisionScope,
        bool ignoreFogOfWar = false)
    {
        _knowledge = new AiSpatialKnowledge(state, playerId, mapView, decisionScope, ignoreFogOfWar);
        _paths = new AiPathfinder(_knowledge);
        _placement = new AiPlacementQueries(_knowledge);
        _combat = new AiCombatQueries(_knowledge);
    }

    /// <summary>
    /// Gets a fingerprint of everything the route searches of these queries depend on besides the static terrain:
    /// the known structure obstacles and the unexplored tiles.
    /// </summary>
    /// <remarks>
    /// The route searches of two decisions of the same player and fog mode with equal fingerprints return the same
    /// results, so a computer player may keep a cost map for as long as the fingerprint stays the same instead of
    /// searching again in every decision.
    /// </remarks>
    public ulong RouteFingerprint => _knowledge.RouteFingerprint;

    /// <summary>
    /// Determines whether static terrain accepts a unit definition and its complete footprint.
    /// </summary>
    /// <param name="unitDefinitionId">The stable unit-definition identifier.</param>
    /// <param name="anchor">The prospective anchor tile.</param>
    /// <returns>Whether the footprint is inside the map and passable on terrain alone.</returns>
    public bool IsTerrainPassable(int unitDefinitionId, Point anchor) =>
        _knowledge.IsTerrainPassable(unitDefinitionId, anchor);

    /// <summary>
    /// Searches for a route through explored terrain and legally known static obstacles.
    /// </summary>
    /// <param name="unitDefinitionId">The stable unit-definition identifier.</param>
    /// <param name="start">The starting anchor tile.</param>
    /// <param name="target">The requested target anchor tile.</param>
    /// <param name="maximumExpandedNodes">The positive deterministic work budget.</param>
    /// <returns>The route status and its octile movement cost when reachable.</returns>
    public AiPathQueryResult FindPathCost(
        int unitDefinitionId,
        Point start,
        Point target,
        int maximumExpandedNodes = 4096) =>
        _paths.FindPathCost(unitDefinitionId, start, target, maximumExpandedNodes);

    /// <summary>
    /// Searches for a complete route through explored terrain and legally known static obstacles.
    /// </summary>
    /// <param name="unitDefinitionId">The stable unit-definition identifier.</param>
    /// <param name="start">The starting anchor tile.</param>
    /// <param name="target">The requested target anchor tile.</param>
    /// <param name="maximumExpandedNodes">The positive deterministic work budget.</param>
    /// <param name="stepPenalty">
    /// What entering a tile costs beyond the movement, never negative, or null for nothing.
    /// </param>
    /// <returns>The route status, cost, and complete tile sequence when reachable.</returns>
    public AiPathResult FindPath(
        int unitDefinitionId,
        Point start,
        Point target,
        int maximumExpandedNodes = 4096,
        Func<Point, int>? stepPenalty = null) =>
        _paths.FindPath(unitDefinitionId, start, target, maximumExpandedNodes, stepPenalty);

    /// <summary>
    /// Calculates the cheapest known route cost from one start anchor to every anchor within a
    /// cost limit.
    /// </summary>
    /// <remarks>
    /// This applies exactly the movement rules of <see cref="FindPath"/>, but expands in all
    /// directions instead of towards one target. A planner comparing many destinations from the
    /// same start therefore pays for one search instead of one search per destination.
    /// </remarks>
    /// <param name="unitDefinitionId">The stable unit-definition identifier.</param>
    /// <param name="start">The starting anchor tile.</param>
    /// <param name="maximumCost">The inclusive cost limit in path-cost units.</param>
    /// <returns>The costs of all reached anchors; empty when the start itself is unusable.</returns>
    public AiPathCostMap FindPathCosts(int unitDefinitionId, Point start, int maximumCost) =>
        _paths.FindPathCosts(unitDefinitionId, start, maximumCost);

    /// <summary>
    /// Calculates the cheapest known route cost from one start anchor to each of some target anchors within a cost
    /// limit.
    /// </summary>
    /// <remarks>
    /// The search is the one of <see cref="FindPathCosts(int, Point, int)"/>, and every target gets the cost the cost
    /// map would report for it. The search stops once the cost of every target is final, so a few nearby targets cost
    /// a fraction of a search over the whole cost limit.
    /// </remarks>
    /// <param name="unitDefinitionId">The stable unit-definition identifier.</param>
    /// <param name="start">The starting anchor tile.</param>
    /// <param name="maximumCost">The inclusive cost limit in path-cost units.</param>
    /// <param name="targets">The anchors whose costs are wanted; they may lie outside the map.</param>
    /// <returns>The cost of every target in the given order, or null where it is not reached within the limit.</returns>
    public int?[] FindPathCosts(int unitDefinitionId, Point start, int maximumCost, IReadOnlyList<Point> targets) =>
        _paths.FindPathCosts(unitDefinitionId, start, maximumCost, targets);

    /// <summary>
    /// Evaluates current building placement without revealing hidden occupancy or oil sources.
    /// </summary>
    /// <param name="buildingDefinitionId">The stable building-definition identifier.</param>
    /// <param name="position">The prospective world position.</param>
    /// <returns>The placement status from the observing player's perspective.</returns>
    public AiBuildingPlacementStatus EvaluateBuildingPlacement(
        int buildingDefinitionId,
        FixedVector2 position) =>
        _placement.EvaluateBuildingPlacement(buildingDefinitionId, position);

    /// <summary>Evaluates a missing headquarters site without requiring construction range.</summary>
    /// <param name="buildingDefinitionId">The headquarters definition.</param>
    /// <param name="position">The prospective reconstruction position.</param>
    /// <returns>The placement status based on legally observable terrain and entities.</returns>
    public AiBuildingPlacementStatus EvaluateHeadquartersReconstruction(int buildingDefinitionId, FixedVector2 position) =>
        _placement.EvaluateHeadquartersReconstruction(buildingDefinitionId, position);

    /// <summary>Evaluates a visible building site after treating own mobile units as moved away.</summary>
    /// <remarks>The usual construction range, terrain, oil, and known static occupancy rules still apply.</remarks>
    /// <param name="buildingDefinitionId">The building definition.</param>
    /// <param name="position">The prospective construction position.</param>
    /// <returns>Whether the site would be legal after own mobile units leave it.</returns>
    public AiBuildingPlacementStatus EvaluateBuildingPlacementAfterMovingOwnUnits(
        int buildingDefinitionId,
        FixedVector2 position) =>
        _placement.EvaluateBuildingPlacementAfterMovingOwnUnits(buildingDefinitionId, position);

    /// <summary>
    /// Determines whether a computer player may reserve a hypothetical building position.
    /// </summary>
    /// <remarks>
    /// This planning query deliberately omits construction range and the observing player's mobile
    /// units. It applies terrain, bounds, known oil, and legally known static or foreign occupancy
    /// without consulting hidden entities. The caller must validate the site again before issuing
    /// a real construction command.
    /// </remarks>
    /// <param name="buildingDefinitionId">The stable building-definition identifier.</param>
    /// <param name="position">The prospective world position.</param>
    /// <returns>Whether the position can be reserved using the player's current knowledge.</returns>
    public bool CanPlanBuilding(int buildingDefinitionId, FixedVector2 position) =>
        _placement.CanPlanBuilding(buildingDefinitionId, position);

    /// <summary>
    /// Evaluates whether an owned deployable vehicle may transform at one position.
    /// </summary>
    /// <remarks>
    /// This is the deployment counterpart of <see cref="EvaluateBuildingPlacement"/>, and it is
    /// not the same query: the deploying vehicle is excluded from the occupancy check, so a
    /// candidate the vehicle already stands on is answered on its merits instead of being
    /// rejected by the vehicle itself. Without that a computer player cannot score sites at all.
    /// </remarks>
    /// <param name="vehicleId">The owned deployable vehicle.</param>
    /// <param name="position">The prospective replacement-building position.</param>
    /// <returns>The deployment status from the observing player's perspective.</returns>
    public AiBuildingPlacementStatus EvaluateDeploymentSite(Guid vehicleId, FixedVector2 position) =>
        _placement.EvaluateDeploymentSite(vehicleId, position);

    /// <summary>
    /// Evaluates whether an aircraft may touch down on one tile without revealing hidden state.
    /// </summary>
    /// <remarks>
    /// Aircraft cross every terrain but land only where a ground vehicle could stand, so a
    /// destination that forbids landing has to be replaced by the bot before it moves there.
    /// </remarks>
    /// <param name="unitDefinitionId">The stable aircraft-definition identifier.</param>
    /// <param name="anchor">The prospective landing anchor tile.</param>
    /// <param name="landingAircraftId">
    /// The aircraft allowed to occupy the result, so that a parked aircraft does not block itself.
    /// </param>
    /// <returns>The landing status from the observing player's perspective.</returns>
    public AiLandingSiteStatus EvaluateLandingSite(
        int unitDefinitionId,
        Point anchor,
        Guid? landingAircraftId = null) =>
        _placement.EvaluateLandingSite(unitDefinitionId, anchor, landingAircraftId);

    /// <summary>
    /// Evaluates every usable weapon channel of an owned attacker against a currently visible
    /// entity without exposing either live entity.
    /// </summary>
    /// <param name="attackerId">The owned mobile unit or defensive structure.</param>
    /// <param name="targetId">The currently visible prospective target.</param>
    /// <returns>The channel readiness and current cooldowns.</returns>
    public AiAttackEvaluation EvaluateAttack(Guid attackerId, Guid targetId) =>
        _combat.EvaluateAttack(attackerId, targetId);

    /// <summary>
    /// Evaluates every usable weapon channel of an owned attacker against a ground position.
    /// </summary>
    /// <param name="attackerId">The owned mobile unit or defensive structure.</param>
    /// <param name="position">The prospective ground target in world pixels.</param>
    /// <returns>The channel readiness and current cooldowns.</returns>
    public AiAttackEvaluation EvaluateGroundAttack(Guid attackerId, FixedVector2 position) =>
        _combat.EvaluateGroundAttack(attackerId, position);

    /// <summary>Checks range and line of fire from a prospective tower position to a ground access route.</summary>
    /// <remarks>Unknown firing lines are rejected unless this query explicitly permits full-map placement analysis.</remarks>
    /// <param name="definitionId">The catalog tower definition to place.</param>
    /// <param name="position">The proposed tower anchor in world pixels.</param>
    /// <param name="target">The ground position the tower must cover.</param>
    /// <returns>Whether a ground-capable weapon can reach the position under the actual combat rules.</returns>
    public bool CanTowerCoverGround(int definitionId, FixedVector2 position, FixedVector2 target) =>
        _combat.CanTowerCoverGround(definitionId, position, target);

    /// <summary>Checks whether a unit loadout can fire from a prospective position to ground.</summary>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="prototypeConfigurationWord">The mounted prototype configuration, or zero.</param>
    /// <param name="position">The proposed unit anchor in world pixels.</param>
    /// <param name="target">The ground position to cover.</param>
    /// <returns>Whether range and line of fire allow a ground attack.</returns>
    public bool CanUnitCoverGround(int definitionId, int prototypeConfigurationWord,
        FixedVector2 position, FixedVector2 target) =>
        _combat.CanUnitCoverGround(definitionId, prototypeConfigurationWord, position, target);

    /// <summary>
    /// Gets how many legally known enemy weapons currently cover one tile.
    /// </summary>
    /// <remarks>
    /// The map is built on first use from the enemies the observing player currently sees, so a
    /// hidden attacker raises no threat and a bot never pays for a map it does not read.
    /// </remarks>
    /// <param name="tile">The tile to inspect.</param>
    /// <returns>The number of visible enemy attackers whose range covers the tile.</returns>
    public int GetKnownThreat(Point tile) =>
        _combat.GetKnownThreat(tile);
}
