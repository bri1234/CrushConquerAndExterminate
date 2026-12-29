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
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Production;
using GameRecordingLib;
using GameRecordingLib.Records;
using Microsoft.Xna.Framework;

namespace GameReviewLib.Placement;

/// <summary>The defense of one player's camp over a recorded match, evaluated once for every defense check.</summary>
/// <remarks>
/// The defense is evaluated from the tick the player's first tower became operational, at every tick an own structure
/// appeared, changed its state, or disappeared. Before the first tower every building is exposed by choice, so the
/// checks would only report the build order.
/// </remarks>
internal sealed class DefenseReview
{
    private readonly MatchRecording _recording;
    private readonly StructureTimeline _timeline;
    private readonly int _playerId;
    private readonly HashSet<int> _regionsAroundCamp;
    private readonly IReadOnlyList<Point> _enemyStarts;

    /// <summary>Creates a review that could not run.</summary>
    /// <param name="reason">Why it could not run.</param>
    private DefenseReview(string reason)
    {
        _recording = null!;
        _timeline = null!;
        _regionsAroundCamp = [];
        _enemyStarts = [];
        NotAssessedReason = reason;
        Situations = [];
        Attackers = [];
    }

    /// <summary>Creates the review of a player whose camp was evaluated.</summary>
    /// <param name="recording">The recording.</param>
    /// <param name="timeline">The structures of the recording.</param>
    /// <param name="playerId">The reviewed player.</param>
    /// <param name="campRegion">The camp's region.</param>
    /// <param name="enemyId">An enemy player.</param>
    /// <param name="enemyStarts">The start tiles of the enemies.</param>
    /// <param name="attackers">The enemy unit types.</param>
    /// <param name="situations">The evaluated ticks.</param>
    /// <param name="regionsAroundCamp">The regions enemies reach without entering the camp's region.</param>
    private DefenseReview(MatchRecording recording, StructureTimeline timeline, int playerId, int campRegion,
        int enemyId, IReadOnlyList<Point> enemyStarts, IReadOnlyList<DefenseAttacker> attackers,
        IReadOnlyList<DefenseSituation> situations, HashSet<int> regionsAroundCamp)
    {
        _recording = recording;
        _timeline = timeline;
        _playerId = playerId;
        _regionsAroundCamp = regionsAroundCamp;
        _enemyStarts = enemyStarts;
        CampRegion = campRegion;
        EnemyId = enemyId;
        Attackers = attackers;
        Situations = situations;
    }

    /// <summary>Gets why the defense could not be evaluated, or <see langword="null"/> when it was.</summary>
    internal string? NotAssessedReason { get; }

    /// <summary>Gets the evaluated ticks in order.</summary>
    internal IReadOnlyList<DefenseSituation> Situations { get; }

    /// <summary>Gets the camp's region.</summary>
    internal int CampRegion { get; }

    /// <summary>Gets an enemy player, whose path search the attackers use.</summary>
    internal int EnemyId { get; }

    /// <summary>Gets the enemy unit types the camp is tested against.</summary>
    internal IReadOnlyList<DefenseAttacker> Attackers { get; }

    /// <summary>Evaluates the defense of one player.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The review.</returns>
    internal static DefenseReview Create(ReviewContext context)
    {
        MatchRecording recording = context.Recording;
        if (recording.SnapshotTicks.Count == 0)
        {
            return new DefenseReview("the recording has no snapshot of the starting structures");
        }

        Point headquarters = context.HeadquartersTile;
        int campRegion = recording.Terrain.RegionIds[headquarters.Y][headquarters.X];
        if (campRegion == 0)
        {
            return new DefenseReview("the headquarters lies outside every region");
        }

        HeadlessPlayerMetadata[] enemies = [.. recording.Setup.Match.Players
            .Where(player => player.TeamId != context.Player.TeamId)];
        if (enemies.Length == 0)
        {
            return new DefenseReview("the match has no enemy");
        }

        StructureTimeline timeline = context.Structures;
        int? firstTower = timeline.Structures
            .Where(structure => structure.Owner == context.PlayerId && structure.Kind == nameof(Tower))
            .SelectMany(structure => structure.States.Where(change => change.State == StructureState.Operational))
            .Select(change => (int?)change.Tick)
            .Min();
        if (firstTower is not int start)
        {
            return new DefenseReview("the player had no operational tower");
        }

        IReadOnlyList<DefenseAttacker> attackers = DefenseAnalysis.SelectAttackers(
            enemies.Select(enemy => enemy.Faction), recording.Setup.Match.MaximumTechLevel,
            context.Thresholds.DefenseAttackerMinimumRangeTiles);
        int[] ticks = [.. timeline.ChangeTicks(context.PlayerId)
            .Where(tick => tick > start && tick < context.LastTick)
            .Prepend(start)];
        var situations = new List<DefenseSituation>();
        foreach (int tick in ticks)
        {
            using PlacementState state = PlacementState.Rebuild(recording, timeline, tick);
            situations.Add(DefenseAnalysis.Analyze(state, tick, context.PlayerId, enemies[0].PlayerId,
                context.EnemyStartTiles, attackers, cell => recording.Terrain.RegionIds[cell.Y][cell.X] == campRegion,
                [.. timeline.StandingAt(tick)]));
        }

        return new DefenseReview(recording, timeline, context.PlayerId, campRegion, enemies[0].PlayerId,
            context.EnemyStartTiles, attackers, situations,
            FindRegionsAroundCamp(recording.Terrain, context.EnemyStartTiles, campRegion));
    }

    /// <summary>Gets whether enemies reach a cell's region without entering the camp's region.</summary>
    /// <param name="cell">The cell.</param>
    /// <returns>Whether a route around the camp leads there.</returns>
    internal bool IsReachableAroundCamp(Point cell) =>
        _regionsAroundCamp.Contains(_recording.Terrain.RegionIds[cell.Y][cell.X]);

