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

using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameRecordingLib.Records;
using GameReviewLib.Placement;
using Microsoft.Xna.Framework;

namespace GameReviewLib.Triggers;

/// <summary>The camp layout checks.</summary>
internal static class CampTriggers
{
    private const string Category = "camp";

    /// <summary>Fires for every unit that was blocked for too long at a sample.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome Access(ReviewContext context)
    {
        var worst = new Dictionary<Guid, (int Tick, BlockedUnitSample Unit)>();
        foreach (PlayerTick sample in context.Samples)
        {
            foreach (BlockedUnitSample unit in sample.Player.BlockedUnits
                .Where(unit => unit.BlockedTicks >= context.Thresholds.BlockedTicks))
            {
                if (!worst.TryGetValue(unit.Id, out var known) || unit.BlockedTicks > known.Unit.BlockedTicks)
                {
                    worst[unit.Id] = (sample.Tick, unit);
                }
            }
        }

        return CheckOutcome.Assessed(worst.Values
            .OrderBy(entry => entry.Tick)
            .Select(entry => context.Finding("Access", Category, TriggerSeverity.Minor,
                entry.Tick - entry.Unit.BlockedTicks, entry.Tick,
                $"A unit (definition {entry.Unit.DefinitionId}) was blocked for {entry.Unit.BlockedTicks} ticks at " +
                $"{EconomyTriggers.Format(entry.Unit.Tile)} at {ReviewContext.Time(entry.Tick)}.", new()
                {
                    ["unitId"] = entry.Unit.Id,
                    ["definitionId"] = entry.Unit.DefinitionId,
                    ["tile"] = entry.Unit.Tile,
                    ["blockedTicks"] = entry.Unit.BlockedTicks,
                })));
    }

    /// <summary>
    /// Fires for every chokepoint of the camp region that no own tower can fire at, at the end of the recording.
    /// </summary>
    /// <remarks>
    /// A tower covers an entrance when the game lets it fire at a unit on at least one passage tile, which takes range,
    /// line of sight, cliffs, and blocking buildings into account. Mobile defenders are not considered, so this is a
    /// judgment trigger.
    /// </remarks>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome Coverage(ReviewContext context)
    {
        if (context.Recording.SnapshotTicks.Count == 0)
        {
            return CheckOutcome.NotAssessed("the recording has no snapshot");
        }

        Point headquarters = context.HeadquartersTile;
        int region = context.Recording.Terrain.RegionIds[headquarters.Y][headquarters.X];
        if (region == 0)
        {
            return CheckOutcome.NotAssessed("the headquarters lies outside every region");
        }

        int tick = context.LastTick;
        RecordedStructure[] towers = [.. context.Structures.StandingAt(tick)
            .Where(structure => structure.Owner == context.PlayerId && structure.Kind == nameof(Tower) &&
                structure.StateAt(tick) == StructureState.Operational)];
        using PlacementState state = PlacementState.Rebuild(context.Recording, context.Structures, tick);
        var findings = new List<TriggerFinding>();
        foreach (ChokepointRecord chokepoint in context.Recording.Terrain.Chokepoints
            .Where(chokepoint => chokepoint.FirstRegionId == region || chokepoint.SecondRegionId == region))
        {
            if (towers.Any(tower => chokepoint.Tiles.Any(tile => DefenseAnalysis.CanEngage(state, context.PlayerId,
                    tower, tile))))
            {
                continue;
            }

            RecordedStructure? nearest = towers.MinBy(tower => ReviewContext.Distance(tower.Tile, chokepoint.CenterTile));
            double? nearestEnemy = context.EnemyStartTiles.Count == 0
                ? null
                : context.EnemyStartTiles.Min(enemy => ReviewContext.Distance(enemy, chokepoint.CenterTile));
            findings.Add(context.Finding("Coverage", Category, TriggerSeverity.Minor, tick, null,
                $"No own tower can fire at the camp entrance at {EconomyTriggers.Format(chokepoint.CenterTile)} " +
                $"(width {chokepoint.Width})" +
                (nearest is null
                    ? "; there is no tower."
                    : $"; the nearest tower is {ReviewContext.Distance(nearest.Tile, chokepoint.CenterTile):F1} tiles away."),
                new()
                {
                    ["chokepointId"] = chokepoint.Id,
                    ["center"] = chokepoint.CenterTile,
                    ["width"] = chokepoint.Width,
                    ["nearestTowerDistance"] = nearest is null
                        ? null
                        : ReviewContext.Distance(nearest.Tile, chokepoint.CenterTile),
                    ["towerVerdicts"] = DefenseAnalysis.ExplainTowers(state, context.PlayerId, towers,
                        chokepoint.CenterTile),
                    ["nearestEnemyStartDistance"] = nearestEnemy,
                }));
        }

        return CheckOutcome.Assessed(findings);
    }

