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

using GameAi.AiBotArgon.Managers.CampDefense;
using GameAi.AiBotArgon.Managers.Opening;
using GameAi.AiBotArgon.Managers.Production;
using GameAi.AiBotArgon.Managers.Strategy;
using GameAi.AiBotArgon.Managers.Supply;
using GameAi.AiBotArgon.Managers.Units;
using GameAi.AiBotArgon.Perception;
using GameAi.BuildingPlacement.Headquarters;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Combat;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Combat;

/// <summary>
/// Owns the army, produces it, gathers it at the staging point and leads it as a squad against the attack target.
/// </summary>
/// <remarks>
/// After the opening the strategy names a rally, the place toward which the army gathers, and approves attack
/// targets. The army consists of the units this manager orders through <see cref="ArmyProduction"/> and of the camp
/// defense's surplus: while the manager wants units, the camp hands over every fit defender beyond its areas' demand
/// and a small margin, and the manager claims them in the same decision. The squad gathers at the staging point of
/// the route toward the rally and departs only toward an approved target. A sortie ends when the squad is back at
/// the staging point, and the manager reports its outcome to the strategy for one decision.
/// <para>
/// Units go back to the camp when no rally is left, when they fall below <see cref="RecoveryHealthPercent"/> of their
/// health and can heal, which the camp's recovery and its repair bay then handle, and when the camp needs them. A camp that lacks defenders against a
/// threat gets the waiting units and a gathering squad; a camp that recalls its units also gets a squad within
/// <see cref="RecallRadiusInTiles"/> of the headquarters, and a squad farther away fights on. The returned units are
/// published for one decision, in which the camp defense takes them back.
/// </para>
/// <para>
/// A goal that no ground vehicle reaches but an amphibious one does lies across water. The route then follows the
/// amphibious vehicle's path, only amphibious units belong to the army, and the army produces only those; the camp
/// defense keeps every other unit (<see cref="Accepts"/>).
/// </para>
/// <para>
/// In the endgame, while no attack is approved, the squad and its route are dropped and <see cref="EliminationSearch"/>
/// splits the army into search squads that hunt the remembered enemies and search the map for the rest. A camp that
/// lacks defenders then gets the units without a squad, and a camp that recalls its units also the squads within
/// <see cref="RecallRadiusInTiles"/> of the headquarters.
/// </para>
/// <para>
/// Once the army attacked, a few aircraft raid the enemy's oil economy away from its anti-air (<see cref="AirRaid"/>).
/// They belong to this manager, but not to the army.
/// </para>
/// <para>
/// <see cref="SetAttackTarget"/> sets a target that overrides the strategy, so that tests can lead a squad during
/// the opening.
/// </para>
/// </remarks>
public sealed class CombatManager : GameManager, IUnitOwner
{
    /// <summary>The health below which a unit goes back to the camp defense, whose recovery takes over.</summary>
    private const int RecoveryHealthPercent = 40;

    /// <summary>The distance from the headquarters within which a recalled squad turns back.</summary>
    private const int RecallRadiusInTiles = 60;

    /// <summary>How long a goal without a ground path is not planned again: two minutes.</summary>
    private const int UnreachableRetryTicks = 2 * 60 * GameRules.TicksPerSecond;

    /// <summary>The distance around the staging point that the gathering army covers.</summary>
    private const int StagingAreaRadiusInTiles = 4;

    /// <summary>The route cost within which the army gathers beside a vehicle's trip instead: about 12 tiles.</summary>
    private const int StagingShiftCost = 120;

    /// <summary>How long no trip's lane may cover the planned staging point before the army goes back there: 30 s.</summary>
    private const int StagingReturnTicks = 30 * GameRules.TicksPerSecond;

    /// <summary>The army size at which the army stops growing while no money stays unused.</summary>
    private readonly int _armyLimitUnits;

    /// <summary>
    /// Whether more than <see cref="AttackDecision.IdleResourcesLimit"/> resources stood unused in the last production
    /// decision, so that the army grows beyond its limit (<see cref="ArmyLimit"/>).
    /// </summary>
    private bool _hasIdleResources;

    private readonly HashSet<Guid> _ownedUnitIds = [];
    private readonly HashSet<Guid> _returnedUnitIds = [];
    private readonly ArmyProduction _production = new();
    private readonly EliminationSearch _search = new();
    private readonly AirRaid _airRaid = new();
    private readonly GroundRaid _groundRaid = new();
    private readonly int _earliestAttackTicks;

    /// <summary>The army's units and the raids' aircraft, which no other manager may claim.</summary>
    private readonly HashSet<Guid> _claimedUnitIds = [];

    /// <summary>The own units seen so far, so that only a new unit counts as a bunker's reward.</summary>
    private readonly HashSet<Guid> _seenUnitIds = [];
    private Point? _manualTarget;
    private Point? _attackTarget;
    private Point? _goal;
    private (Point Tile, int Tick)? _unreachableGoal;
    private CombatRoute? _route;

    /// <summary>Whether the route was planned for the approved attack, with the towers known at that time.</summary>
    private bool _isRouteForAttack;
    private Squad? _squad;
    private Point? _sortieTarget;
    private bool _isSearching;

