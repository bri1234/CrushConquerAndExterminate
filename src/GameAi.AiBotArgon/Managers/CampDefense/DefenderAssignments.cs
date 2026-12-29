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

namespace GameAi.AiBotArgon.Managers.CampDefense;

/// <summary>Assigns defenders to reachable posts and owns their assignment and movement retry history.</summary>
internal sealed class DefenderAssignments
{
    private const int ReserveSectorId = CampThreatTracker.InnerAreaId;
    private const int PositionSearchesPerDecision = 3;
    private const int ThreatPositionSearchesPerDecision = 8;
    private const int CautionHealthPercent = 65;

    /// <summary>The route cost limit within which a defender looks for a post.</summary>
    private const int PostSearchCost = 1600;
    /// <summary>The blocked movement duration after which a post or route must be retried.</summary>
    internal const int StuckMovementTicks = 90;
    private const int TransferCooldownTicks = 3 * GameRules.TicksPerSecond;

    /// <summary>The routes of defenders to their posts, kept while the known obstacles stay the same.</summary>
    private readonly RouteCostCache _routes = new();
    private readonly Dictionary<Guid, DefensePosition> _assignedPositions = [];
    private readonly Dictionary<Guid, int> _lastMoveTicks = [];
    private readonly Dictionary<Guid, int> _lastAssignmentTicks = [];
    private readonly CampDefensePosts _posts;
    private readonly CampDefenseThreats _threats;
    private readonly DefenderRecovery _recovery;

    /// <summary>Creates assignment planning for the camp's posts, threats and recovering defenders.</summary>
    internal DefenderAssignments(CampDefensePosts posts, CampDefenseThreats threats, DefenderRecovery recovery)
    {
        _posts = posts;
        _threats = threats;
        _recovery = recovery;
    }

    /// <summary>Gets the current post of each assigned defender.</summary>
    internal IReadOnlyDictionary<Guid, DefensePosition> Positions => _assignedPositions;

    /// <summary>Forgets the movement retry delay after a defender receives a new task.</summary>
    internal void ResetMovement(Guid unitId) => _lastMoveTicks.Remove(unitId);

    /// <summary>Records an accepted movement command toward the defender's assigned task.</summary>
    internal void RecordMovement(Guid unitId, int tick) => _lastMoveTicks[unitId] = tick;

    /// <summary>Checks whether the last accepted movement still blocks a retry.</summary>
    internal bool MovedRecently(Guid unitId, int tick, int retryInterval) =>
        _lastMoveTicks.TryGetValue(unitId, out int lastTick) && tick - lastTick < retryInterval;

    /// <summary>Revalidates posts before redistributing defenders, preserving the per-decision search limits.</summary>
    internal void Update(DecisionContext context, IReadOnlyList<AiMobileObservation> units,
        Func<Guid, bool> isInvestigating)
    {
        RevalidateAssignments(context, units);
        AssignPositions(context, units, isInvestigating);
    }

    /// <summary>Forgets positions held by destroyed or released units.</summary>
    internal void RemoveLostUnits(IReadOnlySet<Guid> assignedUnitIds)
    {
        foreach (Guid unitId in _assignedPositions.Keys
            .Where(id => !assignedUnitIds.Contains(id)).ToArray())
        {
            _assignedPositions.Remove(unitId);
            _lastMoveTicks.Remove(unitId);
            _lastAssignmentTicks.Remove(unitId);
        }
    }

    /// <summary>Moves defenders away from posts that became occupied by known buildings or lie within reach of an avoided strong enemy.</summary>
    private void RevalidateAssignments(DecisionContext context,
        IReadOnlyList<AiMobileObservation> units)
    {
        int searches = 0;
        foreach (AiMobileObservation unit in units)
        {
            if (searches >= PositionSearchesPerDecision ||
                !_assignedPositions.TryGetValue(unit.Id, out DefensePosition position))
            {
                continue;
            }

            int unitSize = UnitDefinitionCatalog.Get(unit.DefinitionId).NavigationSizeInTiles;
            bool isAvoided = _threats.StrongEnemies.IsAvoided(position.Anchor);
            if (_posts.Positions.Contains(position) && _posts.IsPositionClear(position, unitSize) && !isAvoided &&
                unit.BlockedMovementTicks < StuckMovementTicks)
            {
                continue;
            }

            searches++;
            if (Reassign(context, unit, position.SectorId))
            {
                continue;
            }

            // A post within reach of a strong enemy is still a good post once it has gone, so it is not planned anew.
            if (isAvoided)
            {
                if (position.SectorId == ReserveSectorId || !_posts.Sectors.ContainsKey(ReserveSectorId) ||
                    !Reassign(context, unit, ReserveSectorId))
                {
                    _assignedPositions.Remove(unit.Id);
                    _lastMoveTicks.Remove(unit.Id);
                }

                continue;
            }

            _posts.RequestRefresh();
            if (position.SectorId == ReserveSectorId ||
                !_posts.Sectors.ContainsKey(ReserveSectorId) ||
                !Reassign(context, unit, ReserveSectorId))
            {
                _assignedPositions.Remove(unit.Id);
                _lastMoveTicks.Remove(unit.Id);
            }
        }
    }

