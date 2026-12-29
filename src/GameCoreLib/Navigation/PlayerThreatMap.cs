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
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>
/// Provides a deterministic threat value for every map tile from one player's perspective.
/// </summary>
internal sealed class PlayerThreatMap
{
    private readonly int[,] _threatByCell;

    /// <summary>Gets the player whose enemies contribute to this threat map.</summary>
    internal int PlayerId
    {
        get;
    }

    /// <summary>Gets the width of the threat map in tiles.</summary>
    internal int WidthInTiles => _threatByCell.GetLength(0);

    /// <summary>Gets the height of the threat map in tiles.</summary>
    internal int HeightInTiles => _threatByCell.GetLength(1);

    /// <summary>Gets the highest accumulated threat value on the map.</summary>
    internal int MaximumThreat
    {
        get; private set;
    }

    /// <summary>Gets the attack areas this map was accumulated from, in map entity order.</summary>
    internal IReadOnlyList<ThreatSource> Sources
    {
        get;
    }

    /// <summary>
    /// Creates a snapshot of threats in the current map state for one player.
    /// </summary>
    /// <param name="map">The map containing potential enemy attackers.</param>
    /// <param name="playerId">The player identifier from one through eight.</param>
    /// <param name="match">The optional current team relationships.</param>
    /// <param name="visibleEnemyIds">
    /// The optional enemy identifiers known to the observer; all enemies are used when omitted.
    /// </param>
    internal PlayerThreatMap(
        GameMap map,
        int playerId,
        MultiplayerMatchState? match = null,
        IReadOnlySet<Guid>? visibleEnemyIds = null)
        : this(map, playerId, CollectSources(map, playerId, match, visibleEnemyIds))
    {
    }