    /// <summary>Whether the route crosses water that only amphibious units pass.</summary>
    private bool _crossesWater;

    /// <summary>The route and trip lanes the staging point was last checked against (<see cref="KeepStagingOffTrips"/>).</summary>
    private (CombatRoute? Route, int LaneVersion) _stagingCheck;

    /// <summary>The planned staging point while the army gathers beside a vehicle's trip, or null.</summary>
    private Point? _plannedStaging;

    /// <summary>The last tick a trip's lane covered the planned staging point.</summary>
    private int _tripSeenTick;

    /// <summary>The value the current sortie destroyed and lost.</summary>
    private readonly SortieLedger _ledger = new();

    /// <summary>Creates the manager.</summary>
    /// <param name="armyLimitUnits">
    /// The army size at which the army stops growing, <see cref="AttackDecision.ArmyLimitUnits"/> or less at a lower
    /// skill level.
    /// </param>
    /// <param name="earliestAttackTicks">The skill's minimum attack time, also applied to ground raids.</param>
    public CombatManager(int armyLimitUnits, int earliestAttackTicks = 0)
    {
        _armyLimitUnits = armyLimitUnits;
        _earliestAttackTicks = earliestAttackTicks;
    }

    /// <summary>Gets the troops available to the strategy. Detached raiders remain claimed by this manager.</summary>
    internal IReadOnlySet<Guid> AssignedUnitIds => _groundRaid.Members.Count == 0
        ? _ownedUnitIds : _ownedUnitIds.Except(_groundRaid.Members).ToHashSet();

    /// <inheritdoc/>
    IReadOnlySet<Guid> IUnitOwner.AssignedUnitIds => _claimedUnitIds;

    /// <summary>Gets the units given back in this decision, which the camp defense claims in the next one.</summary>
    internal IReadOnlySet<Guid> ReturnedUnitIds => _returnedUnitIds;

    /// <summary>Gets whether the manager wants the camp defense's surplus units.</summary>
    internal bool WantsUnits => _manualTarget is not null || _goal is not null || _isSearching;

    /// <summary>Gets whether the army has reached its limit and stops growing.</summary>
    internal bool IsArmyFull => Room(_ownedUnitIds.Count) <= 0;

    /// <summary>Gets how many units the army may still take from the camp or order before it reaches its limit.</summary>
    /// <param name="owned">The units the army owns.</param>
    /// <returns>The free places, counting the ordered units that have not left the factory yet.</returns>
    internal int Room(int owned) => ArmyLimit - owned - _production.ExpectedUnits;

    /// <summary>Gets the army size at which the army stops growing now.</summary>
    /// <remarks>
    /// While more than <see cref="AttackDecision.IdleResourcesLimit"/> resources stay unused, the limit is a third
    /// higher: 120 instead of 90 units at Extreme. Against Helium at Extreme, 22 of 90 runs spent more than five minutes
    /// at the limit, and 15 of them ran out of time. The army there no longer grew while the enemy's did, so it never
    /// reached the superiority for an attack, and in 10 of these timeouts 4000 to 56000 resources piled up. Only the
    /// unused money raises the limit, because armies without a limit jammed in self-play
    /// (<see cref="AttackDecision.ArmyLimitUnits"/>); once the money is spent, the army keeps the units it has and
    /// orders no more.
    /// </remarks>
    internal int ArmyLimit => _hasIdleResources ? _armyLimitUnits + _armyLimitUnits / 3 : _armyLimitUnits;

    /// <summary>Gets the tile the squad attacks, or null while it only gathers.</summary>
    internal Point? AttackTarget => _attackTarget;

    /// <summary>Gets the target of the squad while it is out on a sortie, or null while it gathers.</summary>
    internal Point? SortieTarget => _sortieTarget;

    /// <summary>Gets whether the army produced in the last decision or waited only for the camp's batch.</summary>
    internal bool WantsArmyProduction { get; private set; }

    /// <summary>Gets the number of army batches the game accepted so far.</summary>
    internal int ArmyBatches => _production.AcceptedBatches;

    /// <summary>Gets whether an army request waits for its command or ordered units have not appeared yet.</summary>
    internal bool IsArmyProductionUnderWay => _production.IsUnderWay;

    /// <summary>Gets how the last sortie ended, published for the decision after its end, or null.</summary>
    internal SortieEnd? LastSortieEnd { get; private set; }

    /// <summary>Gets the route toward the attack target or the rally, or null while none is planned.</summary>
    internal CombatRoute? Route => _route;

    /// <summary>Gets the squad, or null while the manager owns no units.</summary>
    internal Squad? Squad => _squad;

    /// <summary>Gets whether the route crosses water, so that only amphibious units join the army.</summary>
    internal bool CrossesWater => _crossesWater;

