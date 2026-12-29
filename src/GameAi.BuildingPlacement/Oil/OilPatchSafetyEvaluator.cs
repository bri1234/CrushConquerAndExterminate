/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameAi.TerrainAnalysis;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Combat;
using GameCoreLib.Enums;
using GameCoreLib.Map.Analysis;
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Oil;

/// <summary>Combines camp geography with visible threats without reading hidden enemy state.</summary>
public sealed class OilPatchSafetyEvaluator
{
    private readonly RegionMap _regions;
    private readonly IReadOnlyList<TerrainRegionEvaluation> _evaluations;
    private readonly BuildingSiteChecker _sites;
    private readonly CampBuildingSet _buildings;
    private readonly HeadquartersSiteOptions _options;
    private readonly List<(Point Anchor, int Radius)> _threats = [];
    private readonly Dictionary<Point, (int Region, bool Threatened)> _sources = [];

    /// <summary>Prepares cached source ratings and copies only currently visible armed enemies.</summary>
    public OilPatchSafetyEvaluator(RegionMap regions, IReadOnlyList<TerrainRegionEvaluation> evaluations,
        BuildingSiteChecker sites, CampBuildingSet buildings, HeadquartersSiteOptions options,
        IReadOnlyList<AiMobileObservation> enemies, IReadOnlyList<AiStructureObservation> enemyStructures)
    {
        _regions = regions;
        _evaluations = evaluations;
        _sites = sites;
        _buildings = buildings;
        _options = options;
        foreach (var unit in enemies)
        {
            if (unit.HitPoints > 0 && unit.ContainerEntityId is null &&
                CombatLoadoutResolver.TryResolve(unit.DefinitionId, unit.PrototypeConfigurationWord, out var combat))
            {
                AddThreat(AiGeometry.GetCell(unit.Position), combat);
            }
        }
        foreach (var structure in enemyStructures)
        {
            if (structure.HitPoints > 0 && structure.State == StructureState.Operational &&
                CombatDefinitionCatalog.TryGet(structure.DefinitionId, out var combat))
            {
                AddThreat(AiGeometry.GetTile(structure.Position), combat);
            }
        }
    }

    /// <summary>Rates the source relative to the chosen camp; entrance clearance is never relaxed for safety.</summary>
    public OilPatchSafety Evaluate(Point source, Point headquarters, int campRegion)
    {
        if (!_sources.TryGetValue(source, out var facts))
        {
            int region = _sites.GetRegionId(_buildings.OilExtractorDefinitionId, source, _options.ChokepointClearanceInTiles);
            bool threatened = _threats.Any(threat => BuildingSiteChecker.GetChebyshevDistance(source, threat.Anchor) <= threat.Radius);
            _sources[source] = facts = (region, threatened);
        }
        int sourceRegion = _regions.GetRegionId(source.X, source.Y);
        double defense = sourceRegion > 0 ? _evaluations[sourceRegion - 1].DefenseScore : double.MinValue;
        bool inside = campRegion > 0 && facts.Region == campRegion &&
            BuildingSiteChecker.GetChebyshevDistance(source, headquarters) <= _options.ConnectivityRadiusInTiles;
        return new OilPatchSafety(facts.Threatened, inside, IsAtCampEdge: false, defense);
    }

    /// <summary>Includes ground-capable weapons with a local approach margin around their firing range.</summary>
    private void AddThreat(Point anchor, CombatDefinition combat)
    {
        if (combat.HasUsableRange && combat.WeaponIds.Select(WeaponCatalog.Get).Any(weapon =>
            !weapon.Flags.HasFlag(WeaponFlags.AirTargetsOnly) &&
            AiCombatBalance.Current.GetBaseDamage(weapon.WeaponId, DamageClass.Building) > 0))
        {
            _threats.Add((anchor, Math.Max(12, combat.MaximumRangeInPixels / CombatDefinition.PixelsPerTile + 2)));
        }
    }
}
