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
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Combat;

/// <summary>One visible enemy a squad can attack, with the rank and urgency that order it.</summary>
/// <param name="Id">The enemy entity.</param>
/// <param name="Tile">The enemy's tile.</param>
/// <param name="Rank">The rank of its kind; a smaller rank is attacked first.</param>
/// <param name="Urgency">Among armed units, how much damage it deals for the hit points it has left.</param>
/// <param name="Unit">The enemy unit, or null for a structure.</param>
/// <param name="Structure">The enemy structure, or null for a unit.</param>
internal sealed record SquadTarget(Guid Id, Point Tile, int Rank, int Urgency, AiMobileObservation? Unit,
    AiStructureObservation? Structure);

/// <summary>Orders the visible enemies around a squad by what it should attack first.</summary>
/// <remarks>
/// Units that threaten the squad come first, ranked by expected damage against its members per remaining
/// enemy hit point. Then follow towers, factories, the oil economy (power stations, extractors and
/// tankers), the headquarters and everything else. Buildings need explicit attack orders, because the game's
/// automatic targeting ignores them.
/// </remarks>
internal static class SquadTargeting
{
    /// <summary>The radius around the squad's center within which it chooses its targets first.</summary>
    internal const int EngagementRadiusInTiles = 12;

    /// <summary>
    /// The radius around the squad's center within which enemies count for the battle estimate and are attacked
    /// when none stands nearer: an enemy army stands in sight before it fires.
    /// </summary>
    internal const int AwarenessRadiusInTiles = 20;

    /// <summary>The largest urgency, so that a nearly dead attacker does not outrank every other.</summary>
    private const int MaximumUrgency = 60;

    /// <summary>The buildings that produce units.</summary>
    private static readonly HashSet<int> UnitProducers = [.. ProductionDefinitionCatalog.All
        .Where(product => product.Kind is ProductionProductKind.Vehicle or ProductionProductKind.Infantry or
            ProductionProductKind.Aircraft)
        .Select(product => product.ProducerDefinitionId)];

    /// <summary>The buildings that construct buildings: the headquarters.</summary>
    private static readonly HashSet<int> BuildingProducers = [.. ProductionDefinitionCatalog.All
        .Where(product => product.Kind == ProductionProductKind.Building)
        .Select(product => product.ProducerDefinitionId)];

    /// <summary>Lists the visible enemies within a radius of a tile, the first target first.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="center">The squad's center, or the target around which structures are destroyed.</param>
    /// <param name="members">The squad exposed to enemy fire.</param>
    /// <param name="radius">The radius in tiles.</param>
    /// <param name="includeUnits">Whether units count, or structures only.</param>
    /// <returns>The candidates in attack order.</returns>
    internal static IReadOnlyList<SquadTarget> FindCandidates(AiWorldView world, Point center,
        IReadOnlyList<AiMobileObservation> members, int radius = EngagementRadiusInTiles, bool includeUnits = true)
    {
        var candidates = new List<SquadTarget>();
        foreach (AiMobileObservation unit in includeUnits ? world.VisibleEnemyUnitObservations : [])
        {
            Point tile = AiGeometry.GetTile(unit.Position);
            if (SquaredDistance(tile, center) <= radius * radius)
            {
                int urgency = Urgency(unit, members);
                candidates.Add(new SquadTarget(unit.Id, tile, urgency > 0 ? 0 : unit.IsOilTanker ? 3 : 5,
                    urgency, unit, null));
            }
        }

        foreach (AiStructureObservation structure in world.VisibleEnemyStructureObservations)
        {
            Point tile = AiGeometry.GetTile(structure.Position);
            if (SquaredDistance(tile, center) <= radius * radius)
            {
                candidates.Add(new SquadTarget(structure.Id, tile, Rank(structure), 0, null, structure));
            }
        }

        return [.. candidates
            .OrderBy(candidate => candidate.Rank)
            .ThenByDescending(candidate => candidate.Urgency)
            .ThenBy(candidate => SquaredDistance(candidate.Tile, center))
            .ThenBy(candidate => candidate.Id)];
    }

    /// <summary>Finds buildings the squad can still raid when only stationary defenses outmatch it.</summary>
    internal static IReadOnlyList<SquadTarget> FindExposedBuildings(DecisionContext context, Point center,
        IReadOnlyList<AiMobileObservation> members)
    {
        const int radiusSquared = AwarenessRadiusInTiles * AwarenessRadiusInTiles;
        if (context.WorldModel.Current is not { } current || current.KnownEnemyUnits.Any(unit =>
                SquaredDistance(AiGeometry.GetTile(unit.Position), center) <= radiusSquared &&
                CombatPower.Of(unit, againstAir: false) > 0))
        {
            return [];
        }

        var towers = context.WorldModel.EnemyStructures
            .Where(structure => CombatPower.Of(structure, againstAir: false) > 0)
            .Select(tower => (Tile: AiGeometry.GetTile(tower.Position),
                Range: CombatRange.GetRangeInTiles(tower.DefinitionId) + 2))
            .ToArray();

        return [.. FindCandidates(context.World, center, members, AwarenessRadiusInTiles, includeUnits: false)
            .Where(target => towers.All(tower => CanBypass(center, target.Tile, tower.Tile, tower.Range)))];
    }