    /// <summary>Checks whether a unit the camp defense could hand over can follow the army's route.</summary>
    /// <remarks>
    /// The water of a route toward an earlier goal does not count: the route toward a new goal is planned from a unit
    /// of the army, and an army without units, such as the last stand of a lost camp after its amphibious squad fell,
    /// would otherwise never get a ground unit, even for a goal the ground units reach.
    /// </remarks>
    /// <param name="unit">The unit.</param>
    /// <returns>False for a unit that cannot cross the water the route toward the current goal crosses.</returns>
    internal bool Accepts(AiMobileObservation unit) =>
        !_crossesWater || _route?.Target != _goal || UnitMovement.IsAmphibious(unit.DefinitionId);

    /// <summary>Sets or clears a target that overrides the strategy's.</summary>
    /// <param name="target">The tile to attack, or null to follow the strategy again.</param>
    internal void SetAttackTarget(Point? target)
    {
        _manualTarget = target;
        _route = null;
        _squad = null;
        _sortieTarget = null;
    }

    /// <inheritdoc/>
    protected override void OnPrepare(PreparationContext context)
    {
        _production.Prepare(context.World);
        _airRaid.Prepare(context.World);
        _seenUnitIds.UnionWith(context.World.OwnUnitObservations.Select(unit => unit.Id));
        if (context.CurrentTick > 0)
        {
            ClaimResumedArmy(context);
        }
    }

    /// <summary>Takes the ground combat units of a resumed match that the camp defense did not claim as the army.</summary>
    /// <remarks>
    /// The camp defense prepares first and takes the units within its radius; the units outside, often a squad on its
    /// way, form the army, which the strategy sends again.
    /// </remarks>
    /// <param name="context">The preparation of the resumed match.</param>
    private void ClaimResumedArmy(PreparationContext context)
    {
        IReadOnlySet<Guid> camp = context.Manager<CampDefenseManager>().AssignedUnitIds;
        Guid[] army = [.. context.World.OwnUnitObservations
            .Where(unit => unit.Kind != ProductionProductKind.Aircraft && !camp.Contains(unit.Id) &&
                CombatLoadoutResolver.TryResolve(unit.DefinitionId, unit.PrototypeConfigurationWord,
                    out CombatDefinition? combat) && combat.IsArmed && combat.HasUsableRange)
            .Select(unit => unit.Id)];
        _ownedUnitIds.UnionWith(army);
        Record(context.World, "ClaimUnits", "a resumed match; the combat units outside the camp form the army",
            values: new Dictionary<string, object?> { ["units"] = army.Length, ["owned"] = _ownedUnitIds.Count });
    }

    /// <inheritdoc/>
    protected override void OnDecide(DecisionContext context)
    {
        LeadArmy(context);
        _claimedUnitIds.Clear();
        _claimedUnitIds.UnionWith(_ownedUnitIds);
        _claimedUnitIds.UnionWith(_airRaid.AircraftIds);
    }

