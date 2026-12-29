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
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Enums;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotHelium.Military;

/// <summary>Updates squad membership and status for the current decision.</summary>
internal sealed class SquadTargeting
{
    /// <summary>The factor for an unarmed candidate and for a candidate outside the base area.</summary>
    public const int Penalty = 16;

    private readonly RegionGraph _regions;
    private readonly Situation _situation;
    private readonly HomeDefense _home;
    private readonly DamageMemory _damage;
    private readonly int _currentTick;
    private readonly List<Candidate>[] _candidatesByRegion;

    /// <summary>Collects the enemy objects of one decision by region.</summary>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="regions">The region graph of the map.</param>
    /// <param name="home">The threat at home of the decision.</param>
    /// <param name="damage">The hit memory, already updated for the decision.</param>
    public SquadTargeting(Situation situation, RegionGraph regions, HomeDefense home, DamageMemory damage)
    {
        ArgumentNullException.ThrowIfNull(situation);
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(damage);

        _regions = regions;
        _situation = situation;
        _home = home;
        _damage = damage;
        _currentTick = situation.CurrentTick;
        StrongestThreat = situation.StrongestThreat;

        _candidatesByRegion = new List<Candidate>[regions.RegionCount + 1];
        for (int regionId = 0; regionId <= regions.RegionCount; regionId++)
        {
            _candidatesByRegion[regionId] = [];
        }

        foreach (AiMobileObservation unit in situation.EnemyUnits.Where(unit => unit.HitPoints > 0 && unit.ContainerEntityId is null))
        {
            int regionId = regions.GetRegionId(unit.Position);
            _candidatesByRegion[regionId].Add(new Candidate(
                unit.Id,
                regionId,
                AiGeometry.GetTile(unit.Position),
                DefinitionTraits.IsArmed(unit),
                DefinitionTraits.IsAircraft(unit.DefinitionId),
                CountsNearSquad: true,
                Effectiveness.ForUnit(unit),
                DefinitionTraits.GetTargetClass(unit.DefinitionId, DamageClass.Vehicle),
                unit.HitPoints,
                profile => profile.AddUnit(unit)));
        }

        foreach (AiStructureObservation structure in situation.EnemyStructures.Where(structure => structure.HitPoints > 0))
        {
            bool isIdleTower = BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? definition) &&
                definition.Family == BuildingFamily.Tower && structure.State != StructureState.Operational;
            int regionId = regions.GetRegionId(structure.Position);
            _candidatesByRegion[regionId].Add(new Candidate(
                structure.Id,
                regionId,
                AiGeometry.GetTile(structure.Position),
                DefinitionTraits.IsArmed(structure.DefinitionId),
                IsAircraft: false,
                CountsNearSquad: !isIdleTower,
                Effectiveness.ForStructure(structure),
                DefinitionTraits.GetTargetClass(structure.DefinitionId, DamageClass.Building),
                structure.HitPoints,
                profile => profile.AddStructure(structure)));
        }

