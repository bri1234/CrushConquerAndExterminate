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
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Enums;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.CampDefense;

/// <summary>Measures camp threats, computes defender demand and delays the return to abandoned approaches.</summary>
internal sealed class CampDefenseThreats
{
    private const int ReserveSectorId = CampThreatTracker.InnerAreaId;
    /// <summary>The defenders kept in the inner camp before assigning reserve support.</summary>
    internal const int MinimumReserve = 3;
    private const int SafetyPercent = 150;
    private const int TowerSupportRadiusInTiles = 12;
    private const int ReturnPowerPercent = 80;

    /// <summary>How long a given up approach has to qualify for its defenders before it gets them back: ten seconds.</summary>
    private const int ReleaseTicks = 10 * GameRules.TicksPerSecond;
    private readonly CampThreatTracker _threatTracker = new();
    private IReadOnlyDictionary<int, CampSectorThreat> _threats = new Dictionary<int, CampSectorThreat>();
    private IReadOnlyDictionary<int, (int Ground, int Air)> _towerPower = new Dictionary<int, (int Ground, int Air)>();
    private HashSet<int> _abandonedAreas = [];

    /// <summary>The tick since which each given up approach qualifies for its defenders again.</summary>
    private readonly Dictionary<int, int> _releaseTicks = [];
    private int _referenceGroundPower = 1;
    private int _referenceAirPower = 1;
    private readonly CampDefensePosts _posts;
    private readonly DefenderRecovery _recovery;

    /// <summary>Creates threat assessment for the prepared sectors and shared defender recovery state.</summary>
    internal CampDefenseThreats(CampDefensePosts posts, DefenderRecovery recovery)
    {
        _posts = posts;
        _recovery = recovery;
        StrongEnemies = new StrongEnemyEngagements(recovery);
    }

    /// <summary>Gets the current area's visible and inferred threats.</summary>
    internal IReadOnlyDictionary<int, CampSectorThreat> Active => _threats;

    /// <summary>Gets the approaches that remain abandoned, including their release delay.</summary>
    internal IReadOnlySet<int> AbandonedAreas => _abandonedAreas;

    /// <summary>Gets the strength of the average fit ground defender.</summary>
    internal int ReferenceGroundPower => _referenceGroundPower;

    /// <summary>Gets the coordinated attacks and avoidance rules for strong enemies.</summary>
    internal StrongEnemyEngagements StrongEnemies { get; }

    /// <summary>Updates strengths, threats, coordinated engagements and abandoned areas in decision order.</summary>
    internal void Update(DecisionContext context, IReadOnlyList<AiMobileObservation> units,
        IReadOnlyDictionary<Guid, DefensePosition> assignments)
    {
        UpdateStrengths(context, units);
        IReadOnlyDictionary<int, CampSectorThreat> previousThreats = _threats;
        HashSet<int> previousAbandonedAreas = _abandonedAreas;
        _threats = _threatTracker.Update(context,
            _posts.Sectors.Where(sector => sector.Key != ReserveSectorId)
                .ToDictionary(sector => sector.Key, sector => sector.Value.Center),
            _posts.CampAnchor, _posts.FindCampAccess(), _referenceGroundPower, _posts.Camp.LightAssaultVehicleDefinitionId);
        StrongEnemies.Update(context, units, assignments, _threats, _referenceGroundPower);
        _abandonedAreas = FindHopelessAreas(context, units);
        RecordThreatChanges(context.World, previousThreats, previousAbandonedAreas);
    }