    /// <summary>Leads the army and the raids for one decision.</summary>
    private void LeadArmy(DecisionContext context)
    {
        AiWorldView world = context.World;
        _returnedUnitIds.Clear();
        LastSortieEnd = null;
        _ownedUnitIds.IntersectWith(world.OwnUnitObservations.Select(unit => unit.Id));
        ClaimReleasedUnits(context);
        ClaimProducedUnits(context);
        ClaimBunkerRewards(context);
        if (_squad is not null)
        {
            _ledger.Observe(world, context.WorldModel,
                [.. OwnedUnits(world).Where(unit => _squad.Members.Contains(unit.Id))], _squad.Center);
        }

        StrategyManager strategy = context.Manager<StrategyManager>();
        CampDefenseManager defense = context.Manager<CampDefenseManager>();
        _airRaid.Update(context, this, Home(context), strategy.Phase is GamePhase.Pressure or GamePhase.Endgame &&
            !defense.HasProductionUnderWay && !context.Manager<SupplyManager>().IsOutpostUnderWay,
            defense.IsOnTrafficLane);
        _attackTarget = _manualTarget ?? strategy.AttackTarget;
        _goal = _attackTarget ?? strategy.RallyTarget;
        UpdateSearchMode(context, strategy);
        bool mayRaid = _attackTarget is null && _goal is not null && !_isSearching && !strategy.IsCampLost &&
            !defense.IsRecalling && !defense.LacksDefenders && !defense.IsThreatened &&
            context.CurrentTick >= _earliestAttackTicks && strategy.Phase != GamePhase.Opening &&
            _squad is { State: SquadState.Gathering };
        if (!mayRaid)
        {
            _groundRaid.Recall(context.World);
        }

        if (_goal is null && !_isSearching)
        {
            Return(context, _ownedUnitIds.ToArray(), "no attack target and no rally");
            WantsArmyProduction = false;
            _production.Update(context, [], [], 0, room: 0);
            _route = null;
            _squad = null;
            return;
        }

        // A lost camp would hand a damaged unit back at once, as it has nowhere left to repair it.
        if (!strategy.IsCampLost)
        {
            ReturnDamagedUnits(context);
        }

        if (defense.IsRecalling || defense.LacksDefenders)
        {
            Recall(context, defense.IsRecalling);
        }

        AiMobileObservation[] owned = OwnedUnits(world);
        ProduceArmy(context, strategy, _goal, owned);
        if (_isSearching)
        {
            _search.Update(context, owned, Home(context));
            return;
        }

        Point goal = _goal!.Value;
        if ((_route?.Target != goal || NeedsAttackRoute(goal)) && owned.Length > 0)
        {
            PlanRoute(context, owned, goal);
        }

        KeepStagingOffTrips(context, defense);

        owned = KeepCrossingUnits(context, owned);
        if (owned.Length == 0)
        {
            if (_sortieTarget is Point target)
            {
                EndSortie(context, target, SortieOutcome.Lost);
            }

            RecordDissolvedSquad(world);
            _squad = null;
            return;
        }

        if (_route?.Target != goal)
        {
            return;
        }

        _squad ??= new Squad(context.CurrentTick);
        _squad.MayRetreat = !strategy.IsCampLost;
        SquadState before = _squad.State;

        // A unit that steps off the lane of a vehicle driving to its site waits there until the vehicle is through.
        owned = [.. owned.Where(unit => !defense.UnitsYieldingToTraffic.Contains(unit.Id))];
        if (mayRaid)
        {
            _groundRaid.Update(context, owned, strategy.MinimumAttackUnits, _airRaid.Target);
            if (_groundRaid.Members.Count > 0)
            {
                owned = [.. owned.Where(unit => !_groundRaid.Members.Contains(unit.Id))];
            }
        }

        _squad.Update(context, _route!, owned, mayDepart: _attackTarget is not null);
        if (_squad.Reinforcements > 0)
        {
            Record(world, "ReinforceSquad", "the units waiting at the staging point outnumber the squad out on its sortie",
                values: new Dictionary<string, object?>
                {
                    ["units"] = _squad.Reinforcements,
                    ["members"] = _squad.Members.Count,
                    ["state"] = _squad.State.ToString(),
                    ["ownPower"] = _squad.OwnPower,
                    ["enemyPower"] = _squad.EnemyPower,
                });
        }

        if (_squad.State != before)
        {
            Record(world, "SquadState", Explain(before, _squad), values: new Dictionary<string, object?>
            {
                ["from"] = before.ToString(),
                ["to"] = _squad.State.ToString(),
                ["members"] = _squad.Members.Count,
                ["memberIds"] = _squad.Members.Order().ToArray(),
                ["center"] = _squad.Center,
                ["ownPower"] = _squad.OwnPower,
                ["enemyPower"] = _squad.EnemyPower,
            });
        }

        if (_squad.IsTargetCleared && before != SquadState.Returning && _squad.State == SquadState.Returning)
        {
            Record(world, "TargetCleared", "nothing the squad knows of is left near the target",
                values: new Dictionary<string, object?> { ["target"] = goal });
            if (_manualTarget == goal)
            {
                _manualTarget = null;
            }
        }

        if (before == SquadState.Gathering && _squad.State != SquadState.Gathering)
        {
            _sortieTarget = goal;
            _ledger.Open();
        }
        else if (before != SquadState.Gathering && _squad.State == SquadState.Gathering && _sortieTarget is Point ended)
        {
            EndSortie(context, ended, _squad.IsTargetCleared ? SortieOutcome.Cleared
                : _squad.Members.Count == 0 ? SortieOutcome.Lost
                : SortieOutcome.Retreated);
        }
    }

    /// <summary>Checks whether a route planned while the army waited has to take the towers of the approval into account.</summary>
    /// <remarks>The rally is often the attack target, and its route can be minutes old when the attack is approved.</remarks>
    private bool NeedsAttackRoute(Point goal)
    {
        if (_attackTarget is null)
        {
            _isRouteForAttack = false;
        }

        return _attackTarget == goal && !_isRouteForAttack && _squad?.State is null or SquadState.Gathering;
    }

    /// <summary>Lets the gathering army wait beside the lane of a vehicle driving to its site, and back afterwards.</summary>
    /// <remarks>
    /// The staging point lies at the camp's exit, and the camp's vehicles leave the camp the same way. On the low-oil
    /// harness of B9, a mobile headquarters for an outpost had to pass through 87 units gathering at the staging point
    /// (MLTI_08, Remnants, start 1); sending them off its lane one by one found no room beside it, and the vehicle
    /// stayed in the camp. While such a lane covers the area around the planned staging point, the army gathers at the
    /// cheapest tile within <see cref="StagingShiftCost"/> whose area stays off every trip's lane, and it comes back once
    /// no trip's lane has covered that area for <see cref="StagingReturnTicks"/>; coming back at once, the army moved
    /// back and forth every few seconds while mobile extractors set off one after the other. This holds while a squad is
    /// out as well, because the units outside it wait at the staging point; the squad keeps its waypoints. A new
    /// staging point is searched only when the route or the trips' lanes changed.
    /// </remarks>
    private void KeepStagingOffTrips(DecisionContext context, CampDefenseManager defense)
    {
        if (_route is null)
        {
            return;
        }

        bool isNewRoute = _stagingCheck.Route != _route;
        if (isNewRoute)
        {
            _plannedStaging = null;
        }

        bool lanesChanged = isNewRoute || _stagingCheck.LaneVersion != defense.TripLaneVersion;
        _stagingCheck = (_route, defense.TripLaneVersion);
        if (_plannedStaging is Point planned)
        {
            if (defense.IsOnTripLane(StagingArea(planned)))
            {
                _tripSeenTick = context.CurrentTick;
            }
            else if (context.CurrentTick - _tripSeenTick >= StagingReturnTicks)
            {
                _route = _route.WithStaging(planned);
                _stagingCheck = (_route, defense.TripLaneVersion);
                _plannedStaging = null;
                Record(context.World, "MoveStaging", "no vehicle has passed the planned staging point for a while",
                    values: new Dictionary<string, object?> { ["staging"] = planned });
                return;
            }
        }

        if (!lanesChanged || !defense.IsOnTripLane(StagingArea(_route.Staging)))
        {
            return;
        }

        Point from = _plannedStaging ?? _route.Staging;
        if (FindStagingBesideTrips(context, defense, from) is not Point beside || beside == _route.Staging)
        {
            return;
        }

        _route = _route.WithStaging(beside);
        _stagingCheck = (_route, defense.TripLaneVersion);
        _plannedStaging = from;
        _tripSeenTick = context.CurrentTick;
        Record(context.World, "MoveStaging", "a vehicle driving to its site passes the staging point",
            values: new Dictionary<string, object?> { ["staging"] = beside, ["planned"] = from });
    }