    /// <summary>Lists the cells outside the camp around a tile that an enemy ground vehicle reaches from a start.</summary>
    /// <param name="state">The rebuilt state.</param>
    /// <param name="center">The tile the cells lie around.</param>
    /// <param name="radiusTiles">The largest distance from the tile.</param>
    /// <returns>The reachable cells outside the camp's region.</returns>
    /// <remarks>The vehicle is the first attacker that drives on the ground with the size of a vehicle.</remarks>
    internal IReadOnlyList<Point> FindEnemyCellsOutside(PlacementState state, Point center, double radiusTiles)
    {
        DefenseAttacker mover = Attackers.FirstOrDefault(attacker =>
                UnitDefinitionCatalog.Get(attacker.DefinitionId) is { MovementType: UnitMovementType.Ground } unit &&
                unit.NavigationSizeInTiles > 1) ?? Attackers[0];
        AiPathCostMap[] reaches = [.. _enemyStarts
            .Select(start => DefenseAnalysis.FindReach(state.Spatial(EnemyId), mover.DefinitionId, start))
            .OfType<AiPathCostMap>()];
        var cells = new List<Point>();
        int radius = (int)Math.Ceiling(radiusTiles);
        for (int row = Math.Max(0, center.Y - radius); row <= Math.Min(_recording.Terrain.Height - 1, center.Y + radius); row++)
        {
            for (int column = Math.Max(0, center.X - radius); column <= Math.Min(_recording.Terrain.Width - 1, center.X + radius); column++)
            {
                var cell = new Point(column, row);
                if (_recording.Terrain.RegionIds[row][column] != CampRegion &&
                    Vector2.Distance(cell.ToVector2(), center.ToVector2()) <= radiusTiles &&
                    reaches.Any(reach => reach.GetCost(cell) is not null))
                {
                    cells.Add(cell);
                }
            }
        }

        return cells;
    }

    /// <summary>Finds the buildable tower site that would engage the most of some cells at a tick.</summary>
    /// <param name="situation">The evaluated tick.</param>
    /// <param name="cells">The unanswered firing positions.</param>
    /// <returns>The tower, its anchor, and how many cells it engages, or <see langword="null"/> when none helps.</returns>
    internal (int TowerDefinitionId, Point Anchor, int Engaged)? FindBestTowerSite(DefenseSituation situation,
        IReadOnlyCollection<Point> cells)
    {
        int tower = SelectTower(situation);
        using PlacementState state = PlacementState.Rebuild(_recording, _timeline, situation.Tick);
        return DefenseAnalysis.FindBestTowerSite(state, _playerId, tower, cells) is { } site
            ? (tower, site.Anchor, site.Engaged)
            : null;
    }

    /// <summary>Tells for every own tower why it cannot engage a unit on a cell at a tick.</summary>
    /// <param name="situation">The evaluated tick.</param>
    /// <param name="cell">The unanswered firing position.</param>
    /// <returns>The game's verdict per tower tile.</returns>
    internal Dictionary<string, string> ExplainTowers(DefenseSituation situation, Point cell)
    {
        using PlacementState state = PlacementState.Rebuild(_recording, _timeline, situation.Tick);
        return DefenseAnalysis.ExplainTowers(state, _playerId, situation.Towers, cell);
    }

    /// <summary>Selects the tower a better site is searched for.</summary>
    /// <param name="situation">The evaluated tick.</param>
    /// <returns>The player's most common ground tower, or the faction's second tower without one.</returns>
    private int SelectTower(DefenseSituation situation)
    {
        int[] built = [.. situation.Towers
            .Select(tower => tower.DefinitionId)
            .Where(id => CombatDefinitionCatalog.TryGet(id, out CombatDefinition? combat) && combat.IsArmed &&
                !WeaponCatalog.Get(combat.WeaponIds[0]).Flags.HasFlag(WeaponFlags.AirTargetsOnly))];
        if (built.Length > 0)
        {
            return built.GroupBy(id => id).OrderByDescending(group => group.Count()).ThenBy(group => group.Key).First().Key;
        }

        var faction = _recording.Setup.Match.Players.Single(player => player.PlayerId == _playerId).Faction;
        return ProductionDefinitionCatalog.All
            .Where(product => product.Faction == faction && product.Kind == ProductionProductKind.Tower &&
                product.RequiredUpgradeLevel == 2)
            .Select(product => product.DefinitionId)
            .First();
    }

    /// <summary>Finds the regions enemies reach from their starts without entering the camp's region.</summary>
    /// <param name="terrain">The terrain with its regions and chokepoints.</param>
    /// <param name="enemyStarts">The enemy start tiles.</param>
    /// <param name="campRegion">The camp's region.</param>
    /// <returns>The reachable regions.</returns>
    private static HashSet<int> FindRegionsAroundCamp(TerrainRecord terrain, IEnumerable<Point> enemyStarts,
        int campRegion)
    {
        var reached = new HashSet<int>(enemyStarts
            .Select(start => terrain.RegionIds[start.Y][start.X])
            .Where(region => region != 0 && region != campRegion));
        var pending = new Queue<int>(reached);
        while (pending.TryDequeue(out int region))
        {
            foreach (ChokepointRecord chokepoint in terrain.Chokepoints
                .Where(chokepoint => chokepoint.FirstRegionId == region || chokepoint.SecondRegionId == region))
            {
                int next = chokepoint.FirstRegionId == region ? chokepoint.SecondRegionId : chokepoint.FirstRegionId;
                if (next != campRegion && reached.Add(next))
                {
                    pending.Enqueue(next);
                }
            }
        }

        return reached;
    }
}
