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


using GameAi.AiBotArgon.Perception;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Combat;

/// <summary>A group of combat units that gathers, advances, fights and retreats together.</summary>
/// <remarks>
/// <list type="bullet">
/// <item><description><b>Gathering:</b> the members drive to the staging point and wait there until the squad may
/// depart. It departs when all of them stand within <see cref="GatherRadiusInTiles"/> of it or on the formation tile
/// their order gave them (<see cref="SquadOrders.HasArrived"/>), which lies farther out in a large army, or
/// <see cref="GatherTimeoutTicks"/> after it may depart with those that arrived; the stragglers stay behind for the
/// next departure. After a retreat it departs only once the gathered members reach <see cref="AttackRatio"/> times the
/// strength of the enemies that made it retreat, until it gets another route (<see cref="ForgetRetreat"/>).</description></item>
/// <item><description><b>Advancing:</b> the squad drives from waypoint to waypoint and waits at a waypoint until its
/// last member is within <see cref="StragglerDistanceInTiles"/>; at the route's assembly point all members must
/// stand within <see cref="GatherRadiusInTiles"/>, so that a squad of mixed speeds does not arrive in pieces. It waits
/// there for <see cref="GatherTimeoutTicks"/> after its first member arrived. From the assembly point on the members
/// drive in parallel lanes across the direction of attack (<see cref="SquadFront"/>).</description></item>
/// <item><description><b>Fighting:</b> starts when armed enemies come within the awareness radius, other enemies within
/// the engagement radius, or the squad reaches the target. Up to the assembly point only a hit on a member with armed
/// enemies around starts it, so that the squad does not break off its gathering for an enemy it merely passes. Every member attacks the first target of
/// <see cref="SquadTargeting"/> it can damage, chosen among the enemies within the engagement radius and, when none
/// stands there, within the awareness radius. Without enemies around it that a member can damage, such as aircraft
/// above ground units, the squad attacks the visible enemy structures within <see cref="ClearRadiusInTiles"/> of the
/// target, and drives next to the nearest remembered one out of sight, because the game accepts attacks on visible
/// targets only, then to the enemy ground units remembered there at a current position; when none is left the
/// target is cleared. Below <see cref="RetreatRatio"/> of the enemy's strength the squad retreats, and so it does when
/// it loses the exchange: within <see cref="ExchangeWindowTicks"/> its hit points fell by <see cref="ExchangeLossShare"/>
/// while the enemy's fell by less than half as much. Both strengths come from <see cref="CombatForce.Compare"/>, each
/// side rated against the other.</description></item>
/// <item><description><b>Retreating</b> and <b>returning:</b> the squad drives back to the staging point and gathers
/// again once it is back there (<see cref="IsBack"/>).</description></item>
/// <item><description><b>Last stand:</b> a squad that may not retreat (<see cref="MayRetreat"/>) fights until the target
/// is cleared or the squad is gone, and departs again without regard to the strength it retreated from before. Every
/// unit the combat manager owns joins it at once, also while it is out: it does not come back to the staging point
/// for the units waiting there.</description></item>
/// </list>
/// The gap between the two ratios keeps the squad from shuttling between attacking and retreating.
/// </remarks>
internal sealed class Squad
{
    /// <summary>How close to the staging point a member counts as gathered.</summary>
    internal const int GatherRadiusInTiles = 6;

    /// <summary>How long the squad waits for stragglers at the staging point: thirty seconds.</summary>
    internal const int GatherTimeoutTicks = 30 * GameRules.TicksPerSecond;

    /// <summary>The fewest units waiting at the staging point that join a squad out on its sortie.</summary>
    internal const int ReinforcementUnits = 12;

    /// <summary>How long a squad advances or fights before waiting units may join it: thirty seconds.</summary>
    internal const int ReinforcementDelayTicks = 30 * GameRules.TicksPerSecond;

    /// <summary>How close the first member must come to a waypoint before the squad moves on.</summary>
    internal const int WaypointArrivalTiles = 3;