    /// <summary>Finds the cheapest tile near the planned staging point whose area stays off every trip's lane.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="defense">The camp defense, which knows the lanes.</param>
    /// <param name="planned">The planned staging point.</param>
    /// <returns>The tile, ties broken by row and column, or null when none lies within <see cref="StagingShiftCost"/>.</returns>
    private Point? FindStagingBesideTrips(DecisionContext context, CampDefenseManager defense, Point planned)
    {
        int? definitionId = _crossesWater
            ? UnitMovement.AmphibiousDefinitionId(context.World.Faction)
            : UnitMovement.GroundDefinitionId(context.World.Faction);
        if (definitionId is not int unit)
        {
            return null;
        }

        AiPathCostMap reach = context.World.CreateSpatialQueries(ignoreFogOfWar: true)
            .FindPathCosts(unit, planned, StagingShiftCost);
        int radius = StagingShiftCost / 10 + 1;
        return reach.GetReachedAnchors(new Rectangle(planned.X - radius, planned.Y - radius, 2 * radius + 1,
                2 * radius + 1))
            .Where(reached => !defense.IsOnTrafficLane(reached.Anchor) &&
                !defense.IsOnTripLane(StagingArea(reached.Anchor)))
            .OrderBy(reached => reached.Cost)
            .ThenBy(reached => reached.Anchor.Y)
            .ThenBy(reached => reached.Anchor.X)
            .Select(reached => (Point?)reached.Anchor)
            .FirstOrDefault();
    }

    /// <summary>Gets the tiles around a staging point that the gathering army covers.</summary>
    private static Rectangle StagingArea(Point staging) =>
        new(staging.X - StagingAreaRadiusInTiles, staging.Y - StagingAreaRadiusInTiles,
            2 * StagingAreaRadiusInTiles + 1, 2 * StagingAreaRadiusInTiles + 1);

    /// <summary>Starts the search in the endgame while no attack is approved, and ends it otherwise.</summary>
    /// <remarks>
    /// A sortie that is out when the endgame begins ends first, so the search starts with the units back at the
    /// staging point. The squad and its route are dropped while the army searches.
    /// </remarks>
    private void UpdateSearchMode(DecisionContext context, StrategyManager strategy)
    {
        bool isSearching = _attackTarget is null && strategy.Phase == GamePhase.Endgame;
        if (isSearching == _isSearching)
        {
            return;
        }

        _isSearching = isSearching;
        _route = null;
        _squad = null;
        _search.Clear();
        Record(context.World, isSearching ? "SearchStarted" : "SearchEnded", isSearching
                ? "an enemy is left, but nothing of it is known, so the army searches the map"
                : _attackTarget is not null ? "an attack is approved" : "an enemy structure or start is known again",
            values: new Dictionary<string, object?> { ["owned"] = _ownedUnitIds.Count });
    }

    /// <summary>Claims the defenders the camp defense handed over in this decision.</summary>
    private void ClaimReleasedUnits(DecisionContext context)
    {
        Guid[] released = [.. context.Manager<CampDefenseManager>().ReleasedUnitIds
            .Where(unitId => !context.IsOwnedByAnother(this, unitId))
            .Order()];
        if (released.Length == 0)
        {
            return;
        }

        _ownedUnitIds.UnionWith(released);
        Record(context.World, "ClaimUnits", "the camp defense handed over its surplus",
            values: new Dictionary<string, object?> { ["units"] = released.Length, ["owned"] = _ownedUnitIds.Count });
    }

    /// <summary>Claims the units the army ordered once they leave the factory.</summary>
    private void ClaimProducedUnits(DecisionContext context)
    {
        Guid[] produced = _production.ClaimProduced(context, this);
        if (produced.Length == 0)
        {
            return;
        }

        _ownedUnitIds.UnionWith(produced);
        Record(context.World, "ClaimUnits", "the army's ordered units left the factory",
            values: new Dictionary<string, object?> { ["units"] = produced.Length, ["owned"] = _ownedUnitIds.Count });
    }

