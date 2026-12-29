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
using GameCoreLib.Combat;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.CampDefense;

/// <summary>Coordinates reserve support, investigations and the ordered emission of defender commands.</summary>
internal sealed class CampDefenseOrders
{
    private const int ReserveSectorId = CampThreatTracker.InnerAreaId;
    private const int ArrivalToleranceInTiles = 1;
    private const int EngagementRadiusInTiles = 12;
    private const int GroupMoveDistanceInTiles = 10;
    private const int GroupArrivalToleranceInTiles = 4;
    private const int InvestigationSearchRadiusInTiles = 6;
    private const int InvestigationSearchBudget = 1600;
    private const int RetryIntervalInTicks = 90;
    private const int InvestigationTicks = 8 * GameRules.TicksPerSecond;
    private const int FocusScale = 20;
    private const int MaximumFocusValue = 60;

    /// <summary>The priority a target gains when the defender can fire at it now.</summary>
    private const int FireNowBonus = 15;

    /// <summary>How long a defender keeps an attack the camp ordered before it may be called back: three seconds.</summary>
    /// <remarks>
    /// The set of camp threats can change in every decision. Without this time a defender ordered to attack was called
    /// back in the next decision and ordered again in the one after, without ever reaching its target.
    /// </remarks>
    private const int EngagementHoldTicks = 3 * GameRules.TicksPerSecond;

    /// <summary>How long a defender is not ordered again against a target the game dropped its attack on: ten seconds.</summary>
    /// <remarks>
    /// The game drops an attack on a target the unit cannot pursue, such as an enemy tanker far beyond the post. Ordered
    /// again in every decision, a machine gunner received 152 attack and 144 move commands without firing a shot.
    /// </remarks>
    private const int RefusedAttackTicks = 10 * GameRules.TicksPerSecond;

    private readonly ReserveSupport _support = new();
    private readonly Dictionary<int, Investigation> _investigations = [];

    /// <summary>The attack the camp last ordered for each defender, with its target and tick.</summary>
    private readonly Dictionary<Guid, (Guid TargetId, int Tick)> _engagements = [];

    /// <summary>The defenders and targets whose ordered attack the game dropped, with the tick it was noticed.</summary>
    private readonly Dictionary<(Guid UnitId, Guid TargetId), int> _refusedAttacks = [];
    private readonly CampDefensePosts _posts;
    private readonly CampDefenseThreats _threats;
    private readonly DefenderAssignments _assignments;
    private readonly DefenderRecovery _recovery;

    /// <summary>Creates command coordination for the camp's posts, threats and assigned defenders.</summary>
    internal CampDefenseOrders(CampDefensePosts posts, CampDefenseThreats threats,
        DefenderAssignments assignments, DefenderRecovery recovery)
    {
        _posts = posts;
        _threats = threats;
        _assignments = assignments;
        _recovery = recovery;
    }

    /// <summary>Gets the current reserve support mission for diagnostics and ownership decisions.</summary>
    internal ReserveSupport Support => _support;

    /// <summary>Gets defenders searching for hidden attackers.</summary>
    internal IReadOnlyCollection<Guid> InvestigatingUnitIds =>
        [.. _investigations.Values.Select(investigation => investigation.UnitId)];

    /// <summary>Checks whether a defender fights a target: within its leash, or as one of a strong enemy's attackers.</summary>
    private bool IsEngaged(AiMobileObservation unit, DefensePosition post, CampTarget target) =>
        _threats.StrongEnemies.EnemyIds.Contains(target.Id)
            ? _threats.StrongEnemies.IsFighter(target.Id, unit.Id)
            : IsWithinLeash(unit, post, target);