        foreach (List<Candidate> candidates in _candidatesByRegion)
        {
            candidates.Sort((first, second) => first.Id.CompareTo(second.Id));
        }
    }

    /// <summary>
    /// Gets the strongest threat: the neighbourhood of <see cref="Situation.StrongestThreat"/>, or the
    /// enemy profile of a squad when it is larger.
    /// </summary>
    public CombatProfile StrongestThreat
    {
        get;
        private set;
    }

    /// <summary>Takes the center, region, profile, hit, anti-air capability, masks and radius from the members.</summary>
    /// <param name="squad">The squad, without dead members.</param>
    /// <param name="members">The values of every own unit of the decision.</param>
    public void Measure(Squad squad, IReadOnlyDictionary<Guid, SquadMember> members)
    {
        ArgumentNullException.ThrowIfNull(squad);
        ArgumentNullException.ThrowIfNull(members);

        var forces = new CombatProfile();
        var regionCounts = new Dictionary<int, int>();
        long sumX = 0;
        long sumY = 0;
        bool drivesRoute = false;
        squad.WasRecentlyHit = false;
        squad.CanAttackAircraft = false;
        squad.AnyMovementMask = 0;
        squad.CommonMovementMask = RegionGraph.AllMovementMask;
        squad.RadiusInTiles = 0;
        foreach (Guid unitId in squad.Members)
        {
            SquadMember member = members[unitId];
            member.AddTo(forces);
            int regionId = _regions.GetRegionId(member.Position);
            regionCounts[regionId] = regionCounts.GetValueOrDefault(regionId) + 1;
            sumX += member.Position.X.RawValue;
            sumY += member.Position.Y.RawValue;
            squad.WasRecentlyHit |= _damage.WasRecentlyHit(unitId, _currentTick);
            squad.CanAttackAircraft |= member.CanAttackAircraft;
            squad.AnyMovementMask |= member.MovementMask;
            squad.CommonMovementMask &= member.MovementMask;
            squad.RadiusInTiles = Math.Max(squad.RadiusInTiles, member.RadiusInTiles);
            drivesRoute |= squad.PathId != 0 && member.RoutePathId == squad.PathId;
        }

        if (squad.PathId != 0 && !drivesRoute)
        {
            squad.ClearRoute();
            if (squad.State is SquadState.Advancing or SquadState.Retreating)
            {
                squad.State = SquadState.Ready;
            }
        }

        squad.Forces = forces;
        squad.MainRegionId = regionCounts.Count == 0
            ? 0
            : regionCounts.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key).First().Key;
        if (squad.Count > 0)
        {
            squad.Center = AiGeometry.GetTile(FixedVector2.FromRaw(sumX / squad.Count, sumY / squad.Count));
        }
    }

    /// <summary>Chooses the target and measures the enemies around the squad.</summary>
    /// <param name="squad">The measured squad.</param>
    /// <param name="isHomeThreatened">Whether an own building, an extractor or one of its tankers, or the reserve was hit within the last 4 s.</param>
    public void ChooseTarget(Squad squad, bool isHomeThreatened)
    {
        ArgumentNullException.ThrowIfNull(squad);

        squad.TargetId = null;
        squad.EnemyForces = new CombatProfile();
        squad.ApproachMomentum = 0;
        if (squad.Count == 0 || squad.MainRegionId == 0)
        {
            return;
        }

        Point reference = isHomeThreatened && _home.Base is BaseRectangle home ? home.Center : squad.Center;
        long radiusSquared = (long)squad.RadiusInTiles * squad.RadiusInTiles;
        long bestValue = long.MaxValue;
        foreach (int regionId in FindReachedRegions(squad))
        {
            foreach (Candidate candidate in _candidatesByRegion[regionId])
            {
                if (candidate.IsAircraft && !squad.CanAttackAircraft)
                {
                    continue;
                }

                long columnOffset = reference.X - candidate.Tile.X;
                long rowOffset = reference.Y - candidate.Tile.Y;
                long distanceSquared = columnOffset * columnOffset + rowOffset * rowOffset;
                long value = distanceSquared * (candidate.IsArmed ? 1 : Penalty) * (_home.IsInBaseArea(candidate.Tile) ? 1 : Penalty);
                if (value < bestValue)
                {
                    bestValue = value;
                    squad.TargetId = candidate.Id;
                    squad.TargetTile = candidate.Tile;
                }

                if (distanceSquared <= radiusSquared && candidate.CountsNearSquad)
                {
                    candidate.AddTo(squad.EnemyForces);
                    Velocity velocity = _damage.GetVelocity(candidate.Id);
                    squad.ApproachMomentum += velocity.X * columnOffset + velocity.Y * rowOffset;
                }
            }
        }

        if (squad.EnemyForces.DamageSum > StrongestThreat.DamageSum)
        {
            StrongestThreat = squad.EnemyForces;
        }
    }

    /// <summary>Chooses the target of the air group and measures the enemies around it.</summary>
    /// <param name="airGroup">The measured air group.</param>
    public void ChooseAirTarget(Squad airGroup)
    {
        ArgumentNullException.ThrowIfNull(airGroup);

        airGroup.TargetId = null;
        airGroup.EnemyForces = new CombatProfile();
        airGroup.ApproachMomentum = 0;
        if (airGroup.Count == 0)
        {
            return;
        }

        long radiusSquared = (long)airGroup.RadiusInTiles * airGroup.RadiusInTiles;
        long bestValue = 0;
        foreach (Candidate candidate in _candidatesByRegion.SelectMany(candidates => candidates))
        {
            if (candidate.IsAircraft && !airGroup.CanAttackAircraft)
            {
                continue;
            }

            long value = GetAirTargetValue(airGroup.Forces, candidate.Effectiveness, candidate.TargetClass, candidate.HitPoints,
                _situation.CountEnemyUnitsIn(candidate.RegionId), _situation.GetAntiAirCoverage(candidate.RegionId));
            if (airGroup.TargetId is null || value > bestValue)
            {
                bestValue = value;
                airGroup.TargetId = candidate.Id;
                airGroup.TargetTile = candidate.Tile;
            }

            long columnOffset = airGroup.Center.X - candidate.Tile.X;
            long rowOffset = airGroup.Center.Y - candidate.Tile.Y;
            if (columnOffset * columnOffset + rowOffset * rowOffset <= radiusSquared && candidate.CountsNearSquad)
            {
                candidate.AddTo(airGroup.EnemyForces);
            }
        }

        if (airGroup.EnemyForces.DamageSum > StrongestThreat.DamageSum)
        {
            StrongestThreat = airGroup.EnemyForces;
        }
    }

    /// <summary>Rates an enemy target for the air group.</summary>
    /// <param name="forces">The profile of the air group.</param>
    /// <param name="targetAbility">The effectiveness of the target.</param>
    /// <param name="targetClass">The class the target receives damage as.</param>
    /// <param name="targetHitPoints">The current hit points of the target.</param>
    /// <param name="enemyUnits">The number of enemy units in the target's region.</param>
    /// <param name="antiAirCoverage">The anti-air coverage of the target's region, at least 1.</param>
    /// <returns>The value; larger is better.</returns>
    public static long GetAirTargetValue(CombatProfile forces, Effectiveness targetAbility, DamageClass targetClass,
        int targetHitPoints, int enemyUnits, int antiAirCoverage)
    {
        ArgumentNullException.ThrowIfNull(forces);
        ArgumentNullException.ThrowIfNull(targetAbility);

        long danger = 0;
        for (int index = 0; index < Effectiveness.ClassCount; index++)
        {
            danger += (long)forces.GetHitPoints((DamageClass)index) * targetAbility[(DamageClass)index];
        }

        long ownHitPoints = Math.Max(forces.HitPointSum, 1);
        long ownDamage = Math.Max(forces.GetDamage(targetClass), 1);
        return danger / ownHitPoints * targetHitPoints / ownDamage * enemyUnits / Math.Max(antiAirCoverage, 1);
    }

    /// <summary>Lists the regions the squad reaches with the movement bits all members share, in breadth-first order.</summary>
    /// <param name="squad">The measured squad.</param>
    /// <returns>The regions, starting with the main region.</returns>
    private List<int> FindReachedRegions(Squad squad)
    {
        var masks = new int[_regions.RegionCount + 1];
        var order = new List<int> { squad.MainRegionId };
        masks[squad.MainRegionId] = RegionGraph.AllMovementMask;
        for (int index = 0; index < order.Count; index++)
        {
            int current = order[index];
            foreach (RegionEdge edge in _regions.GetEdges(current))
            {
                int mask = edge.MovementMask & masks[current] & squad.CommonMovementMask;
                if (mask != 0 && masks[edge.NeighborRegionId] == 0)
                {
                    masks[edge.NeighborRegionId] = mask;
                    order.Add(edge.NeighborRegionId);
                }
            }
        }

        return order;
    }

    /// <summary>One enemy object a squad may target.</summary>
    /// <param name="Id">The object.</param>
    /// <param name="RegionId">The region of the object.</param>
    /// <param name="Tile">The tile of the object.</param>
    /// <param name="IsArmed">Whether the object has a weapon.</param>
    /// <param name="IsAircraft">Whether the object flies.</param>
    /// <param name="CountsNearSquad">Whether the object counts in the enemy profile; idle towers do not.</param>
    /// <param name="Effectiveness">The effectiveness of the object.</param>
    /// <param name="TargetClass">The class the object receives damage as.</param>
    /// <param name="HitPoints">The current hit points of the object.</param>
    /// <param name="AddTo">Adds the object to a profile.</param>
    private sealed record Candidate(Guid Id, int RegionId, Point Tile, bool IsArmed, bool IsAircraft, bool CountsNearSquad,
        Effectiveness Effectiveness, DamageClass TargetClass, int HitPoints, Action<CombatProfile> AddTo);
}