    /// <summary>Fires for every own building outside the defended radius at the end of the recording.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome RemoteAssets(ReviewContext context)
    {
        if (LastSnapshot(context) is not { } snapshot)
        {
            return CheckOutcome.NotAssessed("the recording has no snapshot");
        }

        double radius = context.Thresholds.DefendedRadiusTiles;
        return CheckOutcome.Assessed(snapshot.Entities
            .Where(entity => entity.Owner == context.PlayerId && entity.Kind == nameof(Building) &&
                ReviewContext.Distance(entity.Tile, context.HeadquartersTile) > radius)
            .Select(entity => context.Finding("RemoteAssets", Category, TriggerSeverity.Minor, snapshot.Tick, null,
                $"{entity.Name ?? $"Definition {entity.DefinitionId}"} at {EconomyTriggers.Format(entity.Tile)} stands " +
                $"{ReviewContext.Distance(entity.Tile, context.HeadquartersTile):F1} tiles from the headquarters, " +
                $"outside the defended radius of {radius} tiles.", new()
                {
                    ["entityId"] = entity.Id,
                    ["tile"] = entity.Tile,
                    ["distance"] = ReviewContext.Distance(entity.Tile, context.HeadquartersTile),
                })));
    }

    /// <summary>Fires for every own ground unit seen on terrain units may not enter, in any snapshot.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome Positions(ReviewContext context)
    {
        if (context.Recording.SnapshotTicks.Count == 0)
        {
            return CheckOutcome.NotAssessed("the recording has no snapshot");
        }

        var first = new Dictionary<Guid, (int Tick, EntitySnapshot Unit)>();
        foreach (int tick in context.Recording.SnapshotTicks)
        {
            foreach (EntitySnapshot unit in context.Recording.ReadSnapshot(tick).Entities
                .Where(entity => entity.Owner == context.PlayerId && entity.Kind is nameof(Infantry) or nameof(Vehicle) &&
                    entity.ContainerId is null && entity.Terrain.IsNoGo()))
            {
                first.TryAdd(unit.Id, (tick, unit));
            }
        }

        return CheckOutcome.Assessed(first.Values
            .OrderBy(entry => entry.Tick)
            .Select(entry => context.Finding("Positions", Category, TriggerSeverity.Minor, entry.Tick, null,
                $"{entry.Unit.Name ?? entry.Unit.Kind} stands on {entry.Unit.Terrain} terrain at " +
                $"{EconomyTriggers.Format(entry.Unit.Tile)} at {ReviewContext.Time(entry.Tick)}.", new()
                {
                    ["unitId"] = entry.Unit.Id,
                    ["tile"] = entry.Unit.Tile,
                    ["terrain"] = entry.Unit.Terrain.ToString(),
                })));
    }

    /// <summary>Reads the snapshot of the last recorded tick that has one.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The snapshot, or <see langword="null"/> when the recording has none.</returns>
    private static MatchSnapshot? LastSnapshot(ReviewContext context) =>
        context.Recording.SnapshotTicks.Count == 0
            ? null
            : context.Recording.ReadSnapshot(context.Recording.SnapshotTicks[^1]);
}