    /// <summary>
    /// Withdraws recovering and abandoned defenders, fills threatened and understaffed areas, and posts the rest.
    /// </summary>
    /// <remarks>
    /// More position searches are allowed while the camp is threatened, so reinforcements react faster.
    /// Damaged defenders of an overwhelmed area withdraw together, not one per decision.
    /// </remarks>
    private void AssignPositions(DecisionContext context, IReadOnlyList<AiMobileObservation> units,
        Func<Guid, bool> isInvestigating)
    {
        int searches = _threats.Active.Count > 0 ? ThreatPositionSearchesPerDecision : PositionSearchesPerDecision;
        var attempted = new HashSet<Guid>();
        foreach (AiMobileObservation unit in units)
        {
            if (attempted.Count < searches &&
                _assignedPositions.TryGetValue(unit.Id, out DefensePosition position) &&
                position.SectorId != ReserveSectorId &&
                (_recovery.IsRecovering(unit.Id) || _threats.AbandonedAreas.Contains(position.SectorId)))
            {
                attempted.Add(unit.Id);
                Reassign(context, unit, ReserveSectorId);
            }
        }

        HashSet<int> overwhelmed = _threats.FindOverwhelmedAreas(units, _assignedPositions);
        AiMobileObservation[] exposed = [.. units.Where(unit =>
            !attempted.Contains(unit.Id) && DefenderRecovery.HealthPercent(unit) < CautionHealthPercent &&
            _recovery.IsFitForFrontline(unit) &&
            _assignedPositions.TryGetValue(unit.Id, out DefensePosition position) &&
            position.SectorId != ReserveSectorId && overwhelmed.Contains(position.SectorId))];
        foreach (AiMobileObservation unit in exposed.Take(searches - attempted.Count))
        {
            attempted.Add(unit.Id);
            if (Reassign(context, unit, ReserveSectorId))
            {
                _recovery.BeginRecovery(context.World, unit);
            }
        }

        while (attempted.Count < searches)
        {
            Dictionary<int, int> counts = CountAssigned();
            Dictionary<int, int> airCounts = CountAssignedAirDefenders(units);
            (AiMobileObservation Unit, int SectorId)? assignment = null;
            foreach ((int target, bool needsAir) in NeedySectors(counts, airCounts, units).Distinct())
            {
                if (FindDonor(context, units, target, needsAir, counts, attempted, isInvestigating) is { } donor)
                {
                    assignment = (donor, target);
                    break;
                }
            }

            if (assignment is null)
            {
                break;
            }

            attempted.Add(assignment.Value.Unit.Id);
            Reassign(context, assignment.Value.Unit, assignment.Value.SectorId);
        }

        // A defender without a post stands in the way, so it comes before a stuck one, which has a post.
        foreach (AiMobileObservation unit in units.Where(unit =>
            !_assignedPositions.ContainsKey(unit.Id) && !attempted.Contains(unit.Id)))
        {
            if (attempted.Count >= searches)
            {
                break;
            }

            attempted.Add(unit.Id);
            AssignSparePost(context, unit);
        }

        foreach (AiMobileObservation unit in units.Where(unit =>
            unit.BlockedMovementTicks >= StuckMovementTicks &&
            _assignedPositions.ContainsKey(unit.Id) && !attempted.Contains(unit.Id)))
        {
            if (attempted.Count >= searches)
            {
                break;
            }

            attempted.Add(unit.Id);
            Reassign(context, unit, _assignedPositions[unit.Id].SectorId);
        }
    }

