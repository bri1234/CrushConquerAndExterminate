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

using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Combat;
using GameCoreLib.Enums;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotHelium.Knowledge;

/// <summary>
/// Collects the facts of one decision: the own inventory, the enemy totals, the forces in every
/// region, the anti-air coverage of every region and the passive income value.
/// </summary>
internal sealed class Situation
{
    private readonly Dictionary<int, int> _ownCounts = [];
    private readonly CombatProfile[] _friendlyProfiles;
    private readonly CombatProfile[] _hostileProfiles;
    private readonly int[] _enemyBuildingCounts;
    private readonly int[] _enemyObjectCounts;
    private readonly int[] _enemyUnitCounts;
    private readonly int[] _antiAirCoverages;

    /// <summary>Collects the facts of one decision.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="snapshot">The omniscient snapshot of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="regions">The region graph of the map.</param>
    public Situation(AiWorldView world, AiMapSnapshot snapshot, HeliumRoles roles, RegionGraph regions)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(regions);

        CurrentTick = world.CurrentTick;
        Resources = world.Resources;
        Snapshot = snapshot;
        OwnUnits = world.OwnUnitObservations.Where(unit => !unit.IsDormant).ToArray();
        OwnStructures = world.OwnStructureObservations;
        EnemyUnits = snapshot.MobileUnits.Where(unit => unit.Relationship == AiPlayerRelationship.Enemy).ToArray();
        EnemyStructures = snapshot.Structures
            .Where(structure => structure.Relationship == AiPlayerRelationship.Enemy)
            .ToArray();
        EnemyWeightPercent = ForceComparison.GetEnemyWeightPercent(
            world.Players.Count(player => player.Relationship == AiPlayerRelationship.Allied));

        foreach (int definitionId in OwnUnits.Select(unit => unit.DefinitionId)
            .Concat(OwnStructures.Select(structure => structure.DefinitionId)))
        {
            _ownCounts[definitionId] = _ownCounts.GetValueOrDefault(definitionId) + 1;
        }

        SumEnemyForces();
        NormalizedEnemyForces = EnemyForces.CreateNormalized();

        _friendlyProfiles = CreateProfiles(regions.RegionCount);
        _hostileProfiles = CreateProfiles(regions.RegionCount);
        _enemyBuildingCounts = new int[regions.RegionCount + 1];
        _enemyObjectCounts = new int[regions.RegionCount + 1];
        _enemyUnitCounts = new int[regions.RegionCount + 1];
        SumRegionForces(regions);
        CombatProfile[] neighbourhoods = SumNeighbourhoods(regions);
        StrongestThreat = neighbourhoods.MaxBy(profile => profile.DamageSum) ?? new CombatProfile();
        _antiAirCoverages = CalculateAntiAirCoverages(
            regions,
            [.. neighbourhoods.Select(profile => profile.GetDamage(DamageClass.Aircraft))],
            DefinitionTraits.LargestAntiAirTowerRangeInTiles);

