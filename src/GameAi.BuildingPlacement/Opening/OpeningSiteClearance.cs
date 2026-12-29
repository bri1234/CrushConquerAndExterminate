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
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Opening;

/// <summary>Keeps a site of the opening free of own units until its vehicle deploys there.</summary>
/// <remarks>
/// The sites are those of the headquarters and of the first oil extractor. The game's placement check treats own units
/// like any other obstacle; only the deploying vehicle itself is exempt. A unit on the site therefore blocks the
/// deployment, and it blocks the one tile its position lies in. The units are sent off as soon as they are found
/// there, so the vehicle rarely has to wait on arrival.
/// <para>
/// The opening's two vehicles are never moved: each deploys on a site of its own, and the one crossing the other's
/// site leaves it by itself on its way, so the other one waits for it instead.
/// </para>
/// </remarks>
public sealed class OpeningSiteClearance
{
    /// <summary>The free tiles kept between the site and a unit sent off it.</summary>
    private const int MarginInTiles = 2;

    /// <summary>The largest distance from a unit at which a free tile is searched.</summary>
    private const int MaximumSearchRadiusInTiles = 12;

    /// <summary>The ticks a unit is given to leave the site before it is sent off again.</summary>
    private const int ReorderDelayTicks = 150;

    /// <summary>The tick of the last order per unit that is still on the site.</summary>
    private readonly Dictionary<Guid, int> _orders = [];

    /// <summary>Captures cooldowns so save/load cannot immediately repeat clearance orders.</summary>
    public Dictionary<Guid, int> SaveOrders() => new(_orders);

    /// <summary>Restores detached order cooldowns; current claims are rebuilt from own observations.</summary>
    public void RestoreOrders(IReadOnlyDictionary<Guid, int> orders)
    {
        _orders.Clear();
        foreach (var pair in orders) _orders.Add(pair.Key, pair.Value);
    }

    /// <summary>Gets the units sent off the site that have not left it yet.</summary>
    public IReadOnlyCollection<Guid> OrderedUnits => _orders.Keys;

    /// <summary>Sends the own units that block the site off it and reports whether any still blocks it.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="commands">The command issuer of the current decision.</param>
    /// <param name="site">The tiles of the building's footprint.</param>
    /// <param name="deployingVehicle">The vehicle that deploys on the site, which never blocks it.</param>
    /// <param name="inventory">The opening's vehicles, which are not moved.</param>
    /// <returns>Whether an own unit other than the deploying vehicle still stands on the site.</returns>
    public bool Clear(AiWorldView world, AiCommandIssuer commands, Rectangle site, Guid? deployingVehicle,
        OpeningInventory inventory)
    {
        // The game's placement check blocks the tile that contains a unit's position, not its navigation cell.
        AiMobileObservation[] blockers = world.OwnUnitObservations
            .Where(unit => unit.Id != deployingVehicle && unit.ContainerEntityId is null &&
                !unit.IsAirborne && site.Contains(AiGeometry.GetTile(unit.Position)))
            .ToArray();
        foreach (Guid unit in _orders.Keys.Where(unit => blockers.All(blocker => blocker.Id != unit)).ToArray())
        {
            _orders.Remove(unit);
        }

        var parking = new Rectangle(site.X - MarginInTiles, site.Y - MarginInTiles,
            site.Width + 2 * MarginInTiles, site.Height + 2 * MarginInTiles);
        var taken = new HashSet<Point>();
        foreach (AiMobileObservation blocker in blockers)
        {
            if (blocker.Id == inventory.MobileOilExtractor?.Id || blocker.Id == inventory.MobileHeadquarters?.Id ||
                blocker.IsLeavingProducer ||
                _orders.TryGetValue(blocker.Id, out int tick) && world.CurrentTick - tick < ReorderDelayTicks ||
                FindFreeTile(world.Spatial, blocker, parking, taken) is not { } target)
            {
                continue;
            }

            taken.Add(target);
            commands.Move(blocker.Id, AiGeometry.GetPosition(target));
            _orders[blocker.Id] = world.CurrentTick;
        }

        return blockers.Length > 0;
    }

    /// <summary>Finds the nearest tile outside an area that the unit's terrain rules allow it to stand on.</summary>
    /// <param name="spatial">The spatial queries of the decision.</param>
    /// <param name="unit">The unit to send off.</param>
    /// <param name="area">The area to leave, the site with its margin.</param>
    /// <param name="taken">The tiles already chosen for other units in this decision.</param>
    /// <returns>The nearest such tile, ties broken by row and column, or null within the search radius.</returns>
    private static Point? FindFreeTile(AiSpatialQueries spatial, AiMobileObservation unit, Rectangle area,
        IReadOnlySet<Point> taken)
    {
        Point start = AiGeometry.GetCell(unit.Position);
        for (int radius = 1; radius <= MaximumSearchRadiusInTiles; radius++)
        {
            Point? best = null;
            int bestDistance = int.MaxValue;
            for (int y = start.Y - radius; y <= start.Y + radius; y++)
            {
                for (int x = start.X - radius; x <= start.X + radius; x++)
                {
                    var tile = new Point(x, y);
                    int distance = (x - start.X) * (x - start.X) + (y - start.Y) * (y - start.Y);
                    if (Math.Max(Math.Abs(x - start.X), Math.Abs(y - start.Y)) != radius || distance >= bestDistance ||
                        area.Contains(tile) || taken.Contains(tile) || !spatial.IsTerrainPassable(unit.DefinitionId, tile))
                    {
                        continue;
                    }

                    best = tile;
                    bestDistance = distance;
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