    /// <summary>Gives a defender that no area takes the free post nearest to the reserve.</summary>
    /// <remarks>
    /// The approaches take defenders up to their minimum and the reserve up to its posts, while resources left over
    /// raise the defenders to every usable post. A defender left without a post stayed where the factory released it
    /// or where it lost its post, often on a traffic route or in a narrow passage, and never fought. It now takes a
    /// free reserve post, or else the free approach post nearest to the headquarters, because no post lies on a lane
    /// or in a passage.
    /// </remarks>
    /// <param name="context">The current decision.</param>
    /// <param name="unit">The defender without a post.</param>
    private void AssignSparePost(DecisionContext context, AiMobileObservation unit)
    {
        int unitSize = UnitDefinitionCatalog.Get(unit.DefinitionId).NavigationSizeInTiles;
        DefensePosition[] candidates = [.. _posts.Positions.Where(candidate =>
            !_threats.AbandonedAreas.Contains(candidate.SectorId) && IsFree(candidate, unitSize))];
        int?[] costs = context.World.Spatial.FindPathCosts(unit.DefinitionId, AiGeometry.GetCell(unit.Position),
            PostSearchCost, [.. candidates.Select(candidate => candidate.Anchor)]);
        DefensePosition? best = null;
        (int Area, int Distance) bestRank = (int.MaxValue, int.MaxValue);
        for (int index = 0; index < candidates.Length; index++)
        {
            DefensePosition candidate = candidates[index];
            if (costs[index] is null)
            {
                continue;
            }

            var rank = (candidate.SectorId == ReserveSectorId ? 0 : 1, Distance(candidate.Anchor, _posts.CampAnchor));
            if (rank.CompareTo(bestRank) < 0)
            {
                best = candidate;
                bestRank = rank;
            }
        }

        if (best is DefensePosition post)
        {
            _assignedPositions[unit.Id] = post;
            _lastAssignmentTicks[unit.Id] = context.CurrentTick;
            _lastMoveTicks.Remove(unit.Id);
        }
    }

    /// <summary>Counts assigned units in each sector, including units still in transit.</summary>
    internal Dictionary<int, int> CountAssigned()
    {
        var counts = _posts.Sectors.Keys.ToDictionary(id => id, _ => 0);
        foreach (DefensePosition position in _assignedPositions.Values)
        {
            counts[position.SectorId]++;
        }

        return counts;
    }

    /// <summary>Counts assigned defenders that can damage aircraft in each sector.</summary>
    private Dictionary<int, int> CountAssignedAirDefenders(IReadOnlyList<AiMobileObservation> units)
    {
        var counts = _posts.Sectors.Keys.ToDictionary(id => id, _ => 0);
        foreach (AiMobileObservation unit in units)
        {
            if (_assignedPositions.TryGetValue(unit.Id, out DefensePosition position) &&
                CombatPower.Of(unit, againstAir: true) > 0)
            {
                counts[position.SectorId]++;
            }
        }

        return counts;
    }

    /// <summary>Lists sector deficits in the order they should receive defenders.</summary>
    /// <remarks>
    /// Threatened areas come first, those lacking air defense before those lacking defenders. While
    /// an approach needs more defenders than its posts hold, the reserve collects them next and the
    /// other approaches keep a single defender.
    /// </remarks>
    private IEnumerable<(int SectorId, bool NeedsAir)> NeedySectors(IReadOnlyDictionary<int, int> counts,
        IReadOnlyDictionary<int, int> airCounts, IReadOnlyList<AiMobileObservation> units)
    {
        int[] threatened = [.. _threats.Active.Keys
            .Where(id => _posts.Sectors.ContainsKey(id) && !_threats.AbandonedAreas.Contains(id))
            .OrderByDescending(id => _threats.Active[id].Power)
            .ThenBy(id => _posts.Sectors[id].Priority)];
        foreach (int id in threatened)
        {
            if (counts[id] < _posts.Sectors[id].Capacity && airCounts[id] < _threats.Reinforcements(id, againstAir: true))
            {
                yield return (id, true);
            }
        }

        foreach (int id in threatened)
        {
            if (counts[id] < _threats.PostDemand(id))
            {
                yield return (id, false);
            }
        }

        _posts.Sectors.TryGetValue(ReserveSectorId, out DefenseSector? reserve);
        int supportDemand = _threats.SupportDemand();
        if (reserve is not null && supportDemand > 0 &&
            counts[ReserveSectorId] < Math.Min(reserve.Capacity, CampDefenseThreats.MinimumOf(reserve) + supportDemand))
        {
            yield return (ReserveSectorId, false);
        }

        foreach (DefenseSector sector in _posts.Sectors.Values
            .Where(sector => sector.Id != ReserveSectorId && !_threats.AbandonedAreas.Contains(sector.Id) &&
                counts[sector.Id] < (supportDemand > 0 ? Math.Min(1, sector.Minimum) : sector.Minimum))
            .OrderBy(sector => counts[sector.Id])
            .ThenBy(sector => sector.Priority))
        {
            yield return (sector.Id, false);
        }

        if (reserve is null)
        {
            yield break;
        }

        int reserveCount = counts[ReserveSectorId];
        bool hasUnassigned = units.Any(unit => !_assignedPositions.ContainsKey(unit.Id));
        bool hasSurplus = _threats.Active.Count == 0 && _posts.Sectors.Values.Any(sector =>
            sector.Id != ReserveSectorId && counts[sector.Id] > sector.Minimum);
        if (reserveCount < CampDefenseThreats.MinimumOf(reserve) ||
            reserveCount < reserve.Capacity && (hasUnassigned || hasSurplus))
        {
            yield return (ReserveSectorId, false);
        }
    }

