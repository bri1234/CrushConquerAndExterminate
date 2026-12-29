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

using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Opening;

/// <summary>Drives the mobile headquarters onto its anchor and deploys it there, or nearby when the anchor fails.</summary>
/// <remarks>
/// <para>
/// The game deploys a headquarters where the vehicle stands, and the building's anchor is the tile that position
/// lies in. The vehicle is therefore sent to the corner of the anchor tile, the cell position whose tile is the
/// anchor itself. The footprint-aligned building position of <c>GetAnchorPosition</c> is no target: for an odd
/// footprint extent it lies half a tile off the corner, where the navigation may round to the neighboring cell.
/// The vehicle deploys only once it stands exactly on that corner, since a vehicle passing through already lies in
/// the anchor tile.
/// </para>
/// <para>
/// Own units on the site are sent off it (<see cref="OpeningSiteClearance"/>), and the headquarters waits for
/// them. It gives an anchor up only for what it cannot clear itself: another obstacle on the site, a route it does
/// not complete, or own units that still block the site after a long wait. It then takes the nearest free anchor
/// around the original one, and when none is left it deploys where it stands.
/// </para>
/// </remarks>
public sealed class HeadquartersDeployment
{
    /// <summary>The blocked movement after which the route to an anchor is given up.</summary>
    private const int MaximumBlockedTicks = 60;

    /// <summary>The route orders one anchor gets; a further lost order gives the anchor up.</summary>
    private const int MaximumMoveOrders = 3;

    /// <summary>The ticks the headquarters waits on its anchor for own units to leave the site.</summary>
    private const int MaximumWaitTicks = 600;

    /// <summary>The largest distance of an alternative anchor from the original one.</summary>
    private const int SearchRadiusInTiles = 4;

    /// <summary>Keeps the current site free of own units.</summary>
    private readonly OpeningSiteClearance _clearance = new();

    /// <summary>The anchors given up so far.</summary>
    private readonly HashSet<Point> _rejected = [];

    /// <summary>The anchor currently driven to, or null before the first decision.</summary>
    private Point? _anchor;
    private bool _needsRecovery;

    /// <summary>The route orders given for the current anchor.</summary>
    private int _moveOrders;

    /// <summary>The tick the vehicle first stood on the current anchor, or null while it has not arrived.</summary>
    private int? _arrivalTick;

    /// <summary>Captures the chosen site and bounded retries, retaining clearance cooldowns.</summary>
    public HeadquartersDeploymentState SaveState() => new(_anchor, _needsRecovery, _moveOrders,
        _arrivalTick, _rejected.ToArray(), _clearance.SaveOrders());

    /// <summary>Restores deployment commitments without issuing a new movement order.</summary>
    public void RestoreState(HeadquartersDeploymentState state)
    {
        _anchor = state.Anchor;
        _needsRecovery = state.NeedsRecovery;
        _moveOrders = state.MoveOrders;
        _arrivalTick = state.ArrivalTick;
        _rejected.Clear(); _rejected.UnionWith(state.Rejected);
        _clearance.RestoreOrders(state.Clearance);
    }

    /// <summary>Gets the anchor currently driven to, or null before the first decision.</summary>
    public Point? Anchor => _anchor;

    /// <summary>Gets the own units sent off the site that have not left it yet.</summary>
    public IReadOnlyCollection<Guid> ClearedUnits => _clearance.OrderedUnits;

    /// <summary>Advances the deployment by one decision.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="commands">The command issuer of the current decision.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="inventory">The opening's buildings and vehicles.</param>
    /// <param name="origin">The planned anchor, around which alternatives are searched.</param>
    /// <param name="mayDeploy">
    /// False while the caller holds the deployment back; the site is still cleared, and the vehicle still driven to its
    /// anchor.
    /// </param>
    /// <param name="recoverySelector">Optional neural recovery selection; null retains ordinary shared recovery behavior.</param>
    public void Update(AiWorldView world, AiCommandIssuer commands, CampBuildingSet camp, OpeningInventory inventory,
        Point origin, bool mayDeploy = true, Func<IReadOnlyList<Point>, Point?>? recoverySelector = null)
    {
        if (_needsRecovery && inventory.MobileHeadquarters is { } waiting)
        {
            GiveUpAnchor(world, commands, waiting, origin, recoverySelector);
            return;
        }
        Point anchor = _anchor ??= origin;
        bool blocked = _clearance.Clear(world, commands, BuildingDefinitionCatalog.Get(camp.HeadquartersDefinitionId)
            .Footprint.GetTileBounds(anchor.X, anchor.Y), inventory.MobileHeadquarters?.Id, inventory);
        if (inventory.MobileHeadquarters is not { } headquarters)
        {
            return;
        }

        FixedVector2 target = AiGeometry.GetPosition(anchor);
        if (headquarters.Position != target)
        {
            _arrivalTick = null;
            if (headquarters.BlockedMovementTicks >= MaximumBlockedTicks ||
                headquarters.Destination != target && _moveOrders >= MaximumMoveOrders)
            {
                GiveUpAnchor(world, commands, headquarters, origin, recoverySelector);
            }
            else if (headquarters.Destination != target)
            {
                commands.Move(headquarters.Id, target);
                _moveOrders++;
            }

            return;
        }

        int arrivalTick = _arrivalTick ??= world.CurrentTick;
        AiBuildingPlacementStatus status = world.Spatial.EvaluateDeploymentSite(headquarters.Id, target);
        if (status == AiBuildingPlacementStatus.CanPlace && !blocked && mayDeploy)
        {
            commands.DeployHeadquarters(headquarters.Id);
        }
        else if (!blocked && status == AiBuildingPlacementStatus.CannotPlace ||
                 world.CurrentTick - arrivalTick >= MaximumWaitTicks)
        {
            GiveUpAnchor(world, commands, headquarters, origin, recoverySelector);
        }
    }

