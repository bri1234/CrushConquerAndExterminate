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
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;

namespace GameReviewLib.Placement;

/// <summary>An enemy ground unit type the defense of a camp is tested against.</summary>
/// <param name="DefinitionId">The unit definition.</param>
/// <param name="Combat">Its combat values without upgrades.</param>
internal sealed record DefenseAttacker(int DefinitionId, CombatDefinition Combat);

/// <summary>The firing positions from which enemies damage one building while no own tower can answer.</summary>
/// <param name="Building">The exposed building.</param>
/// <param name="Outside">The unanswered positions outside the camp's region.</param>
/// <param name="Inside">The unanswered positions inside the camp's region.</param>
/// <param name="OutsideByAttacker">The number of outside positions of every attacker definition.</param>
internal sealed record BuildingExposure(RecordedStructure Building, IReadOnlyList<Point> Outside,
    IReadOnlyList<Point> Inside, IReadOnlyDictionary<int, int> OutsideByAttacker);

/// <summary>The exposure of the own buildings at one tick.</summary>
/// <param name="Tick">The tick.</param>
/// <param name="Towers">The own operational towers.</param>
/// <param name="Exposures">Every own building with at least one unanswered firing position.</param>
internal sealed record DefenseSituation(int Tick, IReadOnlyList<RecordedStructure> Towers,
    IReadOnlyList<BuildingExposure> Exposures);

/// <summary>
/// Finds the cells from which enemy ground units can damage own buildings while no own tower can engage them.
/// </summary>
/// <remarks>
/// Every answer comes from the game's own rules on a rebuilt state: the enemy's path search decides which cells a unit
/// reaches from an enemy start, and the attack rules decide, with range limits, line of sight, cliffs, and blocking
/// buildings, whether the unit can hit a building from a cell and whether a tower can hit the unit there. A unit
/// stands on a tile corner, which is where the cell's position lies.
/// </remarks>
internal static class DefenseAnalysis
{
    /// <summary>How far around an enemy start a reachable anchor is searched, when the start itself is built over.</summary>
    private const int StartSearchRadius = 8;

    /// <summary>
    /// Selects one representative of every kind of armed enemy ground unit that shoots far enough.
    /// </summary>
    /// <param name="enemyFactions">The factions of the enemies.</param>
    /// <param name="maximumTechLevel">The highest technology level of the match.</param>
    /// <param name="minimumRangeTiles">The shortest weapon range that counts.</param>
    /// <returns>
    /// The unit with the lowest definition of every combination of range, movement, size, and weapon flags, as these
    /// decide where a unit can stand and what it can hit.
    /// </returns>
    internal static IReadOnlyList<DefenseAttacker> SelectAttackers(IEnumerable<GameSpriteFaction> enemyFactions,
        int maximumTechLevel, double minimumRangeTiles)
    {
        HashSet<GameSpriteFaction> factions = [.. enemyFactions];
        var attackers = new List<DefenseAttacker>();
        foreach (ProductionDefinition product in ProductionDefinitionCatalog.All
            .Where(product => factions.Contains(product.Faction) &&
                product.Kind is ProductionProductKind.Vehicle or ProductionProductKind.Infantry &&
                product.RequiredUpgradeLevel <= maximumTechLevel)
            .OrderBy(product => product.DefinitionId))
        {
            if (!UnitDefinitionCatalog.TryGet(product.DefinitionId, out UnitDefinition? unit) ||
                unit.MovementType == UnitMovementType.Air ||
                !CombatLoadoutResolver.TryResolve(product.DefinitionId, 0, out CombatDefinition? combat) ||
                !combat.IsArmed || !combat.HasUsableRange ||
                combat.MaximumRangeInPixels < minimumRangeTiles * CombatDefinition.PixelsPerTile ||
                WeaponCatalog.Get(combat.WeaponIds[0]).Flags.HasFlag(WeaponFlags.AirTargetsOnly))
            {
                continue;
            }

            if (!attackers.Any(known => IsAlike(known, unit, combat)))
            {
                attackers.Add(new DefenseAttacker(product.DefinitionId, combat));
            }
        }

        return attackers;
    }