    /// <summary>Chooses a nearby unit that can leave its current sector.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="units">The defenders available for orders.</param>
    /// <param name="target">The sector that needs a defender.</param>
    /// <param name="needsAir">Whether the defender must be able to damage aircraft.</param>
    /// <param name="counts">The assigned defenders of every sector.</param>
    /// <param name="attempted">Units that already moved in this decision.</param>
    /// <param name="isInvestigating">Checks whether a defender must finish searching for a hidden attacker.</param>
    private AiMobileObservation? FindDonor(DecisionContext context,
        IReadOnlyList<AiMobileObservation> units, int target, bool needsAir,
        IReadOnlyDictionary<int, int> counts, IReadOnlySet<Guid> attempted, Func<Guid, bool> isInvestigating)
    {
        Point[] anchors = [.. _posts.Positions.Where(position => position.SectorId == target)
            .Select(position => position.Anchor)];
        if (anchors.Length == 0)
        {
            return null;
        }

        bool isThreatened = _threats.Active.TryGetValue(target, out CampSectorThreat? threat);
        bool isUrgent = isThreatened || target == ReserveSectorId && _threats.SupportDemand() > 0;
        AiMobileObservation[] candidates = units
            .Where(unit => !attempted.Contains(unit.Id) && !isInvestigating(unit.Id) &&
                (target == ReserveSectorId && !isThreatened || _recovery.IsFitForFrontline(unit)) &&
                (threat is null || CampDefenseThreats.CanFight(unit, threat)) &&
                (!needsAir || CombatPower.Of(unit, againstAir: true) > 0) &&
                (!_assignedPositions.TryGetValue(unit.Id, out DefensePosition position) ||
                    CanLeave(position.SectorId, target, counts) &&
                    (isUrgent || !_lastAssignmentTicks.TryGetValue(unit.Id, out int assignedTick) ||
                     context.CurrentTick - assignedTick >= TransferCooldownTicks)))
            .OrderBy(unit => anchors.Min(anchor =>
                Distance(AiGeometry.GetCell(unit.Position), anchor)))
            .Take(8)
            .ToArray();

        // The free posts of the target are the same for every candidate of one size.
        var freePosts = new Dictionary<int, DefensePosition[]>();
        AiMobileObservation? best = null;
        (int Route, int Source, int Health) bestRank = (int.MaxValue, int.MaxValue, int.MaxValue);
        foreach (AiMobileObservation unit in candidates)
        {
            Point current = AiGeometry.GetCell(unit.Position);
            int unitSize = UnitDefinitionCatalog.Get(unit.DefinitionId).NavigationSizeInTiles;
            if (!freePosts.TryGetValue(unitSize, out DefensePosition[]? free))
            {
                free = [.. _posts.Positions.Where(position => position.SectorId == target && IsFree(position, unitSize))];
                freePosts.Add(unitSize, free);
            }

            DefensePosition? destination = free
                .OrderBy(position => Distance(current, position.Anchor))
                .Select(position => (DefensePosition?)position)
                .FirstOrDefault();
            if (destination is not DefensePosition post)
            {
                continue;
            }

            AiPathQueryResult path = _routes.FindPathCost(
                context.World.Spatial, unit.DefinitionId, current, post.Anchor, 1024);
            if (path.Status == AiSpatialQueryStatus.Unreachable)
            {
                continue;
            }

            int sourceRank = _assignedPositions.TryGetValue(unit.Id, out DefensePosition position)
                ? position.SectorId == ReserveSectorId ? 1 : 2 : 0;
            int routeCost = path.Cost ?? 10000 + Distance(current, post.Anchor);
            int healthRank = 100 - DefenderRecovery.HealthPercent(unit);
            var rank = (routeCost, sourceRank, healthRank);
            if (rank.CompareTo(bestRank) < 0)
            {
                best = unit;
                bestRank = rank;
            }
        }

        return best;
    }

