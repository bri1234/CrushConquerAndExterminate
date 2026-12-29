/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.BuildingPlacement.CampLayout;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Entity;
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Opening;

/// <summary>Moves own ground units off a prospective construction footprint.</summary>
/// <remarks>
/// A tanker on its delivery shuttle is left alone: it drives on by itself, while a move order would park it at the
/// destination for good and stop its deliveries.
/// </remarks>
public sealed class BuildingSiteClearance
{
    private const int MarginInTiles = 2;
    private const int MaximumSearchRadiusInTiles = 12;
    private const int MaximumPathCost = MaximumSearchRadiusInTiles * 14;
    private const int ReorderDelayTicks = 150;
    private const int MaximumMovesPerDecision = 3;

    private readonly Dictionary<Guid, int> _lastOrderTicks = [];
    private readonly HashSet<Guid> _clearingUnitIds = [];
    private int _decisionTick = -1;
    private int _movesThisDecision;

    /// <summary>Captures cooldowns so save/load cannot immediately repeat clearance orders.</summary>
    public Dictionary<Guid, int> SaveOrders() => new(_lastOrderTicks);

    /// <summary>Restores detached order cooldowns; current claims are rebuilt from own observations.</summary>
    public void RestoreOrders(IReadOnlyDictionary<Guid, int> orders)
    {
        _lastOrderTicks.Clear();
        foreach (var pair in orders) _lastOrderTicks.Add(pair.Key, pair.Value);
    }

    /// <summary>Gets the units reserved for clearing a construction site in this decision.</summary>
    public IReadOnlySet<Guid> ClearingUnitIds => _clearingUnitIds;

    /// <summary>Starts the next decision and clears its current unit claims.</summary>
    /// <param name="tick">The current decision tick.</param>
    public void BeginDecision(int tick)
    {
        if (_decisionTick == tick)
        {
            return;
        }

        _decisionTick = tick;
        _movesThisDecision = 0;
        _clearingUnitIds.Clear();
    }

    /// <summary>Sends units blocking a construction footprint to reachable tiles outside it.</summary>
    /// <param name="world">The current world view.</param>
    /// <param name="commands">The current command issuer.</param>
    /// <param name="site">The complete reserved footprint of the building.</param>
    public void Clear(AiWorldView world, AiCommandIssuer commands, Rectangle site) => Clear(world, commands, site, null);

    /// <summary>Clears a footprint while retaining the orders of explicitly reserved units.</summary>
    /// <param name="world">The current world view.</param>
    /// <param name="commands">The current command issuer.</param>
    /// <param name="site">The complete reserved footprint.</param>
    /// <param name="excludedUnitIds">Current command owners whose units must retain their orders.</param>
    /// <param name="allowBlockedStartEscape">Allows engine movement out of an initially occupied navigation footprint.</param>
    public void Clear(AiWorldView world, AiCommandIssuer commands, Rectangle site, IReadOnlySet<Guid>? excludedUnitIds, bool allowBlockedStartEscape = false)
    {
        // The game's placement check blocks the tile that contains a unit's position, not its navigation cell.
        AiMobileObservation[] blockers = world.OwnUnitObservations
            .Where(unit => unit.ContainerEntityId is null && !unit.IsAirborne && !IsShuttlingTanker(unit) &&
                excludedUnitIds?.Contains(unit.Id) != true &&
                site.Contains(AiGeometry.GetTile(unit.Position)))
            .OrderBy(unit => unit.Id)
            .ToArray();
        var parking = new Rectangle(site.X - MarginInTiles, site.Y - MarginInTiles,
            site.Width + 2 * MarginInTiles, site.Height + 2 * MarginInTiles);
        var taken = world.OwnUnitObservations
            .Where(unit => unit.ContainerEntityId is null && !unit.IsAirborne)
            .Select(unit => AiGeometry.GetCell(unit.Position))
            .ToHashSet();

        foreach (AiMobileObservation blocker in blockers)
        {
            _clearingUnitIds.Add(blocker.Id);
            if (blocker.IsLeavingProducer ||
                _movesThisDecision >= MaximumMovesPerDecision || commands.RemainingBudget == 0 ||
                _lastOrderTicks.TryGetValue(blocker.Id, out int lastTick) &&
                world.CurrentTick - lastTick < ReorderDelayTicks)
            {
                continue;
            }

            Point start = AiGeometry.GetCell(blocker.Position);
            AiPathCostMap paths = world.Spatial.FindPathCosts(
                blocker.DefinitionId, start, MaximumPathCost);
            if (allowBlockedStartEscape && paths.GetCost(start) is null)
            {
                paths = ExistingCampBuildings.FindTrafficReach(world.Spatial, blocker.DefinitionId, start);
                start = paths.Start;
            }
            if (FindParkingTile(paths, start, parking, taken) is not { } destination ||
                !commands.Move(blocker.Id, AiGeometry.GetPosition(destination)).Accepted)
            {
                continue;
            }

            taken.Add(destination);
            _lastOrderTicks[blocker.Id] = world.CurrentTick;
            _movesThisDecision++;
        }
    }

    /// <summary>Gets whether a unit is a tanker that shuttles between its structures on its own.</summary>
    /// <param name="unit">The own unit.</param>
    /// <returns>Whether the tanker is not under manual position control.</returns>
    private static bool IsShuttlingTanker(AiMobileObservation unit) =>
        unit.IsOilTanker && unit.TankerControlMode is not TankerControlMode.ManualPosition;

    /// <summary>Removes cooldown entries after their units have left every active construction site.</summary>
    public void PruneOrders()
    {
        foreach (Guid id in _lastOrderTicks.Keys.Where(id => !_clearingUnitIds.Contains(id)).ToArray())
        {
            _lastOrderTicks.Remove(id);
        }
    }

    /// <summary>Finds the nearest reachable parking tile outside a construction site and its margin.</summary>
    /// <param name="paths">Reachable tiles for the blocking unit.</param>
    /// <param name="start">The unit's current navigation cell.</param>
    /// <param name="parking">The site and its free margin.</param>
    /// <param name="taken">Occupied or already assigned parking cells.</param>
    /// <returns>The parking cell, or null when none is reachable nearby.</returns>
    private static Point? FindParkingTile(AiPathCostMap paths, Point start, Rectangle parking,
        IReadOnlySet<Point> taken)
    {
        for (int radius = 1; radius <= MaximumSearchRadiusInTiles; radius++)
        {
            Point? best = null;
            int bestCost = int.MaxValue;
            for (int row = start.Y - radius; row <= start.Y + radius; row++)
            {
                for (int column = start.X - radius; column <= start.X + radius; column++)
                {
                    var tile = new Point(column, row);
                    int? cost = paths.GetCost(tile);
                    if (Math.Max(Math.Abs(column - start.X), Math.Abs(row - start.Y)) != radius ||
                        parking.Contains(tile) || taken.Contains(tile) || cost is not int routeCost ||
                        routeCost >= bestCost)
                    {
                        continue;
                    }

                    best = tile;
                    bestCost = routeCost;
                }
            }

            if (best is not null)
            {
                return best;
            }
        }

        return null;
    }
}