    /// <summary>Finds the exposure of every own building at one tick.</summary>
    /// <param name="state">The rebuilt state of the tick.</param>
    /// <param name="tick">The tick.</param>
    /// <param name="playerId">The reviewed player.</param>
    /// <param name="enemyId">An enemy player, whose path search and alliances the attackers use.</param>
    /// <param name="enemyStarts">The start tiles of the enemies.</param>
    /// <param name="attackers">The enemy unit types.</param>
    /// <param name="isInsideCamp">Tells whether a cell belongs to the camp's region.</param>
    /// <param name="standing">The structures standing at the tick.</param>
    /// <returns>The situation of the tick.</returns>
    internal static DefenseSituation Analyze(PlacementState state, int tick, int playerId, int enemyId,
        IReadOnlyList<Point> enemyStarts, IReadOnlyList<DefenseAttacker> attackers, Func<Point, bool> isInsideCamp,
        IReadOnlyList<RecordedStructure> standing)
    {
        Dictionary<Guid, StructureEntity> entities = state.State.Map.Entities.OfType<StructureEntity>()
            .ToDictionary(structure => structure.Id);
        RecordedStructure[] buildings = [.. standing.Where(structure => structure.Owner == playerId &&
            structure.Kind == nameof(Building) && entities.ContainsKey(structure.Id))];
        RecordedStructure[] towers = [.. standing.Where(structure => structure.Owner == playerId &&
            structure.Kind == nameof(Tower) && entities.TryGetValue(structure.Id, out StructureEntity? tower) &&
            tower.State == StructureState.Operational)];
        if (buildings.Length == 0 || attackers.Count == 0)
        {
            return new DefenseSituation(tick, towers, []);
        }

        int reachTiles = (int)Math.Ceiling(attackers.Max(attacker => attacker.Combat.MaximumRangeInPixels) /
            (double)CombatDefinition.PixelsPerTile) + 3;
        Rectangle window = Window(buildings, reachTiles, state.State.Map);
        var engaged = new Dictionary<Point, bool>();
        var outside = buildings.ToDictionary(building => building.Id, _ => new HashSet<Point>());
        var inside = buildings.ToDictionary(building => building.Id, _ => new HashSet<Point>());
        var outsideByAttacker = buildings.ToDictionary(building => building.Id, _ => new Dictionary<int, int>());
        AiSpatialQueries spatial = state.Spatial(enemyId);
        foreach (DefenseAttacker attacker in attackers)
        {
            AiPathCostMap[] reaches = [.. enemyStarts
                .Select(start => FindReach(spatial, attacker.DefinitionId, start))
                .OfType<AiPathCostMap>()];
            double rangeTiles = attacker.Combat.MaximumRangeInPixels / (double)CombatDefinition.PixelsPerTile + 2;
            for (int row = window.Top; row < window.Bottom; row++)
            {
                for (int column = window.Left; column < window.Right; column++)
                {
                    var cell = new Point(column, row);
                    if (!reaches.Any(reach => reach.GetCost(cell) is not null))
                    {
                        continue;
                    }

                    FixedVector2 position = ToPosition(cell);
                    RecordedStructure[] targets = [.. buildings.Where(building =>
                        Vector2.Distance(cell.ToVector2(), building.Tile.ToVector2()) <= rangeTiles &&
                        state.EvaluateAttack(position, enemyId, attacker.Combat,
                            AttackTarget.FromEntity(entities[building.Id])) == AttackReadiness.Ready)];
                    if (targets.Length == 0)
                    {
                        continue;
                    }

                    if (!engaged.TryGetValue(cell, out bool isEngaged))
                    {
                        isEngaged = towers.Any(tower => CanEngage(state, playerId, tower, cell));
                        engaged.Add(cell, isEngaged);
                    }

                    if (isEngaged)
                    {
                        continue;
                    }

                    bool isInside = isInsideCamp(cell);
                    foreach (RecordedStructure target in targets)
                    {
                        if (isInside)
                        {
                            inside[target.Id].Add(cell);
                            continue;
                        }

                        outside[target.Id].Add(cell);
                        Dictionary<int, int> counts = outsideByAttacker[target.Id];
                        counts[attacker.DefinitionId] = counts.GetValueOrDefault(attacker.DefinitionId) + 1;
                    }
                }
            }
        }

        return new DefenseSituation(tick, towers, [.. buildings
            .Where(building => outside[building.Id].Count + inside[building.Id].Count > 0)
            .Select(building => new BuildingExposure(building, Sorted(outside[building.Id]), Sorted(inside[building.Id]),
                outsideByAttacker[building.Id]))]);
    }