    /// <summary>Checks whether moving one defender keeps enough defenders at its old area.</summary>
    /// <remarks>
    /// An abandoned approach gives away everyone. A threatened area keeps what its posts should hold
    /// and may give away the rest. An area without threat keeps its minimum, or a single defender when
    /// the target area is threatened or the reserve collects support for an approach.
    /// </remarks>
    private bool CanLeave(int source, int target, IReadOnlyDictionary<int, int> counts)
    {
        if (source == target)
        {
            return false;
        }

        if (_threats.AbandonedAreas.Contains(source))
        {
            return true;
        }

        if (_threats.Active.ContainsKey(source))
        {
            return counts[source] > _threats.PostDemand(source);
        }

        if (source == ReserveSectorId)
        {
            return true;
        }

        bool needsHelp = _threats.Active.ContainsKey(target) || target == ReserveSectorId && _threats.SupportDemand() > 0;
        int minimum = needsHelp ? 1 : _posts.Sectors[source].Minimum;
        return counts[source] > minimum;
    }

    /// <summary>Finds a reachable free post in one sector and updates the unit's assignment.</summary>
    private bool Reassign(DecisionContext context, AiMobileObservation unit, int sectorId)
    {
        bool hadPosition = _assignedPositions.TryGetValue(unit.Id, out DefensePosition previous);
        Point? excluded = hadPosition && unit.BlockedMovementTicks >= StuckMovementTicks
            ? previous.Anchor : null;
        _assignedPositions.Remove(unit.Id);

        int unitSize = UnitDefinitionCatalog.Get(unit.DefinitionId).NavigationSizeInTiles;
        DefensePosition? selected = FindPosition(context, unit, unitSize, excluded, sectorId);
        if (selected is DefensePosition position)
        {
            _assignedPositions[unit.Id] = position;
            _lastAssignmentTicks[unit.Id] = context.CurrentTick;
            _lastMoveTicks.Remove(unit.Id);
            return true;
        }

        if (hadPosition)
        {
            _assignedPositions[unit.Id] = previous;
        }

        if (!_posts.Positions.Any(position => position.SectorId == sectorId &&
            _posts.IsPositionClear(position, unitSize) &&
            _assignedPositions.Values.All(assignment =>
                Distance(assignment.Anchor, position.Anchor) >= CampDefensePosts.MinimumSpacingInTiles)))
        {
            _posts.RequestRefresh();
        }

        return false;
    }

    /// <summary>Chooses a reachable post with sufficient spacing and no planned building overlap.</summary>
    /// <remarks>The route costs are searched only to the free posts, which ends the search once they are known.</remarks>
    private DefensePosition? FindPosition(DecisionContext context, AiMobileObservation unit, int unitSize,
        Point? excluded, int sectorId)
    {
        DefensePosition[] candidates = [.. _posts.Positions.Where(position => position.SectorId == sectorId &&
            position.Anchor != excluded && IsFree(position, unitSize))];
        int?[] costs = context.World.Spatial.FindPathCosts(unit.DefinitionId, AiGeometry.GetCell(unit.Position),
            PostSearchCost, [.. candidates.Select(candidate => candidate.Anchor)]);
        DefensePosition? best = null;
        (int Support, int Cost) bestRank = (int.MaxValue, int.MaxValue);
        for (int index = 0; index < candidates.Length; index++)
        {
            DefensePosition candidate = candidates[index];
            if (costs[index] is not int cost)
            {
                continue;
            }

            var rank = (candidate.Kind == DefensePositionKind.Support ? 1 : 0, cost);
            if (rank.CompareTo(bestRank) < 0)
            {
                best = candidate;
                bestRank = rank;
            }
        }

        return best;
    }

    /// <summary>Checks that a post is clear, out of reach of avoided strong enemies, and keeps its spacing to every assigned post.</summary>
    private bool IsFree(DefensePosition position, int unitSize) =>
        _posts.IsPositionClear(position, unitSize) && !_threats.StrongEnemies.IsAvoided(position.Anchor) &&
        _assignedPositions.Values.All(assignment =>
            Distance(assignment.Anchor, position.Anchor) >= CampDefensePosts.MinimumSpacingInTiles);

    /// <summary>Gets whether a defender is assigned to the reserve.</summary>
    internal bool IsInReserve(AiMobileObservation unit) =>
        _assignedPositions.TryGetValue(unit.Id, out DefensePosition post) && post.SectorId == ReserveSectorId;

    /// <summary>Gets the Chebyshev distance between two unit anchors.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));
}