    /// <summary>Starts, continues or ends the reserve's support for an approach that needs more defenders than its posts hold.</summary>
    /// <remarks>
    /// Support ends when the approach is no longer threatened or is given up, and whenever intruders
    /// reach the inner camp, because the reserve then has to defend the camp itself.
    /// </remarks>
    internal void UpdateSupport(DecisionContext context, IReadOnlyList<AiMobileObservation> units)
    {
        bool isCampThreatened = _threats.Active.ContainsKey(ReserveSectorId);
        if (_support.AreaId is int current &&
            (isCampThreatened || !_threats.Active.ContainsKey(current) || _threats.AbandonedAreas.Contains(current) ||
             !_posts.Sectors.ContainsKey(current)))
        {
            _support.End();
            context.World.Decisions.Record(nameof(CampDefenseManager), "SupportEnded", isCampThreatened ? "intruders reached the inner camp"
                : !_threats.Active.ContainsKey(current) ? "the approach is no longer threatened"
                : _threats.AbandonedAreas.Contains(current) ? "the approach was given up"
                : "the approach no longer exists", values: new Dictionary<string, object?> { ["areaId"] = current });
        }

        if (_support.AreaId is null && !isCampThreatened)
        {
            int[] overflowing = [.. _threats.Active.Keys
                .Where(id => _posts.Sectors.ContainsKey(id) && _threats.Overflow(id) > 0)
                .OrderByDescending(_threats.Overflow)
                .ThenBy(id => id)];
            if (overflowing.Length > 0 && _posts.FindGatheringPoint(_posts.Sectors[overflowing[0]].Staging) is Point gathering)
            {
                _support.Start(overflowing[0], gathering, _posts.Sectors[overflowing[0]].Staging, context.CurrentTick);
                context.World.Decisions.Record(nameof(CampDefenseManager), "SupportStarted", "the approach demands more defenders than its posts hold",
                    values: new Dictionary<string, object?>
                    {
                        ["areaId"] = overflowing[0],
                        ["overflow"] = _threats.Overflow(overflowing[0]),
                        ["gathering"] = gathering,
                    });
            }
        }

        if (_support.AreaId is not int supported)
        {
            return;
        }

        CampSectorThreat threat = _threats.Active[supported];
        AiMobileObservation[] candidates = [.. units.Where(unit => _assignments.IsInReserve(unit) &&
            _recovery.IsFitForFrontline(unit) && !IsInvestigating(unit.Id) && CampDefenseThreats.CanFight(unit, threat))];
        _support.Update(candidates, CampDefenseThreats.MinimumReserve, context.CurrentTick);
    }

    /// <summary>Checks whether a defender may fight a target without abandoning its task.</summary>
    /// <remarks>
    /// Approach defenders fight near their post and near the center of their area. Intruders inside
    /// the camp are hunted by the reserve and by every defender close to them, and a tower that can
    /// fire into the camp is attacked by the defenders of its area. Supporters fight the threat of
    /// the supported approach once they have gathered.
    /// </remarks>
    private bool IsWithinLeash(AiMobileObservation unit, DefensePosition post, CampTarget target)
    {
        Point tile = AiGeometry.GetCell(unit.Position);
        if (target.AreaId == ReserveSectorId &&
            Distance(target.Tile, _posts.CampAnchor) <= CampThreatTracker.CampRadiusInTiles &&
            (post.SectorId == ReserveSectorId || Distance(tile, target.Tile) <= EngagementRadiusInTiles))
        {
            return true;
        }

        if (target.Structure is not null && target.AreaId == post.SectorId)
        {
            return true;
        }

        if (_support.IsAdvancing && _support.SupporterIds.Contains(unit.Id) &&
            target.AreaId == _support.AreaId && IsNearArea(target.Tile, target.AreaId))
        {
            return true;
        }

        if (target.AreaId == post.SectorId && post.SectorId != ReserveSectorId &&
            IsNearArea(target.Tile, post.SectorId) && IsNearArea(tile, post.SectorId))
        {
            return true;
        }

        return Distance(target.Tile, post.Anchor) <= EngagementRadiusInTiles &&
            Distance(tile, post.Anchor) <= EngagementRadiusInTiles;
    }