        PassiveIncomeValue = CalculatePassiveIncomeValue(roles);
    }

    /// <summary>Gets the tick of the decision.</summary>
    public int CurrentTick
    {
        get;
    }

    /// <summary>Gets the resources Helium owns.</summary>
    public int Resources
    {
        get;
    }

    /// <summary>Gets the omniscient snapshot of the decision.</summary>
    public AiMapSnapshot Snapshot
    {
        get;
    }

    /// <summary>Gets Helium's own units, including those inside transporters.</summary>
    public IReadOnlyList<AiMobileObservation> OwnUnits
    {
        get;
    }

    /// <summary>Gets Helium's own structures.</summary>
    public IReadOnlyList<AiStructureObservation> OwnStructures
    {
        get;
    }

    /// <summary>Gets the enemy units on the map; units inside transporters are hidden.</summary>
    public IReadOnlyList<AiMobileObservation> EnemyUnits
    {
        get;
    }

    /// <summary>Gets the enemy structures.</summary>
    public IReadOnlyList<AiStructureObservation> EnemyStructures
    {
        get;
    }

    /// <summary>Gets the summed profile of all armed enemy objects.</summary>
    public CombatProfile EnemyForces
    {
        get;
    } = new();

    /// <summary>Gets <see cref="EnemyForces"/> with damage and hit points each scaled to 1 to 257.</summary>
    public CombatProfile NormalizedEnemyForces
    {
        get;
    }

    /// <summary>Gets the number of armed enemy objects.</summary>
    public int EnemyCombatantCount
    {
        get;
        private set;
    }

    /// <summary>Gets the number of enemy anti-air towers and anti-air modular vehicles.</summary>
    public int EnemyAntiAirCount
    {
        get;
        private set;
    }

    /// <summary>Gets the number of enemy aircraft.</summary>
    public int EnemyAircraftCount
    {
        get;
        private set;
    }

    /// <summary>Gets whether an enemy owns at least one structure that is not a fence.</summary>
    public bool HasEnemyBuildings
    {
        get;
        private set;
    }

    /// <summary>Gets the strongest enemy damage profile across occupied regions and their neighbors.</summary>
    /// <remarks>The squad upkeep raises it further with the enemies around each squad.</remarks>
    public CombatProfile StrongestThreat
    {
        get;
    }

    /// <summary>Gets the share of hostile damage that counts in a force comparison.</summary>
    public int EnemyWeightPercent
    {
        get;
    }

    /// <summary>Gets the contribution of completed passive income buildings to the income rating.</summary>
    public int PassiveIncomeValue
    {
        get;
    }

    /// <summary>Counts Helium's own objects of one definition, finished or not.</summary>
    /// <param name="definitionId">The entity-definition identifier.</param>
    /// <returns>The number of own units and structures of that definition.</returns>
    public int CountOwn(int definitionId) => _ownCounts.GetValueOrDefault(definitionId);

    /// <summary>Gets the profile of all own and allied objects in one region.</summary>
    /// <param name="regionId">The region identifier.</param>
    /// <returns>The friendly profile.</returns>
    public CombatProfile GetFriendlyProfile(int regionId) => _friendlyProfiles[regionId];

    /// <summary>Gets the profile of all enemy objects in one region.</summary>
    /// <param name="regionId">The region identifier.</param>
    /// <returns>The hostile profile.</returns>
    public CombatProfile GetHostileProfile(int regionId) => _hostileProfiles[regionId];

    /// <summary>Gets whether an enemy owns a structure that is not a fence in one region.</summary>
    /// <param name="regionId">The region identifier.</param>
    /// <returns>Whether the region contains enemy buildings.</returns>
    public bool HasEnemyBuildingsIn(int regionId) => _enemyBuildingCounts[regionId] > 0;

    /// <summary>Counts the enemy units in one region.</summary>
    /// <param name="regionId">The region identifier.</param>
    /// <returns>The number of enemy units outside transporters.</returns>
    public int CountEnemyUnitsIn(int regionId) => _enemyUnitCounts[regionId];

    /// <summary>Gets the anti-air coverage rating of a region.</summary>
    /// <param name="regionId">The region identifier.</param>
    /// <returns>The coverage, at least 1.</returns>
    public int GetAntiAirCoverage(int regionId) => _antiAirCoverages[regionId];

    /// <summary>Aggregates armed objects on one side within the given radius.</summary>
    /// <param name="center">The center of the circle.</param>
    /// <param name="radiusInTiles">The radius in tiles.</param>
    /// <param name="hostile">Whether to sum the enemy objects instead of the own and allied ones.</param>
    /// <returns>The profile of the armed objects inside the circle.</returns>
    public CombatProfile GetProfileNear(FixedVector2 center, int radiusInTiles, bool hostile)
    {
        var profile = new CombatProfile();
        foreach (AiMobileObservation unit in Snapshot.MobileUnits)
        {
            if (!unit.IsDormant && IsHostile(unit.Relationship) == hostile && IsCounted(unit.Relationship) &&
                DefinitionTraits.IsArmed(unit) && IsWithin(unit.Position, center, radiusInTiles))
            {
                profile.AddUnit(unit);
            }
        }

        foreach (AiStructureObservation structure in Snapshot.Structures)
        {
            if (IsHostile(structure.Relationship) == hostile && IsCounted(structure.Relationship) &&
                DefinitionTraits.IsArmed(structure.DefinitionId) && IsWithin(structure.Position, center, radiusInTiles))
            {
                profile.AddStructure(structure);
            }
        }

        return profile;
    }

    /// <summary>Gets whether an owner is an enemy of Helium.</summary>
    /// <param name="relationship">The relationship of the owner to Helium.</param>
    /// <returns>Whether the owner is an enemy.</returns>
    private static bool IsHostile(AiPlayerRelationship relationship) => relationship == AiPlayerRelationship.Enemy;

    /// <summary>Gets whether objects of an owner count for either side; neutral objects do not.</summary>
    /// <param name="relationship">The relationship of the owner to Helium.</param>
    /// <returns>Whether the owner is Helium, an ally or an enemy.</returns>
    private static bool IsCounted(AiPlayerRelationship relationship) =>
        relationship is AiPlayerRelationship.Own or AiPlayerRelationship.Allied or AiPlayerRelationship.Enemy;

    /// <summary>Creates one empty profile per region and one for objects without a region.</summary>
    /// <param name="regionCount">The number of regions.</param>
    /// <returns>The profiles indexed by region identifier.</returns>
    private static CombatProfile[] CreateProfiles(int regionCount)
    {
        var profiles = new CombatProfile[regionCount + 1];
        for (int regionId = 0; regionId <= regionCount; regionId++)
        {
            profiles[regionId] = new CombatProfile();
        }

        return profiles;
    }

    /// <summary>Sums the armed enemies and counts their anti-air, aircraft and buildings.</summary>
    private void SumEnemyForces()
    {
        foreach (AiMobileObservation unit in EnemyUnits)
        {
            if (DefinitionTraits.IsArmed(unit))
            {
                EnemyForces.AddUnit(unit);
                EnemyCombatantCount++;
            }

            if (DefinitionTraits.IsAntiAirPrototype(unit))
            {
                EnemyAntiAirCount++;
            }

            if (DefinitionTraits.IsAircraft(unit.DefinitionId))
            {
                EnemyAircraftCount++;
            }
        }

        foreach (AiStructureObservation structure in EnemyStructures)
        {
            if (DefinitionTraits.IsArmed(structure.DefinitionId))
            {
                EnemyForces.AddStructure(structure);
                EnemyCombatantCount++;
            }

            if (DefinitionTraits.CanAttackAircraft(structure.DefinitionId))
            {
                EnemyAntiAirCount++;
            }

            HasEnemyBuildings |= !DefinitionTraits.IsFence(structure.DefinitionId);
        }
    }

    /// <summary>Adds every object on the map to the friendly or hostile profile of its region.</summary>
    /// <param name="regions">The region graph of the map.</param>
    private void SumRegionForces(RegionGraph regions)
    {
        foreach (AiMobileObservation unit in Snapshot.MobileUnits)
        {
            if (unit.IsDormant)
            {
                continue;
            }

            int regionId = regions.GetRegionId(unit.Position);
            GetProfiles(unit.Relationship)?[regionId].AddUnit(unit);
            if (unit.Relationship == AiPlayerRelationship.Enemy)
            {
                _enemyObjectCounts[regionId]++;
                _enemyUnitCounts[regionId]++;
            }
        }

        foreach (AiStructureObservation structure in Snapshot.Structures)
        {
            int regionId = regions.GetRegionId(structure.Position);
            GetProfiles(structure.Relationship)?[regionId].AddStructure(structure);
            if (structure.Relationship == AiPlayerRelationship.Enemy)
            {
                _enemyObjectCounts[regionId]++;
                if (!DefinitionTraits.IsFence(structure.DefinitionId))
                {
                    _enemyBuildingCounts[regionId]++;
                }
            }
        }
    }

    /// <summary>Combines each hostile region's combat profile with those of its neighbors.</summary>
    /// <param name="regions">The region graph of the map.</param>
    /// <returns>The neighbourhood profiles indexed by region identifier.</returns>
    private CombatProfile[] SumNeighbourhoods(RegionGraph regions)
    {
        CombatProfile[] neighbourhoods = CreateProfiles(regions.RegionCount);
        for (int regionId = 1; regionId <= regions.RegionCount; regionId++)
        {
            if (_enemyObjectCounts[regionId] == 0)
            {
                continue;
            }

            neighbourhoods[regionId].Add(_hostileProfiles[regionId]);
            foreach (int neighborId in regions.GetEdges(regionId).Select(edge => edge.NeighborRegionId).Distinct())
            {
                neighbourhoods[regionId].Add(_hostileProfiles[neighborId]);
            }
        }

        return neighbourhoods;
    }

    /// <summary>Propagates anti-air damage to nearby regions within range on both axes.</summary>
    /// <param name="regions">The region graph of the map.</param>
    /// <param name="antiAir">The enemy damage against aircraft around each region, indexed by region identifier.</param>
    /// <param name="rangeInTiles">The range on both axes, the largest anti-air tower range.</param>
    /// <returns>The coverage indexed by region identifier, at least 1.</returns>
    public static int[] CalculateAntiAirCoverages(RegionGraph regions, IReadOnlyList<int> antiAir, int rangeInTiles)
    {
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(antiAir);

        var coverages = new int[regions.RegionCount + 1];
        Array.Fill(coverages, 1);
        for (int sourceId = 1; sourceId <= regions.RegionCount; sourceId++)
        {
            if (antiAir[sourceId] == 0)
            {
                continue;
            }

            Point source = regions.GetRegion(sourceId).CenterTile;
            for (int regionId = 1; regionId <= regions.RegionCount; regionId++)
            {
                Point center = regions.GetRegion(regionId).CenterTile;
                if (Math.Abs(center.X - source.X) <= rangeInTiles && Math.Abs(center.Y - source.Y) <= rangeInTiles)
                {
                    coverages[regionId] += antiAir[sourceId];
                }
            }
        }

        return coverages;
    }

    /// <summary>Gets the region profiles an object of one relationship belongs to.</summary>
    /// <param name="relationship">The relationship of the object's owner to Helium.</param>
    /// <returns>The friendly or hostile profiles, or null for a neutral object.</returns>
    private CombatProfile[]? GetProfiles(AiPlayerRelationship relationship) => relationship switch
    {
        AiPlayerRelationship.Own or AiPlayerRelationship.Allied => _friendlyProfiles,
        AiPlayerRelationship.Enemy => _hostileProfiles,
        _ => null,
    };

    /// <summary>Calculates the passive income rating.</summary>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <returns>0 without finished passive income buildings, 1 for up to three and 2 for more.</returns>
    private int CalculatePassiveIncomeValue(HeliumRoles roles)
    {
        int passiveBuildings = OwnStructures.Count(structure =>
            structure.State == StructureState.Operational && roles.IsPassiveIncomeBuilding(structure.DefinitionId));
        return passiveBuildings == 0 ? 0 : passiveBuildings > 3 ? 2 : 1;
    }

    /// <summary>Gets whether an object lies within a radius around a point, measured in whole tiles.</summary>
    /// <param name="position">The object position.</param>
    /// <param name="center">The center of the circle.</param>
    /// <param name="radiusInTiles">The radius in tiles.</param>
    /// <returns>Whether the tile distance does not exceed the radius.</returns>
    private static bool IsWithin(FixedVector2 position, FixedVector2 center, int radiusInTiles)
    {
        Point tile = AiGeometry.GetTile(position);
        Point centerTile = AiGeometry.GetTile(center);
        long column = tile.X - centerTile.X;
        long row = tile.Y - centerTile.Y;
        return column * column + row * row <= (long)radiusInTiles * radiusInTiles;
    }
}
