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

using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Navigation;

namespace GameCoreLib.Combat;

/// <summary>
/// Connects energy fences to their neighbours and runs the arcs standing between them.
/// </summary>
/// <remarks>
/// The three energy fences are the only structures that damage without firing. Two pylons of
/// one player reach each other over a straight run of free tiles and hold an arc across the gap;
/// anything caught in it is damaged in a fixed rhythm. An own or allied unit walking through
/// switches the arc off, a hostile one does not.
/// </remarks>
internal sealed class FenceArcSystem
{
    /// <summary>The largest distance between two connected pylons, in tiles.</summary>
    internal const int MaximumSpanInTiles = 7;

    /// <summary>The terrain mask of every ground movement class taken together.</summary>
    private const int GroundMovementMask = 7;

    /// <summary>The four directions a pylon looks in, in scan order.</summary>
    private static readonly Point[] ScanDirections =
    [
        new(1, 0),
        new(0, 1),
        new(-1, 0),
        new(0, -1),
    ];

    private readonly GameMap _map;
    private readonly DamageResolver _damage;
    private readonly BuildingPlacementRules _placementRules;

    /// <summary>
    /// Creates an arc system for one map state.
    /// </summary>
    /// <param name="map">The map being simulated.</param>
    /// <param name="damage">The resolver applying the arc damage.</param>
    internal FenceArcSystem(GameMap map, DamageResolver damage)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(damage);
        _map = map;
        _damage = damage;
        _placementRules = new BuildingPlacementRules(map);
    }

    /// <summary>
    /// Rebuilds every connection and advances every standing arc by one tick.
    /// </summary>
    /// <param name="index">The spatial index of the current combat tick.</param>
    internal void AdvanceTick(CombatTickIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);

        Fence[] barriers = _map.Entities
            .OfType<Fence>()
            .Where(IsEnergyFence)
            .OrderBy(pylon => pylon.Id)
            .ToArray();
        if (barriers.Length == 0)
        {
            return;
        }

        // A pylon that is being recycled or is falling apart holds nothing any more.
        foreach (Fence retired in barriers.Where(pylon => !IsOperationalPylon(pylon)))
        {
            retired.ArcToRight = null;
            retired.ArcDown = null;
            retired.SetActive(false);
        }

        List<ArcConnection> connections = Connect(
            barriers.Where(IsOperationalPylon).ToArray(),
            index);
        foreach (ArcConnection connection in connections)
        {
            AdvanceArc(connection, index);
        }
    }

    /// <summary>
    /// Rebuilds the connections of every pylon and returns the arcs that stand afterwards.
    /// </summary>
    /// <param name="pylons">The operational energy fences, ordered by identifier.</param>
    /// <param name="index">The spatial index of the current combat tick.</param>
    /// <returns>The standing arcs with the tiles they bridge.</returns>
    /// <remarks>
    /// Both directions of a pair are searched from the left and upper pylon only. The reverse
    /// directions still have to be walked, because a pylon that is somebody else's partner is
    /// connected as well and has to show its active image.
    /// </remarks>
    private List<ArcConnection> Connect(IReadOnlyList<Fence> pylons, CombatTickIndex index)
    {
        HashSet<Point> blockedTiles = GetStructureTiles();
        HashSet<Point> bridgedTiles = [];
        HashSet<Guid> connectedPylons = [];
        List<ArcConnection> connections = [];

        foreach (Fence pylon in pylons)
        {
            foreach (Point direction in ScanDirections)
            {
                if (!TryFindPartner(
                        pylon,
                        direction,
                        index,
                        blockedTiles,
                        bridgedTiles,
                        out Fence? partner,
                        out Point[] gap))
                {
                    ClearArc(pylon, direction);
                    continue;
                }

                connectedPylons.Add(pylon.Id);
                connectedPylons.Add(partner!.Id);
                if (gap.Length == 0 || !OwnsArcTowards(direction))
                {
                    // Neighbouring pylons are connected without an arc, and the arc of a pair is
                    // held by its left or upper pylon alone.
                    ClearArc(pylon, direction);
                    continue;
                }

                bridgedTiles.UnionWith(gap);
                FenceArc arc = KeepOrCreateArc(pylon, direction, partner.Id);
                connections.Add(new ArcConnection(pylon, partner, arc, gap));
            }
        }

        foreach (Fence pylon in pylons)
        {
            pylon.SetActive(connectedPylons.Contains(pylon.Id));
        }

        return connections;
    }

    /// <summary>
    /// Searches one direction for the pylon this one connects to.
    /// </summary>
    /// <param name="pylon">The searching pylon.</param>
    /// <param name="direction">The unit step of the searched direction.</param>
    /// <param name="index">The spatial index of the current combat tick.</param>
    /// <param name="blockedTiles">The tiles covered by a structure.</param>
    /// <param name="bridgedTiles">The tiles already bridged by another arc.</param>
    /// <param name="partner">Receives the pylon at the other end.</param>
    /// <param name="gap">Receives the free tiles between both pylons.</param>
    /// <returns>Whether a partner was found within the maximum span.</returns>
    private bool TryFindPartner(
        Fence pylon,
        Point direction,
        CombatTickIndex index,
        IReadOnlySet<Point> blockedTiles,
        IReadOnlySet<Point> bridgedTiles,
        out Fence? partner,
        out Point[] gap)
    {
        Point origin = CombatGeometry.ToTile(pylon.Position);
        List<Point> freeTiles = [];
        for (int distance = 1; distance <= MaximumSpanInTiles; distance++)
        {
            var tile = new Point(
                origin.X + (direction.X * distance),
                origin.Y + (direction.Y * distance));
            if (!IsInsideMap(tile))
            {
                break;
            }

            if (index.TryGetFence(tile, out Fence? candidate) &&
                candidate is not null &&
                candidate.OwnerId == pylon.OwnerId &&
                IsOperationalPylon(candidate))
            {
                partner = candidate;
                gap = [.. freeTiles];
                return true;
            }

            if (blockedTiles.Contains(tile) ||
                bridgedTiles.Contains(tile) ||
                !TerrainMovementCatalog.IsPassable(GroundMovementMask, _map.Tiles[tile.X, tile.Y].Terrain))
            {
                break;
            }

            freeTiles.Add(tile);
        }

        partner = null;
        gap = [];
        return false;
    }

    /// <summary>
    /// Damages everything between two pylons whenever the arc is on and due.
    /// </summary>
    /// <param name="connection">The standing arc with the tiles it bridges.</param>
    /// <param name="index">The spatial index of the current combat tick.</param>
    private void AdvanceArc(ArcConnection connection, CombatTickIndex index)
    {
        var targets = new List<DamageableEntity>();
        bool alliedUnitPresent = false;
        foreach (Point tile in connection.Tiles)
        {
            foreach (DamageableEntity entity in index.GetDamageable(tile))
            {
                if (entity.IsDestroyed ||
                    entity is StructureEntity ||
                    entity is Aircraft { IsAirborne: true })
                {
                    continue;
                }

                if (entity.OwnerId == connection.Pylon.OwnerId ||
                    _damage.AreAllied(connection.Pylon.OwnerId, entity.OwnerId))
                {
                    alliedUnitPresent = true;
                }

                targets.Add(entity);
            }
        }

        if (!connection.Arc.AdvanceTick(alliedUnitPresent) || targets.Count == 0)
        {
            return;
        }

        CombatDefinition definition = CombatDefinitionCatalog.Get(connection.Pylon.DefinitionId);
        if (definition.WeaponIds.Count == 0)
        {
            return;
        }

        WeaponDefinition weapon = WeaponCatalog.Get(definition.WeaponIds[0]);
        var source = new DamageSource(
            connection.Pylon.OwnerId,
            connection.Pylon,
            DamageCause.Weapon,
            weapon.Flags);
        foreach (DamageableEntity target in targets)
        {
            if (AttackEvaluator.IsAttackable(target, out CombatDefinition targetDefinition))
            {
                _damage.Apply(
                    target,
                    _map.CombatBalance.GetBaseDamage(weapon.WeaponId, targetDefinition.TargetClass),
                    source);
            }
        }
    }

    /// <summary>
    /// Collects every tile covered by a standing structure.
    /// </summary>
    /// <returns>The blocked tiles of the whole map.</returns>
    private HashSet<Point> GetStructureTiles()
    {
        HashSet<Point> tiles = [];
        foreach (StructureEntity structure in _map.Entities.OfType<StructureEntity>())
        {
            if (structure.IsDestroyed ||
                !BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? definition) ||
                !_placementRules.TryGetFootprintBounds(definition, structure.Position, out Rectangle bounds))
            {
                continue;
            }

            for (int row = bounds.Top; row < bounds.Bottom; row++)
            {
                for (int column = bounds.Left; column < bounds.Right; column++)
                {
                    tiles.Add(new Point(column, row));
                }
            }
        }

        return tiles;
    }

    /// <summary>
    /// Keeps the existing arc of one direction when it still names the same partner.
    /// </summary>
    /// <param name="pylon">The pylon holding the arc.</param>
    /// <param name="direction">The unit step towards the partner.</param>
    /// <param name="partnerId">The identifier of the pylon at the other end.</param>
    /// <returns>The kept or newly created arc.</returns>
    private static FenceArc KeepOrCreateArc(Fence pylon, Point direction, Guid partnerId)
    {
        FenceArc? existing = GetArc(pylon, direction);
        if (existing is not null && existing.PartnerId == partnerId)
        {
            return existing;
        }

        var arc = new FenceArc(partnerId);
        SetArc(pylon, direction, arc);
        return arc;
    }

    /// <summary>Removes the arc of one direction.</summary>
    /// <param name="pylon">The pylon holding the arc.</param>
    /// <param name="direction">The unit step of the direction.</param>
    private static void ClearArc(Fence pylon, Point direction)
    {
        if (OwnsArcTowards(direction))
        {
            SetArc(pylon, direction, null);
        }
    }

    /// <summary>Gets the arc slot of one direction.</summary>
    /// <param name="pylon">The pylon holding the arc.</param>
    /// <param name="direction">The unit step of the direction.</param>
    /// <returns>The arc of that direction, when one stands.</returns>
    private static FenceArc? GetArc(Fence pylon, Point direction) =>
        direction.X > 0 ? pylon.ArcToRight : pylon.ArcDown;

    /// <summary>Assigns the arc slot of one direction.</summary>
    /// <param name="pylon">The pylon holding the arc.</param>
    /// <param name="direction">The unit step of the direction.</param>
    /// <param name="arc">The arc, or <see langword="null"/> to remove it.</param>
    private static void SetArc(Fence pylon, Point direction, FenceArc? arc)
    {
        if (direction.X > 0)
        {
            pylon.ArcToRight = arc;
        }
        else
        {
            pylon.ArcDown = arc;
        }
    }

    /// <summary>Gets whether the searching pylon is the one holding the arc of a pair.</summary>
    /// <param name="direction">The unit step towards the partner.</param>
    /// <returns>Whether the direction points right or down.</returns>
    private static bool OwnsArcTowards(Point direction) => direction.X > 0 || direction.Y > 0;

    /// <summary>Gets whether a fence is a completed energy fence.</summary>
    /// <param name="fence">The fence to classify.</param>
    /// <returns>Whether it can hold arcs.</returns>
    private static bool IsOperationalPylon(Fence fence) =>
        !fence.IsDestroyed &&
        fence.State == StructureState.Operational &&
        IsEnergyFence(fence);

    /// <summary>Gets whether a fence is an energy fence at all.</summary>
    /// <param name="fence">The fence to classify.</param>
    /// <returns>Whether it belongs to the barrier family.</returns>
    private static bool IsEnergyFence(Fence fence) =>
        BuildingDefinitionCatalog.TryGet(fence.DefinitionId, out BuildingDefinition? definition) &&
        definition.Family == BuildingFamily.Barrier;

    /// <summary>Gets whether a tile lies inside the map.</summary>
    /// <param name="tile">The tile to test.</param>
    /// <returns>Whether the tile exists.</returns>
    private bool IsInsideMap(Point tile) =>
        (uint)tile.X < (uint)_map.WidthInTiles && (uint)tile.Y < (uint)_map.HeightInTiles;

    /// <summary>
    /// Describes one standing arc together with the tiles it bridges.
    /// </summary>
    /// <param name="Pylon">The pylon holding the arc.</param>
    /// <param name="Partner">The pylon at the other end.</param>
    /// <param name="Arc">The arc state.</param>
    /// <param name="Tiles">The free tiles between both pylons.</param>
    private readonly record struct ArcConnection(
        Fence Pylon,
        Fence Partner,
        FenceArc Arc,
        Point[] Tiles);
}