    /// <summary>Checks whether a tile lies within the engagement radius of an area's center.</summary>
    private bool IsNearArea(Point tile, int areaId) =>
        _posts.Sectors.TryGetValue(areaId, out DefenseSector? sector) &&
        Distance(tile, sector.Center) <= EngagementRadiusInTiles;

    /// <summary>Orders defenders to attack visible camp threats within their leash.</summary>
    /// <remarks>
    /// The reserve chooses first, so approach defenders only fill the remaining attacker slots. A
    /// recovering defender fights only intruders of the inner camp close to it, because it may never
    /// heal when the camp has no repair bay.
    /// </remarks>
    internal HashSet<Guid> IssueEngagementOrders(DecisionContext context, IReadOnlyList<AiMobileObservation> units)
    {
        var issued = new HashSet<Guid>();
        ForgetEndedEngagements(units, context.CurrentTick);
        Dictionary<Guid, CampTarget> targets = CampTarget.FindTargets(_threats.Active);
        if (targets.Count == 0)
        {
            return issued;
        }

        var targetCounts = units.Where(unit => unit.TargetEntityId is not null)
            .GroupBy(unit => unit.TargetEntityId!.Value)
            .ToDictionary(group => group.Key, group => group.Count());
        var orders = new Dictionary<Guid, List<Guid>>();
        foreach (AiMobileObservation unit in units.OrderBy(unit => _assignments.IsInReserve(unit) ? 0 : 1))
        {
            if (IsInvestigating(unit.Id) ||
                !_assignments.Positions.TryGetValue(unit.Id, out DefensePosition post) ||
                !_posts.Positions.Contains(post))
            {
                continue;
            }

            Point tile = AiGeometry.GetCell(unit.Position);
            bool isRecovering = _recovery.IsRecovering(unit.Id);
            CampTarget? target = SelectTarget(context, unit, tile, [.. targets.Values
                .Where(candidate => !_threats.StrongEnemies.IsAvoided(candidate.Tile) &&
                    !_refusedAttacks.ContainsKey((unit.Id, candidate.Id)) &&
                    ShouldAttack(unit, post, candidate, targetCounts) &&
                    (!isRecovering || candidate.AreaId == ReserveSectorId &&
                        Distance(candidate.Tile, tile) <= EngagementRadiusInTiles))]);
            if (target is not CampTarget selected || unit.TargetEntityId == selected.Id)
            {
                continue;
            }

            targetCounts[selected.Id] = targetCounts.GetValueOrDefault(selected.Id) + 1;
            if (!orders.TryGetValue(selected.Id, out List<Guid>? orderedUnits))
            {
                orderedUnits = [];
                orders.Add(selected.Id, orderedUnits);
            }

            orderedUnits.Add(unit.Id);
        }

        foreach ((Guid targetId, List<Guid> orderedUnits) in orders)
        {
            if (context.Commands.RemainingBudget == 0)
            {
                break;
            }

            AiGroupCommandResult result = context.Commands.AttackGroup(orderedUnits, targetId);
            foreach (var item in result.Items.Where(item => item.Accepted))
            {
                issued.Add(item.EntityId);
                _assignments.ResetMovement(item.EntityId);
                _engagements[item.EntityId] = (targetId, context.CurrentTick);
            }
        }

        return issued;
    }