    /// <summary>How far behind a waypoint the last member may be when the squad moves on.</summary>
    internal const int StragglerDistanceInTiles = 10;

    /// <summary>How long the squad may make no progress toward a waypoint before it skips it: one minute.</summary>
    private const int WaypointTimeoutTicks = 60 * GameRules.TicksPerSecond;

    /// <summary>How long a squad without enemies around it retreats or returns before it counts as back: three minutes.</summary>
    /// <remarks>
    /// Against Helium at Extreme, 158 of 159 withdrawals took at most 2.7 minutes.
    /// </remarks>
    internal const int WithdrawTimeoutTicks = 3 * 60 * GameRules.TicksPerSecond;

    /// <summary>Below this share of the enemy's strength the squad retreats.</summary>
    /// <remarks>
    /// <para>
    /// Calibrated in A10: against Helium, sorties that met an enemy below twice their strength lost about three times
    /// the value they destroyed, because an attacking squad does not bring its strength to bear. It arrives in a column
    /// and in jams while the enemy fights from where it stands: on MLTI_07 (Remnants, start 1) 3 to 5 of 70 members
    /// reached their targets in the first 15 s of B7's sortie, and the squad dealt 4866 damage while it took 19600.
    /// </para>
    /// <para>
    /// Confirmed in B8 for the strengths of <see cref="CombatForce.Compare"/>, on the 177 sorties of B7's Extreme
    /// matrix against Helium (seed 1) replayed with the squads' members and the enemies around them recorded: ten
    /// seconds after the first contact, the sorties below 1.5 times the enemy's strength lost 65700 while they
    /// destroyed 52600, those from 1.5 to 4 times lost 113100 while they destroyed 260000. By the fights won, the
    /// break-even lay at four times (34 % below, 80 % above), but a ratio of 4 retreated from fights that paid off: on
    /// the same matrix it won 37 runs instead of 45, a ratio of 2 won 42, and 1.5 won 45.
    /// </para>
    /// </remarks>
    internal const double RetreatRatio = 1.5;

    /// <summary>From this share of the strength that made it retreat the squad attacks again.</summary>
    /// <remarks>1.5 times the retreat ratio, so that the squad does not shuttle between attacking and retreating.</remarks>
    internal const double AttackRatio = 2.25;

    /// <summary>The time over which a fighting squad compares its losses with the enemy's: ten seconds.</summary>
    internal const int ExchangeWindowTicks = 10 * GameRules.TicksPerSecond;

    /// <summary>The share of its hit points a squad may lose within the window while the enemy loses less than half as much.</summary>
    /// <remarks>
    /// Introduced in A10, when the strength measure rated every unit against vehicles and knew no armor, so that the
    /// squad could not rely on the ratio alone. Against Helium a squad of 141 units met a fortified camp at four times
    /// the enemy's strength and lost 60 % of it within 50 s while the enemy's strength rose; the retreat ratio let it
    /// go back only then.
    /// </remarks>
    internal const double ExchangeLossShare = 0.2;

    /// <summary>The radius around the target within which remembered enemy structures are destroyed as well.</summary>
    internal const int ClearRadiusInTiles = 20;

    private readonly HashSet<Guid> _members = [];

    /// <summary>The reachable tile next to each remembered structure the squad drove to while it was out of sight.</summary>
    private readonly Dictionary<Guid, Point?> _approachTiles = [];
    private readonly SquadOrders _orders = new();
    private readonly SquadOrders _poolOrders = new();
    private readonly SquadFront _front = new();
    private FlankPlan? _flank;
    private int _waypointTick;

    /// <summary>The tick the first member reached the assembly point, or null.</summary>
    private int? _assemblyArrivalTick;

    /// <summary>The hit points of the members in the last decision, to notice a hit on the way.</summary>
    private readonly Dictionary<Guid, int> _hitPoints = [];