    /// <summary>Claims the armed units a technology bunker released, which no factory produces.</summary>
    /// <remarks>
    /// Only a unit that appeared after the start counts: the starting force has armed infantry no factory produces.
    /// </remarks>
    private void ClaimBunkerRewards(DecisionContext context)
    {
        var rewards = new List<Guid>();
        foreach (AiMobileObservation unit in context.World.OwnUnitObservations.OrderBy(unit => unit.Id))
        {
            if (_seenUnitIds.Add(unit.Id) && unit.Kind != ProductionProductKind.Aircraft &&
                !ProductionDefinitionCatalog.TryGet(unit.DefinitionId, out _) &&
                CombatPower.Of(unit, againstAir: false) > 0 && !context.IsOwnedByAnother(this, unit.Id))
            {
                rewards.Add(unit.Id);
            }
        }

        if (rewards.Count == 0)
        {
            return;
        }

        _ownedUnitIds.UnionWith(rewards);
        Record(context.World, "ClaimUnits", "a technology bunker released a unit",
            values: new Dictionary<string, object?> { ["units"] = rewards.Count, ["owned"] = _ownedUnitIds.Count });
    }

    /// <summary>Orders the next batches of the army after the opening while the camp does not recall its units.</summary>
    /// <remarks>
    /// The army spends only what is free in <see cref="BudgetClass.Army"/>, and it waits while a batch of the camp
    /// defense is under way, because the game adds equal products to one order and the camp would claim the army's
    /// units. Without a threat the camp waits for the army's next batch after each of its own
    /// (<see cref="WantsArmyProduction"/>, <see cref="ArmyBatches"/>, <see cref="IsArmyProductionUnderWay"/>), so that
    /// the two take turns; a threat makes the camp's requests urgent, and their class comes first. The army also
    /// produces while the camp recalls its units or lacks defenders: the camp then has the army's units, often more
    /// than it needs, and money left unused otherwise piled up for minutes. With the units it owns and expects, the
    /// army stops at its limit (<see cref="AttackDecision.ArmyLimitUnits"/> at Extreme, a third more while money
    /// stays unused, <see cref="ArmyLimit"/>); the camp then fills its posts up to its safety maximum, and the rest of
    /// the money goes to the other classes.
    /// </remarks>
    private void ProduceArmy(DecisionContext context, StrategyManager strategy, Point? goal,
        IReadOnlyList<AiMobileObservation> owned)
    {
        _hasIdleResources = ProductionBudget.Uncommitted(context.World) > AttackDecision.IdleResourcesLimit;
        CampDefenseManager defense = context.Manager<CampDefenseManager>();
        WantsArmyProduction = strategy.Phase != GamePhase.Opening;
        int room = WantsArmyProduction && !defense.HasProductionUnderWay ? Room(owned.Count) : 0;
        int freeResources = context.Manager<ProductionManager>().FreeResources(context.World, BudgetClass.Army);
        _production.Update(context, ArmyThreats.ExpectedEnemies(context.WorldModel, goal), owned, freeResources, room,
            amphibiousOnly: _crossesWater);
    }

    /// <summary>Gives the units that cannot cross the route's water back to the camp defense.</summary>
    /// <returns>The units that stay in the army.</returns>
    private AiMobileObservation[] KeepCrossingUnits(DecisionContext context, AiMobileObservation[] owned)
    {
        if (!_crossesWater)
        {
            return owned;
        }

        Return(context, [.. owned.Where(unit => !Accepts(unit)).Select(unit => unit.Id)],
            "only amphibious units cross the water to the goal");
        return [.. owned.Where(Accepts)];
    }

    /// <summary>Gives units below <see cref="RecoveryHealthPercent"/> that can heal back to the camp defense.</summary>
    /// <remarks>Infantry that cannot heal would only wait in the camp, so it fights on.</remarks>
    private void ReturnDamagedUnits(DecisionContext context)
    {
        Guid[] damaged = [.. OwnedUnits(context.World)
            .Where(unit => DefenderRecovery.HealthPercent(unit) < RecoveryHealthPercent && DefenderRecovery.CanHeal(unit))
            .Select(unit => unit.Id)];
        Return(context, damaged, "below the recovery health");
    }

    /// <summary>Gives the waiting units back to a camp that wants them, and a squad near home to one that recalls it.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="isUrgent">Whether the camp recalls its units rather than only lacking defenders.</param>
    private void Recall(DecisionContext context, bool isUrgent)
    {
        Point home = Home(context);
        if (_isSearching)
        {
            Guid[] returned = [.. _search.FindRecalled(_ownedUnitIds, home, RecallRadiusInTiles, isUrgent).Order()];
            Return(context, returned, isUrgent ? "the camp recalls the units without a squad and the squads near home"
                : "the camp recalls the units without a squad");
            return;
        }

        bool isSquadNear = _squad is null || _squad.State == SquadState.Gathering || isUrgent &&
            Math.Max(Math.Abs(_squad.Center.X - home.X), Math.Abs(_squad.Center.Y - home.Y)) <= RecallRadiusInTiles;
        Guid[] recalled = [.. _ownedUnitIds.Where(unitId => isSquadNear || _squad?.Members.Contains(unitId) != true).Order()];
        Return(context, recalled, isSquadNear ? "the camp recalls every unit" : "the camp recalls the waiting units");
    }