    /// <summary>Finds the buildable tower site that would engage the most of some cells.</summary>
    /// <param name="state">The rebuilt state.</param>
    /// <param name="playerId">The player who would build the tower.</param>
    /// <param name="towerDefinitionId">The tower.</param>
    /// <param name="cells">The unanswered firing positions.</param>
    /// <returns>The anchor and the number of cells it would engage, or <see langword="null"/> when no site helps.</returns>
    internal static (Point Anchor, int Engaged)? FindBestTowerSite(PlacementState state, int playerId,
        int towerDefinitionId, IReadOnlyCollection<Point> cells)
    {
        if (cells.Count == 0)
        {
            return null;
        }

        CombatDefinition combat = CombatDefinitionCatalog.Get(towerDefinitionId);
        BuildingFootprint footprint = BuildingDefinitionCatalog.Get(towerDefinitionId).Footprint;
        int reachTiles = combat.MaximumRangeInPixels / CombatDefinition.PixelsPerTile + 1;
        int left = Math.Max(0, cells.Min(cell => cell.X) - reachTiles);
        int top = Math.Max(0, cells.Min(cell => cell.Y) - reachTiles);
        int right = Math.Min(state.State.Map.WidthInTiles - 1, cells.Max(cell => cell.X) + reachTiles);
        int bottom = Math.Min(state.State.Map.HeightInTiles - 1, cells.Max(cell => cell.Y) + reachTiles);
        AiSpatialQueries spatial = state.Spatial(playerId);
        (Point Anchor, int Engaged)? best = null;
        for (int row = top; row <= bottom; row++)
        {
            for (int column = left; column <= right; column++)
            {
                FixedVector2 position = footprint.GetAnchorPosition(column, row);
                if (spatial.EvaluateBuildingPlacement(towerDefinitionId, position) != AiBuildingPlacementStatus.CanPlace)
                {
                    continue;
                }

                int engaged = cells.Count(cell => state.EvaluateAttack(position, playerId, combat,
                    AttackTarget.OnGround(ToPosition(cell))) == AttackReadiness.Ready);
                if (engaged > (best?.Engaged ?? 0))
                {
                    best = (new Point(column, row), engaged);
                }
            }
        }

        return best;
    }

    /// <summary>Tells for every own tower why it cannot engage a unit on a cell.</summary>
    /// <param name="state">The rebuilt state.</param>
    /// <param name="playerId">The reviewed player.</param>
    /// <param name="towers">The own operational towers.</param>
    /// <param name="cell">The unanswered firing position.</param>
    /// <returns>The game's verdict per tower tile, for example <c>TooFar</c> or <c>BlockedLineOfSight</c>.</returns>
    internal static Dictionary<string, string> ExplainTowers(PlacementState state, int playerId,
        IEnumerable<RecordedStructure> towers, Point cell) =>
        towers.ToDictionary(tower => $"{tower.Tile.X},{tower.Tile.Y}", tower => state.EvaluateAttack(tower.Position,
            playerId, CombatDefinitionCatalog.Get(tower.DefinitionId), AttackTarget.OnGround(ToPosition(cell))).ToString());

    /// <summary>Gets whether a tower can engage a unit standing on a cell.</summary>
    /// <param name="state">The rebuilt state.</param>
    /// <param name="playerId">The tower's owner.</param>
    /// <param name="tower">The tower.</param>
    /// <param name="cell">The cell.</param>
    /// <returns>Whether the game lets the tower fire.</returns>
    internal static bool CanEngage(PlacementState state, int playerId, RecordedStructure tower, Point cell) =>
        CombatDefinitionCatalog.TryGet(tower.DefinitionId, out CombatDefinition? combat) && combat.IsArmed &&
        state.EvaluateAttack(tower.Position, playerId, combat, AttackTarget.OnGround(ToPosition(cell))) ==
            AttackReadiness.Ready;