    /// <summary>Selects the target with the highest priority, then the nearest, then the first.</summary>
    /// <remarks>
    /// Whether the defender can fire at a target now is the only expensive part of the priority, and it adds
    /// <see cref="FireNowBonus"/> at most. It is evaluated only for targets that can still reach the best priority
    /// found, which selects exactly the target that ranking all of them would.
    /// </remarks>
    /// <param name="context">The current decision.</param>
    /// <param name="defender">The defender.</param>
    /// <param name="tile">The defender's tile.</param>
    /// <param name="candidates">The targets the defender may attack.</param>
    /// <returns>The selected target, or null without candidates.</returns>
    private CampTarget? SelectTarget(DecisionContext context, AiMobileObservation defender, Point tile,
        IReadOnlyList<CampTarget> candidates)
    {
        (CampTarget Target, int Index, int Priority)[] ranked = [.. candidates
            .Select((candidate, index) => (candidate, index, BasePriority(defender, candidate)))
            .OrderByDescending(entry => entry.Item3)];
        CampTarget? best = null;
        (int Priority, int Distance, int Index) bestRank = (int.MinValue, int.MaxValue, int.MaxValue);
        foreach ((CampTarget candidate, int index, int basePriority) in ranked)
        {
            if (basePriority + FireNowBonus < bestRank.Priority)
            {
                break;
            }

            int priority = context.World.Spatial.EvaluateAttack(defender.Id, candidate.Id).CanFireNow
                ? basePriority + FireNowBonus
                : basePriority;
            int distance = Distance(candidate.Tile, tile);
            if (priority > bestRank.Priority ||
                priority == bestRank.Priority && (distance, index).CompareTo((bestRank.Distance, bestRank.Index)) < 0)
            {
                best = candidate;
                bestRank = (priority, distance, index);
            }
        }

        return best;
    }

    /// <summary>Checks whether a defender should attack a target, limiting how many defenders focus on it.</summary>
    /// <remarks>
    /// Every attacker of a strong enemy attacks it (<see cref="StrongEnemyEngagements"/>): at most six defenders fought a
    /// bunker reward with 10000 hit points, while the others stood by.
    /// </remarks>
    private bool ShouldAttack(AiMobileObservation unit, DefensePosition post, CampTarget target,
        IReadOnlyDictionary<Guid, int> targetCounts)
    {
        int damage = target.DamageFrom(unit);
        if (damage == 0 || !IsEngaged(unit, post, target))
        {
            return false;
        }

        if (_threats.StrongEnemies.EnemyIds.Contains(target.Id))
        {
            return true;
        }

        int maximumAttackers = Math.Clamp(target.HitPoints / Math.Max(1, damage * 2), 2, 6);
        return unit.TargetEntityId == target.Id ||
            targetCounts.GetValueOrDefault(target.Id) < maximumAttackers;
    }

    /// <summary>Sends one defender per area toward an attack without a visible source and ends finished searches.</summary>
    /// <remarks>
    /// An investigation ends when the area shows a visible target, when its threat fades, or after a
    /// timeout. The defender then returns to its post or fights what it found.
    /// </remarks>
    internal void IssueInvestigationOrders(DecisionContext context, IReadOnlyList<AiMobileObservation> units,
        HashSet<Guid> commanded)
    {
        foreach ((int areaId, Investigation investigation) in _investigations.ToArray())
        {
            if (!_threats.Active.TryGetValue(areaId, out CampSectorThreat? threat) || threat.UnseenAttack is null ||
                context.CurrentTick - investigation.StartTick > InvestigationTicks ||
                !units.Any(unit => unit.Id == investigation.UnitId))
            {
                _investigations.Remove(areaId);
                _assignments.ResetMovement(investigation.UnitId);
            }
        }

        foreach ((int areaId, CampSectorThreat threat) in _threats.Active.OrderBy(threat => threat.Key))
        {
            if (threat.UnseenAttack is not Point attack || _investigations.ContainsKey(areaId) ||
                context.Commands.RemainingBudget == 0)
            {
                continue;
            }

            AiMobileObservation? scout = units
                .Where(unit => !commanded.Contains(unit.Id) && !IsInvestigating(unit.Id) &&
                    _recovery.IsFitForFrontline(unit) &&
                    _assignments.Positions.TryGetValue(unit.Id, out DefensePosition post) && post.SectorId == areaId)
                .OrderBy(unit => Distance(AiGeometry.GetCell(unit.Position), attack))
                .FirstOrDefault();
            if (scout is null || FindReachableTile(context, scout, attack) is not Point destination)
            {
                continue;
            }

            if (context.Commands.Move(scout.Id, AiGeometry.GetPosition(destination)).Accepted)
            {
                _investigations[areaId] = new Investigation(scout.Id, context.CurrentTick);
                commanded.Add(scout.Id);
            }
        }
    }