    /// <summary>Gets the armed structures the route to a place would pass outside its clear radius.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="goal">The place.</param>
    /// <returns>The structures; none while no route can be planned.</returns>
    internal IReadOnlyList<RememberedStructure> FindPassedTowers(DecisionContext context, Point goal) =>
        FindPlanningUnit(OwnedUnits(context.World)) is { } unit
            ? CreateRoute(context, unit, goal).Route?.PassedTowers ?? []
            : [];

    /// <summary>Gets a unit from whose tile a route can be measured, one on land where one stands.</summary>
    /// <remarks>A unit that still leaves its factory stands on a tile from which nothing is reachable.</remarks>
    private static AiMobileObservation? FindPlanningUnit(IReadOnlyList<AiMobileObservation> owned) =>
        owned.Where(unit => !unit.IsLeavingProducer && unit.ContainerEntityId is null)
            .OrderBy(unit => UnitMovement.IsAmphibious(unit.DefinitionId) ? 1 : 0)
            .FirstOrDefault();

    /// <summary>Plans the route to a goal on the ground, or across water when only an amphibious vehicle reaches it.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="unit">The unit from whose tile the route is measured.</param>
    /// <param name="goal">The goal.</param>
    /// <returns>The route, or null when no path leads to the goal, and whether it crosses water.</returns>
    private (CombatRoute? Route, bool CrossesWater) CreateRoute(DecisionContext context, AiMobileObservation unit, Point goal)
    {
        CampDefenseManager defense = context.Manager<CampDefenseManager>();
        HeadquartersSite? site = context.Manager<OpeningManager>().Site;
        Point unitTile = AiGeometry.GetCell(unit.Position);
        CombatRoute? Plan(int definitionId, bool crossesWater) => CombatRoute.Plan(context.World, definitionId,
            unitTile, site?.HeadquartersAnchor ?? unitTile, goal, context.WorldModel.Regions, site?.RegionId ?? 0,
            defense.IsOnTrafficLane, crossesWater, context.WorldModel.EnemyStructures);
        CombatRoute? route = Plan(UnitMovement.GroundDefinitionId(context.World.Faction) ?? unit.DefinitionId, false);
        if (route is not null || UnitMovement.AmphibiousDefinitionId(context.World.Faction) is not int amphibious)
        {
            return (route, false);
        }

        route = Plan(amphibious, true);
        return (route, route is not null);
    }

    /// <summary>
    /// Plans the route from the headquarters to the goal, across water when only an amphibious vehicle reaches it,
    /// and reports a goal without a path.
    /// </summary>
    /// <remarks>
    /// The route follows the path of the faction's cheapest ground vehicle, which every member can follow. It is
    /// measured from a unit on land where one stands, because a ground vehicle reaches nothing from the water.
    /// </remarks>
    /// <returns>True when a route exists.</returns>
    private bool PlanRoute(DecisionContext context, IReadOnlyList<AiMobileObservation> owned, Point goal)
    {
        if (_unreachableGoal is { } unreachable && unreachable.Tile == goal &&
            context.CurrentTick - unreachable.Tick < UnreachableRetryTicks)
        {
            return false;
        }

        if (FindPlanningUnit(owned) is not { } unit)
        {
            return false;
        }

        (CombatRoute? route, bool crossesWater) = CreateRoute(context, unit, goal);
        if (route is null)
        {
            _crossesWater = false;
            Record(context.World, "TargetUnreachable", "no ground path leads to the goal",
                values: new Dictionary<string, object?> { ["target"] = goal });
            _unreachableGoal = (goal, context.CurrentTick);
            LastSortieEnd = new SortieEnd(goal, SortieOutcome.Unreachable);
            if (_manualTarget == goal)
            {
                _manualTarget = null;
            }

            return false;
        }

        if (_squad?.State is SquadState.Advancing or SquadState.Fighting)
        {
            _squad = null;
            _sortieTarget = null;
        }

        // The strategy approves a new target only with the superiority over its defense, which includes the
        // remembered enemies that made the squad retreat.
        if (_route?.Target != goal)
        {
            _squad?.ForgetRetreat();
        }

        _route = route;
        _isRouteForAttack = _attackTarget == goal;
        _crossesWater = crossesWater;
        Record(context.World, "PlanRoute", crossesWater
                ? "the path of an amphibious vehicle across the water toward the goal"
                : "the path from the camp toward the goal",
            values: new Dictionary<string, object?>
            {
                ["target"] = goal,
                ["staging"] = route.Staging,
                ["waypoints"] = route.Waypoints.Count,
                ["attack"] = _attackTarget == goal,
                ["crossesWater"] = crossesWater,
            });
        return true;
    }