    /// <summary>Gets whether an attacker already represents a unit that stands and shoots alike.</summary>
    /// <param name="known">The selected attacker.</param>
    /// <param name="unit">The candidate unit.</param>
    /// <param name="combat">The candidate's combat values.</param>
    /// <returns>Whether both share range, movement, size, and weapon flags.</returns>
    private static bool IsAlike(DefenseAttacker known, UnitDefinition unit, CombatDefinition combat)
    {
        UnitDefinition knownUnit = UnitDefinitionCatalog.Get(known.DefinitionId);
        return known.Combat.MaximumRangeInPixels == combat.MaximumRangeInPixels &&
            known.Combat.MinimumRangeInPixels == combat.MinimumRangeInPixels &&
            knownUnit.MovementType == unit.MovementType &&
            knownUnit.NavigationSizeInTiles == unit.NavigationSizeInTiles &&
            WeaponCatalog.Get(known.Combat.WeaponIds[0]).Flags == WeaponCatalog.Get(combat.WeaponIds[0]).Flags;
    }

    /// <summary>Finds the cells a unit reaches from an enemy start, or from the nearest usable anchor around it.</summary>
    /// <param name="spatial">The enemy's spatial queries.</param>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="start">The enemy start tile.</param>
    /// <returns>The reached cells, or <see langword="null"/> when no anchor around the start is usable.</returns>
    internal static AiPathCostMap? FindReach(AiSpatialQueries spatial, int definitionId, Point start)
    {
        for (int radius = 0; radius <= StartSearchRadius; radius++)
        {
            for (int row = start.Y - radius; row <= start.Y + radius; row++)
            {
                for (int column = start.X - radius; column <= start.X + radius; column++)
                {
                    var anchor = new Point(column, row);
                    if (Math.Max(Math.Abs(column - start.X), Math.Abs(row - start.Y)) != radius ||
                        !spatial.IsTerrainPassable(definitionId, anchor))
                    {
                        continue;
                    }

                    AiPathCostMap reach = spatial.FindPathCosts(definitionId, anchor, int.MaxValue);
                    if (reach.GetCost(anchor) is not null)
                    {
                        return reach;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>Gets the cells around the buildings within the attackers' reach.</summary>
    /// <param name="buildings">The own buildings.</param>
    /// <param name="reachTiles">The range of the farthest-reaching attacker, with margin.</param>
    /// <param name="map">The map.</param>
    /// <returns>The window, clipped to the map.</returns>
    private static Rectangle Window(IEnumerable<RecordedStructure> buildings, int reachTiles, GameMap map)
    {
        Rectangle[] bounds = [.. buildings.Select(building => BuildingDefinitionCatalog.Get(building.DefinitionId)
            .Footprint.GetTileBounds(building.Tile.X, building.Tile.Y))];
        int left = Math.Max(0, bounds.Min(rectangle => rectangle.Left) - reachTiles);
        int top = Math.Max(0, bounds.Min(rectangle => rectangle.Top) - reachTiles);
        int right = Math.Min(map.WidthInTiles, bounds.Max(rectangle => rectangle.Right) + reachTiles);
        int bottom = Math.Min(map.HeightInTiles, bounds.Max(rectangle => rectangle.Bottom) + reachTiles);
        return new Rectangle(left, top, right - left, bottom - top);
    }

    /// <summary>Gets the position of a unit standing on a cell.</summary>
    /// <param name="cell">The cell.</param>
    /// <returns>The tile corner of the cell.</returns>
    private static FixedVector2 ToPosition(Point cell) =>
        FixedVector2.FromPixels(cell.X * MapTile.WidthInPixels, cell.Y * MapTile.HeightInPixels);

    /// <summary>Orders cells by row and column.</summary>
    /// <param name="cells">The cells.</param>
    /// <returns>The ordered cells.</returns>
    private static Point[] Sorted(IEnumerable<Point> cells) =>
        [.. cells.OrderBy(cell => cell.Y).ThenBy(cell => cell.X)];
}