    /// <summary>Checks the direct approach, allowing a squad already under fire to move away from the tower.</summary>
    internal static bool CanBypass(Point from, Point target, Point tower, int range)
    {
        if (SquaredDistance(target, tower) <= range * range)
        {
            return false;
        }

        Point direction = target - from;
        Point toTower = tower - from;
        int projection = toTower.X * direction.X + toTower.Y * direction.Y;
        int lengthSquared = SquaredDistance(from, target);
        if (projection <= 0 || projection >= lengthSquared)
        {
            return true;
        }

        // The perpendicular distance to the segment is the absolute cross product divided by its length.
        long cross = (long)direction.X * toTower.Y - (long)direction.Y * toTower.X;
        return cross * cross > (long)range * range * lengthSquared;
    }

    /// <summary>Prefers a clear shot at a threat over chasing another. Keeps the ranked fallback for movement.</summary>
    /// <param name="member">The squad member.</param>
    /// <param name="candidates">The candidates in attack order.</param>
    /// <param name="spatial">The firing position queries, omitted when only checking for any valid target.</param>
    internal static SquadTarget? ChooseFor(AiMobileObservation member, IReadOnlyList<SquadTarget> candidates,
        AiSpatialQueries? spatial = null)
    {
        SquadTarget? first = null;
        foreach (SquadTarget candidate in candidates)
        {
            // Do not get distracted by an undefended building while closing on an armed enemy.
            if (first is { Rank: <= 1 } && candidate.Rank > 1)
            {
                break;
            }

            int damage = candidate.Unit is { } unit
                ? CombatPower.DamageAgainst(member, unit)
                : CombatPower.DamageAgainst(member, candidate.Structure!);
            if (damage == 0)
            {
                continue;
            }

            first ??= candidate;

            // A reloading weapon can still hold its firing position.
            if (spatial is null || spatial.EvaluateAttack(member.Id, candidate.Id).Channels
                    .Any(channel => channel.Readiness == AttackReadiness.Ready))
            {
                return candidate;
            }
        }

        return first;
    }

    /// <summary>Checks whether a member can damage one of the candidates.</summary>
    /// <param name="members">The squad members.</param>
    /// <param name="candidates">The candidates.</param>
    /// <returns>False without candidates, or when no member can damage them, such as ground units below aircraft.</returns>
    internal static bool CanDamageAny(IReadOnlyList<AiMobileObservation> members, IReadOnlyList<SquadTarget> candidates) =>
        members.Any(member => ChooseFor(member, candidates) is not null);

    /// <summary>Ranks a structure: towers, then factories, then the oil economy, then the headquarters.</summary>
    private static int Rank(AiStructureObservation structure)
    {
        if (CombatPower.Of(structure, againstAir: false) > 0)
        {
            return 1;
        }

        if (UnitProducers.Contains(structure.DefinitionId))
        {
            return 2;
        }

        if (BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? building) &&
            (building.AcceptsOilDeliveries || building.RequiresOilPatch))
        {
            return 3;
        }

        return BuildingProducers.Contains(structure.DefinitionId) ? 4 : 5;
    }

    /// <summary>Rates expected damage to an average squad member per remaining enemy hit point.</summary>
    private static int Urgency(AiMobileObservation unit, IReadOnlyList<AiMobileObservation> members)
    {
        if (!CombatLoadoutResolver.TryResolve(unit.DefinitionId, unit.PrototypeConfigurationWord,
                out CombatDefinition? combat))
        {
            return 0;
        }

        long damage = 0;
        foreach (AiMobileObservation member in members)
        {
            if (CombatLoadoutResolver.TryResolve(member.DefinitionId, member.PrototypeConfigurationWord,
                    out CombatDefinition? target))
            {
                int rate = CombatPower.FiringRate(combat, target.TargetClass, member.IsAirborne);
                damage += (long)rate * (100 - Math.Clamp(member.ArmorPercent, 0, 100));
            }
        }

        if (damage == 0)
        {
            return 0;
        }

        long average = damage / (100L * members.Count);
        return (int)Math.Clamp(20 * average / Math.Max(1, unit.HitPoints), 1, MaximumUrgency);
    }

    /// <summary>Gets the squared distance between two tiles.</summary>
    internal static int SquaredDistance(Point first, Point second)
    {
        int deltaX = first.X - second.X;
        int deltaY = first.Y - second.Y;
        return deltaX * deltaX + deltaY * deltaY;
    }
}