    /// <summary>Gives the current anchor up and turns to the nearest free one, or deploys where the vehicle stands.</summary>
    /// <remarks>
    /// When neither is possible, every anchor is tried again from the original one, since obstacles move and
    /// the headquarters must not stay on wheels for good.
    /// </remarks>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="commands">The command issuer of the current decision.</param>
    /// <param name="headquarters">The mobile headquarters.</param>
    /// <param name="origin">The planned anchor.</param>
    private void GiveUpAnchor(AiWorldView world, AiCommandIssuer commands, AiMobileObservation headquarters,
        Point origin, Func<IReadOnlyList<Point>, Point?>? recoverySelector)
    {
        if (_anchor is { } previous) _rejected.Add(previous);
        _moveOrders = 0;
        _arrivalTick = null;
        if (recoverySelector is not null)
        {
            var choices = new List<Point>();
            for (int y = origin.Y - SearchRadiusInTiles; y <= origin.Y + SearchRadiusInTiles; y++)
                for (int x = origin.X - SearchRadiusInTiles; x <= origin.X + SearchRadiusInTiles; x++)
                {
                    var candidate = new Point(x, y);
                    if (!_rejected.Contains(candidate) && world.Spatial.EvaluateDeploymentSite(headquarters.Id,
                        AiGeometry.GetPosition(candidate)) == AiBuildingPlacementStatus.CanPlace) choices.Add(candidate);
                }
            _anchor = recoverySelector(choices);
            _needsRecovery = _anchor is null;
            if (_needsRecovery) _rejected.Clear();
            return;
        }
        _anchor = FindFreeAnchor(world.Spatial, headquarters.Id, origin);
        if (_anchor is not null)
        {
            return;
        }

        if (world.Spatial.EvaluateDeploymentSite(headquarters.Id, headquarters.Position) ==
            AiBuildingPlacementStatus.CanPlace)
        {
            commands.DeployHeadquarters(headquarters.Id);
        }

        _rejected.Clear();
        _anchor = origin;
    }

    /// <summary>Finds the nearest anchor around the original one on which the headquarters may deploy now.</summary>
    /// <param name="spatial">The spatial queries of the decision.</param>
    /// <param name="headquarters">The mobile headquarters.</param>
    /// <param name="origin">The planned anchor.</param>
    /// <returns>The nearest free anchor not given up yet, ties broken by row and column, or null.</returns>
    private Point? FindFreeAnchor(AiSpatialQueries spatial, Guid headquarters, Point origin)
    {
        for (int radius = 1; radius <= SearchRadiusInTiles; radius++)
        {
            Point? best = null;
            int bestDistance = int.MaxValue;
            for (int y = origin.Y - radius; y <= origin.Y + radius; y++)
            {
                for (int x = origin.X - radius; x <= origin.X + radius; x++)
                {
                    var anchor = new Point(x, y);
                    int distance = (x - origin.X) * (x - origin.X) + (y - origin.Y) * (y - origin.Y);
                    if (BuildingSiteChecker.GetChebyshevDistance(anchor, origin) != radius || distance >= bestDistance ||
                        x < 0 || y < 0 || _rejected.Contains(anchor) ||
                        spatial.EvaluateDeploymentSite(headquarters, AiGeometry.GetPosition(anchor)) !=
                        AiBuildingPlacementStatus.CanPlace)
                    {
                        continue;
                    }

                    best = anchor;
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