    /// <summary>Measures the average defender and the tower strength near every area.</summary>
    /// <remarks>The average defender converts threat strength into a number of defenders.</remarks>
    private void UpdateStrengths(DecisionContext context, IReadOnlyList<AiMobileObservation> units)
    {
        int[] ground = [.. units.Where(_recovery.IsFitForFrontline)
            .Select(unit => CombatPower.Of(unit, againstAir: false))
            .Where(power => power > 0)];
        int[] air = [.. units.Where(_recovery.IsFitForFrontline)
            .Select(unit => CombatPower.Of(unit, againstAir: true))
            .Where(power => power > 0)];
        int standardPower = CombatDefinitionCatalog.TryGet(_posts.Camp.LightAssaultVehicleDefinitionId,
            out CombatDefinition? standard)
            ? CombatPower.Of(standard, UnitDefinitionCatalog.Get(standard.DefinitionId).MaximumHitPoints,
                againstAir: false)
            : 0;
        _referenceGroundPower = Math.Max(1, ground.Length > 0 ? (int)ground.Average() : standardPower);
        _referenceAirPower = Math.Max(1, air.Length > 0 ? (int)air.Average() : _referenceGroundPower);

        AiStructureObservation[] towers = [.. context.World.OwnStructureObservations
            .Where(structure => structure.State == StructureState.Operational &&
                BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? building) &&
                building.Family == BuildingFamily.Tower)];
        _towerPower = _posts.Sectors.Values.ToDictionary(sector => sector.Id, sector =>
        {
            AiStructureObservation[] near = [.. towers.Where(tower =>
                Distance(AiGeometry.GetTile(tower.Position), sector.Center) <= TowerSupportRadiusInTiles)];
            return (near.Sum(tower => CombatPower.Of(tower, againstAir: false)),
                near.Sum(tower => CombatPower.Of(tower, againstAir: true)));
        });
    }

    /// <summary>Finds areas whose enemies are stronger than the assigned defenders and towers together.</summary>
    internal HashSet<int> FindOverwhelmedAreas(IReadOnlyList<AiMobileObservation> units,
        IReadOnlyDictionary<Guid, DefensePosition> assignments)
    {
        var overwhelmed = new HashSet<int>();
        foreach ((int areaId, CampSectorThreat threat) in _threats)
        {
            (int ground, int air) = _towerPower.GetValueOrDefault(areaId);
            foreach (AiMobileObservation unit in units)
            {
                if (assignments.TryGetValue(unit.Id, out DefensePosition position) &&
                    position.SectorId == areaId)
                {
                    ground += CombatPower.Of(unit, againstAir: false);
                    air += CombatPower.Of(unit, againstAir: true);
                }
            }

            if (threat.GroundPower > ground || threat.AirPower > air)
            {
                overwhelmed.Add(areaId);
            }
        }

        return overwhelmed;
    }

    /// <summary>
    /// Finds approaches whose ground threat exceeds every fit defender of the camp and the approach's towers together,
    /// or that hold a strong enemy the defenders avoid.
    /// </summary>
    /// <remarks>
    /// Fighting there would lose the camp's defenders one area at a time, so the approach is given up
    /// and its defenders fall back to the inner camp together. Aircraft never cause this, because
    /// withdrawing ground defenders does not shelter them from aircraft. A given up approach is staffed
    /// again only once the camp is clearly stronger than its threat, and only after it has qualified for
    /// <see cref="ReleaseTicks"/>, so the defenders do not shuttle. Releasing it as soon as the threat dropped
    /// for one decision sent the defenders out and back every few decisions, into the fire of a bunker reward.
    /// </remarks>
    private HashSet<int> FindHopelessAreas(DecisionContext context, IReadOnlyList<AiMobileObservation> units)
    {
        int campPower = units.Where(_recovery.IsFitForFrontline)
            .Sum(unit => CombatPower.Of(unit, againstAir: false));
        var hopeless = new HashSet<int>();
        foreach ((int areaId, CampSectorThreat threat) in _threats)
        {
            int limit = _abandonedAreas.Contains(areaId)
                ? campPower * ReturnPowerPercent / 100
                : campPower;
            if (areaId != ReserveSectorId &&
                (threat.GroundPower > limit + _towerPower.GetValueOrDefault(areaId).Ground ||
                 threat.VisibleEnemies.Any(enemy => StrongEnemies.AvoidedEnemyIds.Contains(enemy.Id))))
            {
                hopeless.Add(areaId);
                _releaseTicks.Remove(areaId);
            }
        }

        foreach (int areaId in _abandonedAreas.Where(id => !hopeless.Contains(id) && _posts.Sectors.ContainsKey(id)))
        {
            if (!_releaseTicks.TryGetValue(areaId, out int since))
            {
                since = context.CurrentTick;
                _releaseTicks.Add(areaId, since);
            }

            if (context.CurrentTick - since < ReleaseTicks)
            {
                hopeless.Add(areaId);
            }
            else
            {
                _releaseTicks.Remove(areaId);
            }
        }

        return hopeless;
    }

    /// <summary>Gets how many defenders an area needs for its permanent minimum and its current threat.</summary>
    /// <remarks>The demand may exceed the area's posts; the reserve then supports the area with the rest.</remarks>
    internal int Demand(int areaId) =>
        MinimumOf(_posts.Sectors[areaId]) + Reinforcements(areaId, againstAir: false) +
        Reinforcements(areaId, againstAir: true);

    /// <summary>Gets how many defenders the posts of an area should hold.</summary>
    internal int PostDemand(int areaId) => Math.Min(_posts.Sectors[areaId].Capacity, Demand(areaId));

    /// <summary>Gets how many defenders a threatened approach needs beyond its posts.</summary>
    internal int Overflow(int areaId) =>
        areaId == ReserveSectorId || _abandonedAreas.Contains(areaId) || !_threats.ContainsKey(areaId)
            ? 0
            : Math.Max(0, Demand(areaId) - _posts.Sectors[areaId].Capacity);

    /// <summary>Gets how many defenders the reserve collects beyond its minimum to support approaches.</summary>
    internal int SupportDemand() => _threats.Keys.Where(_posts.Sectors.ContainsKey).Sum(Overflow);

    /// <summary>Gets the defenders an area holds when it is not threatened.</summary>
    internal static int MinimumOf(DefenseSector sector) =>
        sector.Id == ReserveSectorId ? Math.Min(MinimumReserve, sector.Capacity) : sector.Minimum;

    /// <summary>Converts the threat strength the area's towers cannot answer into a number of average defenders.</summary>
    /// <param name="areaId">The area.</param>
    /// <param name="againstAir">Whether the threat's aircraft are answered rather than its ground forces.</param>
    internal int Reinforcements(int areaId, bool againstAir)
    {
        if (!_threats.TryGetValue(areaId, out CampSectorThreat? threat))
        {
            return 0;
        }

        (int towerGround, int towerAir) = _towerPower.GetValueOrDefault(areaId);
        int enemy = againstAir ? threat.AirPower : threat.GroundPower;
        int towers = againstAir ? towerAir : towerGround;
        int reference = againstAir ? _referenceAirPower : _referenceGroundPower;
        return Math.Max(0, (enemy * SafetyPercent / 100 - towers + reference / 2) / reference);
    }

    /// <summary>Checks whether a defender can damage at least one visible target of a threat.</summary>
    internal static bool CanFight(AiMobileObservation unit, CampSectorThreat threat) =>
        !threat.HasVisibleTargets ||
        threat.VisibleEnemies.Any(enemy => CombatPower.DamageAgainst(unit, enemy) > 0) ||
        threat.VisibleStructures.Any(structure => CombatPower.DamageAgainst(unit, structure) > 0);

    /// <summary>Explains a change of the threatened or given-up camp areas.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="previousThreats">The threats of the previous decision.</param>
    /// <param name="previousAbandonedAreas">The areas given up in the previous decision.</param>
    private void RecordThreatChanges(AiWorldView world, IReadOnlyDictionary<int, CampSectorThreat> previousThreats,
        HashSet<int> previousAbandonedAreas)
    {
        if (!world.Decisions.IsEnabled)
        {
            return;
        }

        if (!previousThreats.Keys.Order().SequenceEqual(_threats.Keys.Order()))
        {
            world.Decisions.Record(nameof(CampDefenseManager), "ThreatChanged", _threats.Count == 0 ? "no camp area is threatened any more"
                : "the set of threatened camp areas changed", values: new Dictionary<string, object?>
                {
                    ["areas"] = DescribeThreats(),
                });
        }

        if (!previousAbandonedAreas.SetEquals(_abandonedAreas))
        {
            world.Decisions.Record(nameof(CampDefenseManager), "AreasGivenUp", "a threat exceeds every fit defender of the camp together with its towers",
                values: new Dictionary<string, object?> { ["areaIds"] = _abandonedAreas.Order().ToArray() });
        }
    }

    /// <summary>Describes every threatened camp area with its enemy strength.</summary>
    /// <returns>One value set per threatened area.</returns>
    internal object?[] DescribeThreats() =>
        _threats
            .OrderBy(threat => threat.Key)
            .Select(threat => (object?)new Dictionary<string, object?>
            {
                ["areaId"] = threat.Key,
                ["groundPower"] = threat.Value.GroundPower,
                ["airPower"] = threat.Value.AirPower,
                ["visibleEnemies"] = threat.Value.VisibleEnemies.Count,
                ["visibleStructures"] = threat.Value.VisibleStructures.Count,
            })
            .ToArray();

    /// <summary>Gets the Chebyshev distance between two unit anchors.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));
}