    /// <summary>
    /// Creates a threat map from already collected attack areas.
    /// </summary>
    /// <param name="map">The map whose size the threat map takes.</param>
    /// <param name="playerId">The player identifier from one through eight.</param>
    /// <param name="sources">The enemy attack areas from <see cref="CollectSources"/>.</param>
    internal PlayerThreatMap(GameMap map, int playerId, IReadOnlyList<ThreatSource> sources)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(sources);
        ValidatePlayerId(playerId);
        PlayerId = playerId;
        Sources = sources;
        _threatByCell = new int[map.WidthInTiles, map.HeightInTiles];
        foreach (ThreatSource source in sources)
        {
            AddThreatArea(source.Footprint, source.RangeInTiles);
        }
    }

    /// <summary>
    /// Collects the attack areas of all enemies that currently threaten one player.
    /// </summary>
    /// <remarks>
    /// The areas are all a threat map depends on, so two maps built from equal areas are equal.
    /// </remarks>
    /// <param name="map">The map containing potential enemy attackers.</param>
    /// <param name="playerId">The player identifier from one through eight.</param>
    /// <param name="match">The optional current team relationships.</param>
    /// <param name="visibleEnemyIds">
    /// The optional enemy identifiers known to the observer; all enemies are used when omitted.
    /// </param>
    /// <returns>The attack areas in map entity order.</returns>
    internal static List<ThreatSource> CollectSources(
        GameMap map,
        int playerId,
        MultiplayerMatchState? match = null,
        IReadOnlySet<Guid>? visibleEnemyIds = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        ValidatePlayerId(playerId);
        var sources = new List<ThreatSource>();
        foreach (GameEntity entity in map.Entities)
        {
            if ((visibleEnemyIds is not null && !visibleEnemyIds.Contains(entity.Id)) ||
                (match?.AreAllied(entity.OwnerId, playerId) ?? entity.OwnerId == playerId) ||
                !TryGetThreatSource(entity, out Rectangle footprint, out int rangeInTiles))
            {
                continue;
            }

            sources.Add(new ThreatSource(footprint, rangeInTiles));
        }

        return sources;
    }

    /// <summary>
    /// Gets the accumulated threat at one map cell.
    /// </summary>
    /// <param name="cell">The map cell to inspect.</param>
    /// <returns>The number of operational enemy attackers whose range covers the cell.</returns>
    internal int GetThreat(Point cell)
    {
        if ((uint)cell.X >= (uint)WidthInTiles || (uint)cell.Y >= (uint)HeightInTiles)
        {
            throw new ArgumentOutOfRangeException(nameof(cell));
        }

        return _threatByCell[cell.X, cell.Y];
    }

    /// <summary>
    /// Rejects a player identifier outside the supported range.
    /// </summary>
    /// <param name="playerId">The player identifier to check.</param>
    private static void ValidatePlayerId(int playerId)
    {
        if ((uint)(playerId - 1) >= GameRules.MaximumPlayerCount)
        {
            throw new ArgumentOutOfRangeException(nameof(playerId));
        }
    }

    /// <summary>
    /// Resolves the occupied tile rectangle and range of one active attacker.
    /// </summary>
    /// <param name="entity">The potential enemy attacker.</param>
    /// <param name="footprint">Receives its occupied tile rectangle.</param>
    /// <param name="rangeInTiles">Receives its weapon range in tiles.</param>
    /// <returns>Whether the entity currently contributes a threat area.</returns>
    private static bool TryGetThreatSource(
        GameEntity entity,
        out Rectangle footprint,
        out int rangeInTiles)
    {
        footprint = Rectangle.Empty;
        rangeInTiles = 0;
        switch (entity)
        {
            case MobileEntity unit when
                !unit.IsDestroyed &&
                UnitDefinitionCatalog.TryGet(unit.DefinitionId, out UnitDefinition? unitDefinition):
                rangeInTiles = CombatRange.GetRangeInTiles(unit);
                footprint = UnitNavigationGrid.GetFootprintBounds(
                    UnitNavigationGrid.GetCell(unit.Position),
                    unitDefinition.NavigationSizeInTiles);
                break;

            case StructureEntity structure when
                !structure.IsDestroyed &&
                structure.State == StructureState.Operational &&
                BuildingDefinitionCatalog.TryGet(
                    structure.DefinitionId,
                    out BuildingDefinition? buildingDefinition):
                rangeInTiles = CombatRange.GetRangeInTiles(structure);
                Point anchor = UnitNavigationGrid.GetContainingCell(structure.Position);
                footprint = buildingDefinition.Footprint.GetTileBounds(anchor.X, anchor.Y);
                break;
        }

        return rangeInTiles > 0;
    }

    /// <summary>
    /// Adds one attacker's contribution to cells within Euclidean range of its footprint.
    /// </summary>
    /// <param name="footprint">The complete tile rectangle occupied by the attacker.</param>
    /// <param name="rangeInTiles">The positive range beyond that footprint.</param>
    private void AddThreatArea(Rectangle footprint, int rangeInTiles)
    {
        int left = Math.Max(0, footprint.Left - rangeInTiles);
        int top = Math.Max(0, footprint.Top - rangeInTiles);
        int right = Math.Min(WidthInTiles - 1, footprint.Right - 1 + rangeInTiles);
        int bottom = Math.Min(HeightInTiles - 1, footprint.Bottom - 1 + rangeInTiles);
        int squaredRange = checked(rangeInTiles * rangeInTiles);

        for (int row = top; row <= bottom; row++)
        {
            for (int column = left; column <= right; column++)
            {
                int horizontalDistance = GetDistanceToInterval(
                    column,
                    footprint.Left,
                    footprint.Right - 1);
                int verticalDistance = GetDistanceToInterval(
                    row,
                    footprint.Top,
                    footprint.Bottom - 1);
                int squaredDistance = checked(
                    horizontalDistance * horizontalDistance +
                    verticalDistance * verticalDistance);
                if (squaredDistance <= squaredRange)
                {
                    _threatByCell[column, row] = checked(_threatByCell[column, row] + 1);
                    MaximumThreat = Math.Max(MaximumThreat, _threatByCell[column, row]);
                }
            }
        }
    }

    /// <summary>
    /// Gets the distance of one coordinate from an inclusive interval.
    /// </summary>
    /// <param name="value">The coordinate to measure.</param>
    /// <param name="minimum">The inclusive interval minimum.</param>
    /// <param name="maximum">The inclusive interval maximum.</param>
    /// <returns>Zero inside the interval; otherwise the distance to its nearest endpoint.</returns>
    private static int GetDistanceToInterval(int value, int minimum, int maximum)
    {
        if (value < minimum)
        {
            return minimum - value;
        }

        return value > maximum ? value - maximum : 0;
    }
}

/// <summary>
/// Describes the attack area of one enemy that contributes to a threat map.
/// </summary>
/// <param name="Footprint">The tile rectangle the attacker occupies.</param>
/// <param name="RangeInTiles">The attack range around the footprint in tiles.</param>
internal readonly record struct ThreatSource(Rectangle Footprint, int RangeInTiles);