    /// <summary>The hit points of both sides in the decisions of the current fight's last window.</summary>
    private readonly Queue<(int Tick, long Own, long Enemy)> _exchange = new();

    /// <summary>The armed members of the current decision.</summary>
    private CombatForce _force = new();

    /// <summary>The armed enemies around the squad in the current decision.</summary>
    private CombatForce _enemies = new();

    /// <summary>The enemies that made the squad retreat last, or null.</summary>
    private CombatForce? _retreatEnemies;

    /// <summary>The tick from which the gathering squad may depart, for its timeout.</summary>
    private int _departureTick;

    /// <summary>Creates a squad that starts gathering.</summary>
    /// <param name="tick">The tick of the current decision.</param>
    internal Squad(int tick)
    {
        StateTick = tick;
        _departureTick = tick;
    }

    /// <summary>Gets the units that depart, fight and retreat together.</summary>
    internal IReadOnlySet<Guid> Members => _members;

    /// <summary>Gets what the squad is doing.</summary>
    internal SquadState State { get; private set; } = SquadState.Gathering;

    /// <summary>Gets the tick at which the squad entered its state.</summary>
    internal int StateTick { get; private set; }

    /// <summary>Gets the index of the waypoint the squad drives to.</summary>
    internal int WaypointIndex { get; private set; }

    /// <summary>Gets whether the squad retreated because it lost the exchange rather than by the retreat ratio.</summary>
    internal bool LostExchange { get; private set; }

    /// <summary>Gets whether the squad destroyed everything it knows of at the target.</summary>
    internal bool IsTargetCleared { get; private set; }

    /// <summary>Gets the average tile of the members.</summary>
    internal Point Center { get; private set; }

    /// <summary>Gets the squad's strength measured in the current decision.</summary>
    internal int OwnPower { get; private set; }

    /// <summary>Gets the strength of the enemies around the squad measured in the current decision.</summary>
    internal int EnemyPower { get; private set; }

    /// <summary>Gets or sets whether the squad may retreat; without a camp nothing is left to retreat to.</summary>
    internal bool MayRetreat { get; set; } = true;

    /// <summary>Gets how many waiting units joined the squad out on its sortie in the current decision.</summary>
    internal int Reinforcements { get; private set; }

    /// <summary>Forgets the enemies that made the squad retreat, because its next target is another one.</summary>
    internal void ForgetRetreat() => _retreatEnemies = null;

    /// <summary>Checks whether the units waiting at the staging point join the squad out on its sortie.</summary>
    /// <param name="tick">The tick of the current decision.</param>
    /// <param name="route">The route to the target.</param>
    /// <param name="pool">The owned units outside the squad.</param>
    /// <returns>Whether they join (<see cref="IsReinforcementReady(SquadState, int, int, int)"/>).</returns>
    private bool IsReinforcementReady(int tick, CombatRoute route, IReadOnlyList<AiMobileObservation> pool) =>
        IsReinforcementReady(State, tick - StateTick, _members.Count, pool.Count(unit =>
                _poolOrders.HasArrived(unit, route.Staging, GatherRadiusInTiles + WaypointArrivalTiles)),
            OwnPower, EnemyPower);

    /// <summary>Checks whether units waiting at the staging point join a squad out on its sortie.</summary>
    /// <param name="state">The squad's state.</param>
    /// <param name="stateTicks">How long the squad is in its state.</param>
    /// <param name="members">The squad's members.</param>
    /// <param name="gathered">The waiting units that stand at the staging point.</param>
    /// <param name="ownPower">The squad's strength in the last decision.</param>
    /// <param name="enemyPower">The strength of the enemies around the squad in the last decision.</param>
    /// <returns>
    /// Whether the squad advances or fights for at least <see cref="ReinforcementDelayTicks"/>, is at least twice as
    /// strong as the enemies around it, and at least <see cref="ReinforcementUnits"/> waiting units, as many as the
    /// squad has, stand at the staging point.
    /// </returns>
    /// <remarks>
    /// Units produced during a sortie wait at the staging point. Against Helium a squad of six fought a power station
    /// that Helium rebuilt every few seconds for 32 to 40 minutes while up to 84 units waited, and the matches ran out
    /// of time. The waiting units leave together. They do not join an even fight, which they would reach after it
    /// began: against Helium at Extreme such reinforcements halved the value the army traded in two of 18 matches.
    /// </remarks>
    internal static bool IsReinforcementReady(SquadState state, int stateTicks, int members, int gathered,
        int ownPower, int enemyPower) =>
        state is SquadState.Advancing or SquadState.Fighting && stateTicks >= ReinforcementDelayTicks &&
        gathered >= ReinforcementUnits && gathered >= members && ownPower >= 2L * enemyPower;