    /// <summary>Gets whether a defender is looking for a hidden attacker.</summary>
    internal bool IsInvestigating(Guid unitId) =>
        _investigations.Values.Any(investigation => investigation.UnitId == unitId);

    /// <summary>Finds the reachable tile closest to a target tile, so the unit never drives toward a dead end.</summary>
    private static Point? FindReachableTile(DecisionContext context, AiMobileObservation unit, Point target)
    {
        AiPathCostMap reach = context.World.Spatial.FindPathCosts(
            unit.DefinitionId, AiGeometry.GetCell(unit.Position), InvestigationSearchBudget);
        for (int radius = 0; radius <= InvestigationSearchRadiusInTiles; radius++)
        {
            for (int row = target.Y - radius; row <= target.Y + radius; row++)
            {
                for (int column = target.X - radius; column <= target.X + radius; column++)
                {
                    var tile = new Point(column, row);
                    if (Distance(tile, target) == radius && context.World.MapView.IsInside(column, row) &&
                        reach.GetCost(tile) is not null)
                    {
                        return tile;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>Moves defenders to their posts, threatened areas first, and recalls defenders beyond their leash.</summary>
    /// <remarks>
    /// Supporters move as one group to their gathering point, or to the supported approach once they
    /// have gathered, instead of to their reserve posts.
    /// </remarks>
    internal void IssuePositionOrders(DecisionContext context, IReadOnlyList<AiMobileObservation> units,
        IReadOnlySet<Guid> commanded)
    {
        Dictionary<Guid, CampTarget> targets = CampTarget.FindTargets(_threats.Active);
        var moves = new List<(AiMobileObservation Unit, DefensePosition Post)>();
        var supporterMoves = new List<Guid>();
        foreach (AiMobileObservation unit in units)
        {
            if (commanded.Contains(unit.Id) || IsInvestigating(unit.Id) ||
                !_assignments.Positions.TryGetValue(unit.Id, out DefensePosition post) ||
                !_posts.Positions.Contains(post) ||
                !_posts.IsPositionClear(post, UnitDefinitionCatalog.Get(unit.DefinitionId).NavigationSizeInTiles) ||
                _engagements.ContainsKey(unit.Id))
            {
                continue;
            }

            if (unit.TargetEntityId is Guid targetId && targets.TryGetValue(targetId, out CampTarget target) &&
                !_threats.StrongEnemies.IsAvoided(target.Tile) && IsEngaged(unit, post, target))
            {
                continue;
            }

            Point current = AiGeometry.GetCell(unit.Position);
            bool isSupporter = _support.SupporterIds.Contains(unit.Id);
            Point destination = isSupporter ? _support.Destination : post.Anchor;
            int tolerance = isSupporter ? GroupArrivalToleranceInTiles : ArrivalToleranceInTiles;
            bool movedRecently = _assignments.MovedRecently(unit.Id, context.CurrentTick, RetryIntervalInTicks);
            if (Distance(current, destination) <= tolerance)
            {
                // A stop would keep the target and send the unit after it again; only a move drops it. A defender that
                // can hit its target from where it stands fights on.
                if (unit.TargetEntityId is Guid kept && !movedRecently && !CanHitFromHere(context, unit, kept))
                {
                    if (isSupporter)
                    {
                        supporterMoves.Add(unit.Id);
                    }
                    else
                    {
                        moves.Add((unit, post));
                    }
                }

                continue;
            }

            if (isSupporter)
            {
                if (!IsHeadingTo(unit, destination) && !movedRecently)
                {
                    supporterMoves.Add(unit.Id);
                }

                continue;
            }

            if (!IsOnTheWay(unit, post) && !movedRecently)
            {
                moves.Add((unit, post));
            }
        }

        if (supporterMoves.Count > 0 && context.Commands.RemainingBudget > 0)
        {
            AiGroupCommandResult result = context.Commands.MoveGroup(supporterMoves,
                AiGeometry.GetPosition(_support.Destination));
            foreach (var item in result.Items.Where(item => item.Accepted))
            {
                _assignments.RecordMovement(item.EntityId, context.CurrentTick);
            }
        }

        foreach (IGrouping<int, (AiMobileObservation Unit, DefensePosition Post)> area in moves
            .GroupBy(move => move.Post.SectorId)
            .OrderByDescending(area => _threats.Active.TryGetValue(area.Key, out CampSectorThreat? threat) ? threat.Power : 0)
            .ThenBy(area => area.Key))
        {
            if (!IssueAreaMoves(context, area.Key, area.ToArray()))
            {
                return;
            }
        }
    }

    /// <summary>Forgets the attacks the camp ordered once their hold time is over or the defender lost its target.</summary>
    /// <remarks>
    /// A defender that lost its target within the hold time lost it to the game, which dropped the attack, or to the
    /// target's death; it is not ordered against that target again for <see cref="RefusedAttackTicks"/>.
    /// </remarks>
    /// <param name="units">The camp's defenders.</param>
    /// <param name="tick">The current tick.</param>
    private void ForgetEndedEngagements(IReadOnlyList<AiMobileObservation> units, int tick)
    {
        foreach ((Guid UnitId, Guid TargetId) expired in _refusedAttacks
            .Where(entry => tick - entry.Value >= RefusedAttackTicks).Select(entry => entry.Key).ToArray())
        {
            _refusedAttacks.Remove(expired);
        }

        Dictionary<Guid, AiMobileObservation> byId = units.ToDictionary(unit => unit.Id);
        foreach ((Guid unitId, (Guid targetId, int orderTick)) in _engagements.ToArray())
        {
            bool exists = byId.TryGetValue(unitId, out AiMobileObservation? unit);
            if (exists && unit!.TargetEntityId == targetId && tick - orderTick < EngagementHoldTicks)
            {
                continue;
            }

            if (exists && unit!.TargetEntityId != targetId && tick - orderTick < EngagementHoldTicks)
            {
                _refusedAttacks[(unitId, targetId)] = tick;
            }

            _engagements.Remove(unitId);
        }
    }

    /// <summary>Checks whether a defender can hit its target from where it stands, apart from reloading.</summary>
    private static bool CanHitFromHere(DecisionContext context, AiMobileObservation unit, Guid targetId) =>
        context.World.Spatial.EvaluateAttack(unit.Id, targetId).Channels
            .Any(channel => channel.Readiness == AttackReadiness.Ready);

    /// <summary>Checks whether a defender already drives to its post or to the staging post of its area.</summary>
    private bool IsOnTheWay(AiMobileObservation unit, DefensePosition post)
    {
        if (unit.TargetEntityId is not null)
        {
            return false;
        }

        if (unit.Destination == AiGeometry.GetPosition(post.Anchor))
        {
            return true;
        }

        Point staging = _posts.Sectors[post.SectorId].Staging;
        return unit.BlockedMovementTicks < DefenderAssignments.StuckMovementTicks &&
            Distance(AiGeometry.GetCell(unit.Destination), staging) <= GroupArrivalToleranceInTiles &&
            Distance(AiGeometry.GetCell(unit.Position), staging) > GroupArrivalToleranceInTiles;
    }

    /// <summary>Checks whether a unit already drives to a group destination and is not stuck.</summary>
    private static bool IsHeadingTo(AiMobileObservation unit, Point destination) =>
        unit.TargetEntityId is null && unit.BlockedMovementTicks < DefenderAssignments.StuckMovementTicks &&
        Distance(AiGeometry.GetCell(unit.Destination), destination) <= GroupArrivalToleranceInTiles;

    /// <summary>Sends the defenders of one area to their posts, gathering distant ones with a single group order.</summary>
    /// <returns>False when the command budget is exhausted.</returns>
    private bool IssueAreaMoves(DecisionContext context, int areaId,
        IReadOnlyList<(AiMobileObservation Unit, DefensePosition Post)> moves)
    {
        Point staging = _posts.Sectors[areaId].Staging;
        Guid[] distant = [.. moves
            .Where(move => IsDistant(move.Unit, move.Post, staging))
            .Select(move => move.Unit.Id)];
        if (distant.Length < 2)
        {
            distant = [];
        }
        else if (context.Commands.RemainingBudget == 0)
        {
            return false;
        }
        else
        {
            AiGroupCommandResult result = context.Commands.MoveGroup(distant, AiGeometry.GetPosition(staging));
            foreach (var item in result.Items.Where(item => item.Accepted))
            {
                _assignments.RecordMovement(item.EntityId, context.CurrentTick);
            }
        }

        foreach ((AiMobileObservation unit, DefensePosition post) in moves)
        {
            if (distant.Contains(unit.Id))
            {
                continue;
            }

            if (context.Commands.RemainingBudget == 0)
            {
                return false;
            }

            if (context.Commands.Move(unit.Id, AiGeometry.GetPosition(post.Anchor)).Accepted)
            {
                _assignments.RecordMovement(unit.Id, context.CurrentTick);
            }
        }

        return true;
    }

    /// <summary>Checks whether a defender is far from both its post and the staging post of its area.</summary>
    private static bool IsDistant(AiMobileObservation unit, DefensePosition post, Point staging)
    {
        Point tile = AiGeometry.GetCell(unit.Position);
        return Distance(tile, post.Anchor) > GroupMoveDistanceInTiles &&
            Distance(tile, staging) > GroupMoveDistanceInTiles;
    }

    /// <summary>Prefers dangerous nearby enemies without needlessly changing an existing target.</summary>
    /// <remarks>
    /// Enemies that deal much damage for the hit points they have left rank high, because killing them
    /// removes the most enemy fire for the least effort, and all defenders around focus on them. A target the
    /// defender can fire at now gets <see cref="FireNowBonus"/> on top, in <see cref="SelectTarget"/>.
    /// </remarks>
    private int BasePriority(AiMobileObservation defender, CampTarget target)
    {
        int distanceToCamp = Distance(target.Tile, _posts.CampAnchor);
        int score = target.DamageFrom(defender) * 2 + Math.Max(0, 40 - distanceToCamp) +
            FocusValue(defender, target);
        bool isArmed = target.Structure is not null ||
            CombatLoadoutResolver.TryResolve(target.Unit!.DefinitionId, target.Unit.PrototypeConfigurationWord,
                out CombatDefinition? combat) && combat.IsArmed;
        if (isArmed)
        {
            score += 20;
        }

        return defender.TargetEntityId == target.Id ? score + 20 : score;
    }

    /// <summary>Rates the enemy fire against a defender per remaining hit point of the target, up to a cap.</summary>
    private static int FocusValue(AiMobileObservation defender, CampTarget target)
    {
        CombatDefinition? combat;
        if (target.Unit is { } unit)
        {
            if (!CombatLoadoutResolver.TryResolve(unit.DefinitionId, unit.PrototypeConfigurationWord, out combat))
            {
                return 0;
            }
        }
        else if (!CombatDefinitionCatalog.TryGet(target.Structure!.DefinitionId, out combat))
        {
            return 0;
        }

        if (!CombatLoadoutResolver.TryResolve(defender.DefinitionId, defender.PrototypeConfigurationWord,
                out CombatDefinition? own))
        {
            return 0;
        }

        int rate = CombatPower.DamageRate(combat, own.TargetClass, defender.IsAirborne);
        return (int)Math.Min(MaximumFocusValue, (long)rate * FocusScale / Math.Max(1, target.HitPoints));
    }

    /// <summary>Gets the Chebyshev distance between two unit anchors.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));

    /// <summary>A defender looking for the hidden source of an attack.</summary>
    /// <param name="UnitId">The investigating defender.</param>
    /// <param name="StartTick">The tick at which the investigation started.</param>
    private readonly record struct Investigation(Guid UnitId, int StartTick);
}