    /// <summary>Ends the current sortie and publishes its outcome for the next decision.</summary>
    private void EndSortie(DecisionContext context, Point target, SortieOutcome outcome)
    {
        _sortieTarget = null;
        _ledger.Close();
        LastSortieEnd = new SortieEnd(target, outcome, _ledger.Killed, _ledger.Lost);
        Record(context.World, "SortieEnded", outcome switch
            {
                SortieOutcome.Cleared => "the squad cleared the target and is back at the staging point",
                SortieOutcome.Retreated => "the squad retreated and is back at the staging point",
                _ => "the squad lost its members or the camp recalled them",
            },
            values: new Dictionary<string, object?>
            {
                ["target"] = target,
                ["outcome"] = outcome.ToString(),
                ["killed"] = _ledger.Killed,
                ["lost"] = _ledger.Lost,
            });
    }

    /// <summary>Records the end of a squad out on a sortie that lost or returned all its units.</summary>
    /// <remarks>
    /// The squad's members are back in the camp, or destroyed, so its sortie ends here. Without this record the review
    /// took the next gathering of a later squad as the end and counted the losses of the recalled units as camp
    /// defenders toward the sortie: half the value lost in B9's major <c>Trades</c> findings at Extreme fell after the
    /// camp had recalled every unit.
    /// </remarks>
    /// <param name="world">The world view of the current decision.</param>
    private void RecordDissolvedSquad(AiWorldView world)
    {
        if (_squad is not { State: not SquadState.Gathering } squad)
        {
            return;
        }

        Record(world, "SquadState", "the squad lost its members or the camp recalled them",
            values: new Dictionary<string, object?>
            {
                ["from"] = squad.State.ToString(),
                ["to"] = SquadState.Gathering.ToString(),
                ["members"] = 0,
                ["memberIds"] = Array.Empty<Guid>(),
                ["center"] = squad.Center,
                ["ownPower"] = 0,
                ["enemyPower"] = squad.EnemyPower,
            });
    }

    /// <summary>Gives units back to the camp defense.</summary>
    private void Return(DecisionContext context, IReadOnlyCollection<Guid> unitIds, string reason)
    {
        if (unitIds.Count == 0)
        {
            return;
        }

        _ownedUnitIds.ExceptWith(unitIds);
        _returnedUnitIds.UnionWith(unitIds);
        Record(context.World, "ReturnUnits", reason,
            values: new Dictionary<string, object?> { ["units"] = unitIds.Count, ["owned"] = _ownedUnitIds.Count });
    }

    /// <summary>Gets the own headquarters tile, or the staging point before the camp site is known.</summary>
    private Point Home(DecisionContext context) =>
        context.Manager<OpeningManager>().Site?.HeadquartersAnchor ?? _route?.Staging ?? Point.Zero;

    /// <summary>Gets the living owned units, ordered by identifier.</summary>
    private AiMobileObservation[] OwnedUnits(AiWorldView world) =>
        [.. world.OwnUnitObservations.Where(unit => _ownedUnitIds.Contains(unit.Id)).OrderBy(unit => unit.Id)];

    /// <summary>Explains a change of the squad's state.</summary>
    private static string Explain(SquadState before, Squad squad) => squad.State switch
    {
        SquadState.Advancing => "the squad gathered at the staging point and may attack",
        SquadState.Fighting => "enemies came near or the squad reached the target",
        SquadState.Retreating => squad.LostExchange
            ? "the squad loses much more of its strength than the enemy does"
            : "the enemy around the squad is stronger than the retreat ratio allows",
        SquadState.Returning => "nothing is left to destroy at the target",
        _ => before == SquadState.Gathering ? "the squad gathers" : "the squad is back at the staging point",
    };

    /// <inheritdoc/>
    internal override void DescribeState(ICollection<AiStateEntry> entries)
    {
        entries.Add(State("Combat", new Dictionary<string, object?>
        {
            ["attackTarget"] = _attackTarget,
            ["goal"] = _goal,
            ["staging"] = _route?.Staging,
            ["owned"] = _ownedUnitIds.Count,
            ["expectedUnits"] = _production.ExpectedUnits,
            ["squadState"] = _squad?.State.ToString(),
            ["sortieTarget"] = _sortieTarget,
            ["members"] = _squad?.Members.Count,
            ["center"] = _squad?.Center,
            ["ownPower"] = _squad?.OwnPower,
            ["enemyPower"] = _squad?.EnemyPower,
            ["searching"] = _isSearching,
            ["crossesWater"] = _crossesWater,
            ["aircraft"] = _airRaid.AircraftIds.Count,
            ["raidTarget"] = _airRaid.Target,
            ["searchSquads"] = _search.Squads.Count,
            ["unreachableRegions"] = _search.UnreachableRegions,
        }));
        foreach (SearchSquad squad in _search.Squads)
        {
            entries.Add(State("SearchSquad", new Dictionary<string, object?>
            {
                ["id"] = squad.Id,
                ["state"] = squad.State.ToString(),
                ["members"] = squad.Members.Count,
                ["center"] = squad.Center,
                ["targetKind"] = squad.Target?.Kind.ToString(),
                ["targetTile"] = squad.Target?.Tile,
                ["ownPower"] = squad.OwnPower,
                ["enemyPower"] = squad.EnemyPower,
            }));
        }
    }
}