    /// <summary>Runs the squad for one decision.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="route">The route to the target.</param>
    /// <param name="owned">
    /// Every unit the combat manager owns; those outside the squad wait at the staging point, unless the squad may not
    /// retreat.
    /// </param>
    /// <param name="mayDepart">Whether a gathering squad may depart toward the target.</param>
    internal void Update(DecisionContext context, CombatRoute route, IReadOnlyList<AiMobileObservation> owned,
        bool mayDepart)
    {
        _members.IntersectWith(owned.Select(unit => unit.Id));
        if (State == SquadState.Gathering || !MayRetreat)
        {
            _members.UnionWith(owned.Select(unit => unit.Id));
        }

        AiMobileObservation[] pool = [.. owned.Where(unit => !_members.Contains(unit.Id)).OrderBy(unit => unit.Id)];
        Reinforcements = 0;
        if (mayDepart && IsReinforcementReady(context.CurrentTick, route, pool))
        {
            Reinforcements = pool.Length;
            _members.UnionWith(pool.Select(unit => unit.Id));
            pool = [];
        }

        AiMobileObservation[] members = [.. owned.Where(unit => _members.Contains(unit.Id)).OrderBy(unit => unit.Id)];
        _poolOrders.Move(context, pool, route.Staging, GatherRadiusInTiles);
        if (members.Length == 0)
        {
            Enter(SquadState.Gathering, context.CurrentTick);
            return;
        }

        Center = new Point((int)members.Average(unit => AiGeometry.GetTile(unit.Position).X),
            (int)members.Average(unit => AiGeometry.GetTile(unit.Position).Y));
        _force = CombatForce.Of(members);
        _enemies = BattleEstimate.EnemiesAround(context.WorldModel, Center);
        (OwnPower, EnemyPower) = CombatForce.Compare(_force, _enemies);
        switch (State)
        {
            case SquadState.Gathering:
                Gather(context, route, members, mayDepart);
                break;
            case SquadState.Advancing:
                Advance(context, route, members);
                break;
            case SquadState.Fighting:
                Fight(context, route, members);
                break;
            default:
                Withdraw(context, route, members);
                break;
        }
    }

    /// <summary>Gathers at the staging point and departs together once it may.</summary>
    private void Gather(DecisionContext context, CombatRoute route, AiMobileObservation[] members, bool mayDepart)
    {
        _orders.Move(context, members, route.Staging, GatherRadiusInTiles);
        if (!mayDepart)
        {
            _departureTick = context.CurrentTick;
            return;
        }

        AiMobileObservation[] gathered = [.. members.Where(unit =>
            _orders.HasArrived(unit, route.Staging, GatherRadiusInTiles))];
        bool isComplete = gathered.Length == members.Length;
        bool isOverdue = context.CurrentTick - Math.Max(StateTick, _departureTick) >= GatherTimeoutTicks &&
            gathered.Length > 0;
        bool isStrongEnough = !MayRetreat || _retreatEnemies is null || IsStrongEnough(gathered, _retreatEnemies);
        if (!(isComplete || isOverdue) || !isStrongEnough)
        {
            return;
        }

        _members.IntersectWith(gathered.Select(unit => unit.Id));
        _retreatEnemies = null;
        IsTargetCleared = false;
        WaypointIndex = 0;
        _front.Clear();
        _flank = null;
        Enter(SquadState.Advancing, context.CurrentTick);
    }

    /// <summary>Drives from waypoint to waypoint until enemies come near or the target is reached.</summary>
    private void Advance(DecisionContext context, CombatRoute route, AiMobileObservation[] members)
    {
        if (_flank is not null)
        {
            if (_flank.Advance(context, members, WasHit(members))) return;

            _flank = null;
            _front.Clear();
            _waypointTick = context.CurrentTick;
        }

        if (HasContact(context, route, members))
        {
            Enter(SquadState.Fighting, context.CurrentTick);
            Fight(context, route, members);
            return;
        }

        FormFront(route, members);
        Point waypoint = route.Waypoints[WaypointIndex];
        (int leader, int last) = MeasureProgress(context, members, waypoint);
        bool isAssembly = WaypointIndex == route.AssemblyIndex;
        int allowedLag = isAssembly ? GatherRadiusInTiles : StragglerDistanceInTiles;
        if (isAssembly && leader <= WaypointArrivalTiles)
        {
            _assemblyArrivalTick ??= context.CurrentTick;
        }

        bool isOverdue = _assemblyArrivalTick is int arrival
            ? context.CurrentTick - arrival >= GatherTimeoutTicks
            : context.CurrentTick - _waypointTick > WaypointTimeoutTicks;
        if (leader <= WaypointArrivalTiles && last <= allowedLag || isOverdue)
        {
            WaypointIndex++;
            _waypointTick = context.CurrentTick;
            _assemblyArrivalTick = null;
            if (WaypointIndex == route.Waypoints.Count)
            {
                Enter(SquadState.Fighting, context.CurrentTick);
                Fight(context, route, members);
                return;
            }

            if (isAssembly && !isOverdue && MayRetreat && EnemyPower == 0 &&
                FlankPlan.TryCreate(context, members, waypoint, route.Waypoints[^1]) is { } plan)
            {
                _flank = plan;
                WaypointIndex = route.Waypoints.Count - 1;
                _flank.Advance(context, members, hit: false);
                return;
            }

            FormFront(route, members);
            waypoint = route.Waypoints[WaypointIndex];
        }

        if (_front.IsFormed)
        {
            _front.Move(context, members, waypoint);
        }
        else
        {
            _orders.Move(context, members, waypoint);
        }
    }

    /// <summary>Checks whether the advancing squad has met the enemy and has to fight.</summary>
    /// <returns>
    /// Up to the assembly point, whether a member was hit with armed enemies around it; beyond it, whether armed enemies
    /// are within the awareness radius or other enemies within the engagement radius.
    /// </returns>
    private bool HasContact(DecisionContext context, CombatRoute route, IReadOnlyList<AiMobileObservation> members)
    {
        bool isHit = WasHit(members);
        return route.AssemblyIndex >= 0 && WaypointIndex <= route.AssemblyIndex
            ? isHit && EnemyPower > 0
            : EnemyPower > 0 || SquadTargeting.FindCandidates(context.World, Center, members).Count > 0;
    }

    /// <summary>Checks whether a member lost hit points since the last decision, and remembers the hit points.</summary>
    private bool WasHit(IReadOnlyList<AiMobileObservation> members)
    {
        bool isHit = false;
        foreach (AiMobileObservation member in members)
        {
            isHit |= _hitPoints.TryGetValue(member.Id, out int before) && member.HitPoints < before;
            _hitPoints[member.Id] = member.HitPoints;
        }

        return isHit;
    }

    /// <summary>Spreads the members across the direction of attack once the squad drives to the assembly point.</summary>
    private void FormFront(CombatRoute route, IReadOnlyList<AiMobileObservation> members)
    {
        if (route.AssemblyIndex >= 0 && WaypointIndex >= route.AssemblyIndex && !_front.IsFormed)
        {
            _front.Form(members, route.Waypoints[route.AssemblyIndex], route.Target);
        }
    }

    /// <summary>Gets how far the first and the last member are from the waypoint or from their lanes' tiles beside it.</summary>
    private (int Leader, int Last) MeasureProgress(DecisionContext context, IReadOnlyList<AiMobileObservation> members,
        Point waypoint)
    {
        if (_front.IsFormed)
        {
            return _front.MeasureProgress(context, members, waypoint);
        }

        int leader = members.Min(unit => Distance(AiGeometry.GetTile(unit.Position), waypoint));
        int last = members.Max(unit => Distance(AiGeometry.GetTile(unit.Position), waypoint));
        return (leader, last);
    }

    /// <summary>Attacks the enemies around the squad, retreats from a stronger enemy, and clears the target.</summary>
    private void Fight(DecisionContext context, CombatRoute route, AiMobileObservation[] members)
    {
        bool isOutnumbered = EnemyPower > 0 && OwnPower < RetreatRatio * EnemyPower;
        if (MayRetreat && (isOutnumbered || IsLosingExchange(context.CurrentTick)))
        {
            LostExchange = !isOutnumbered;
            _retreatEnemies = _enemies;
            Enter(SquadState.Retreating, context.CurrentTick);
            Withdraw(context, route, members);
            return;
        }

        IReadOnlyList<SquadTarget> candidates = SquadTargeting.FindCandidates(context.World, Center, members);
        if (!SquadTargeting.CanDamageAny(members, candidates))
        {
            candidates = SquadTargeting.FindCandidates(context.World, Center, members, SquadTargeting.AwarenessRadiusInTiles);
        }

        if (!SquadTargeting.CanDamageAny(members, candidates))
        {
            candidates = SquadTargeting.FindCandidates(context.World, route.Target, members, ClearRadiusInTiles,
                includeUnits: false);
        }

        if (SquadTargeting.CanDamageAny(members, candidates))
        {
            _orders.Attack(context, members, candidates);
            return;
        }

        const int clearRadiusSquared = ClearRadiusInTiles * ClearRadiusInTiles;
        foreach (RememberedStructure remaining in context.WorldModel.EnemyStructures
                     .Where(structure => SquadTargeting.SquaredDistance(
                         AiGeometry.GetTile(structure.Position), route.Target) <= clearRadiusSquared)
                     .OrderBy(structure => SquadTargeting.SquaredDistance(AiGeometry.GetTile(structure.Position), Center))
                     .ThenBy(structure => structure.Id))
        {
            if (FindApproach(context, members[0], remaining) is Point approach)
            {
                _orders.Move(context, members, approach);
                return;
            }
        }

        if (context.WorldModel.EnemyUnits
                .Where(unit => !unit.IsPositionStale && unit.Kind != ProductionProductKind.Aircraft &&
                    SquadTargeting.SquaredDistance(AiGeometry.GetTile(unit.Position), route.Target) <= clearRadiusSquared)
                .OrderBy(unit => SquadTargeting.SquaredDistance(AiGeometry.GetTile(unit.Position), Center))
                .ThenBy(unit => unit.Id)
                .FirstOrDefault() is { } unit)
        {
            _orders.Move(context, members, AiGeometry.GetTile(unit.Position));
            return;
        }

        IsTargetCleared = true;
        Enter(SquadState.Returning, context.CurrentTick);
        Withdraw(context, route, members);
    }

    /// <summary>Checks whether the gathered members reach the attack ratio against the enemies of the last retreat.</summary>
    private static bool IsStrongEnough(IEnumerable<AiMobileObservation> gathered, CombatForce enemies)
    {
        BattleBalance balance = CombatForce.Compare(CombatForce.Of(gathered), enemies);
        return balance.Own >= AttackRatio * balance.Enemy;
    }

    /// <summary>
    /// Checks whether the squad lost at least <see cref="ExchangeLossShare"/> of its hit points within the window while
    /// the enemy lost less than half as large a share.
    /// </summary>
    /// <param name="tick">The tick of the current decision.</param>
    /// <returns>True once at least half the window has passed and the squad loses the exchange.</returns>
    /// <remarks>
    /// The hit points measure the losses alone; the strengths of <see cref="CombatForce.Compare"/> also change when
    /// enemies of another kind come near.
    /// </remarks>
    private bool IsLosingExchange(int tick)
    {
        _exchange.Enqueue((tick, _force.HitPoints, _enemies.HitPoints));
        while (tick - _exchange.Peek().Tick > ExchangeWindowTicks)
        {
            _exchange.Dequeue();
        }

        (int startTick, long own, long enemy) = _exchange.Peek();
        if (tick - startTick < ExchangeWindowTicks / 2 || own == 0)
        {
            return false;
        }

        double ownFall = 1.0 - (double)_force.HitPoints / own;
        double enemyFall = enemy == 0 ? 0 : 1.0 - (double)_enemies.HitPoints / enemy;
        return ownFall >= ExchangeLossShare && enemyFall < ownFall / 2;
    }

    /// <summary>Finds a reachable tile next to a remembered structure, once per structure.</summary>
    private Point? FindApproach(DecisionContext context, AiMobileObservation member, RememberedStructure structure)
    {
        if (!_approachTiles.TryGetValue(structure.Id, out Point? approach))
        {
            AiPathCostMap reach = context.World.CreateSpatialQueries(ignoreFogOfWar: true)
                .FindPathCosts(member.DefinitionId, AiGeometry.GetCell(member.Position), int.MaxValue);
            _approachTiles[structure.Id] = approach =
                CombatRoute.FindReachable(reach, context.World.MapView, AiGeometry.GetTile(structure.Position));
        }

        return approach;
    }

    /// <summary>Drives back to the staging point and gathers there.</summary>
    private void Withdraw(DecisionContext context, CombatRoute route, AiMobileObservation[] members)
    {
        if (IsBack(Distance(Center, route.Staging), context.CurrentTick - StateTick, EnemyPower))
        {
            Enter(SquadState.Gathering, context.CurrentTick);
            return;
        }

        _orders.Move(context, members, route.Staging, GatherRadiusInTiles);
    }

    /// <summary>Checks whether a retreating or returning squad is back at the staging point.</summary>
    /// <param name="distance">The distance of the squad's centre from the staging point in tiles.</param>
    /// <param name="withdrawTicks">How long the squad has been retreating or returning.</param>
    /// <param name="enemyPower">The strength of the enemies around the squad.</param>
    /// <returns>
    /// Whether its centre is within <see cref="GatherRadiusInTiles"/> of the staging point, or it has withdrawn for
    /// <see cref="WithdrawTimeoutTicks"/> without enemies around it.
    /// </returns>
    /// <remarks>
    /// The units that wait at the staging point can fill it, so that a returning squad does not get near enough. On
    /// MLTI_03 against Helium, a squad of 45 stopped 8 tiles away beside 45 waiting units and stayed returning from
    /// minute 27 until the end. Neither of them could depart, because only a gathering squad departs and takes in the
    /// waiting units.
    /// </remarks>
    internal static bool IsBack(int distance, int withdrawTicks, int enemyPower) =>
        distance <= GatherRadiusInTiles || withdrawTicks >= WithdrawTimeoutTicks && enemyPower == 0;

    /// <summary>Enters a state and lets the next move order go out at once.</summary>
    private void Enter(SquadState state, int tick)
    {
        if (State == state)
        {
            return;
        }

        State = state;
        StateTick = tick;
        _waypointTick = tick;
        _assemblyArrivalTick = null;
        _hitPoints.Clear();
        _exchange.Clear();
        _orders.ResetMove();
        _front.ResetMove();
    }

    /// <summary>Gets the Chebyshev distance between two tiles.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));
}
