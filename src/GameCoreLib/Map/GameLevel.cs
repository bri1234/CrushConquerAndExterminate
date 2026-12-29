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

namespace GameCoreLib.Map;

using GameCoreLib.Production;

/// <summary>
/// Combines a game map with the gameplay data belonging to one level.
/// </summary>
public sealed class GameLevel
{
    private readonly List<StartPosition> _startPositions = [];
    private readonly List<GamePlayer> _players = [];
    private readonly IReadOnlyList<StartPosition> _readOnlyStartPositions;
    private readonly IReadOnlyList<GamePlayer> _readOnlyPlayers;

    /// <summary>
    /// Gets the terrain and visual tile data of the level.
    /// </summary>
    public GameMap Map
    {
        get;
    }

    /// <summary>
    /// Gets the player start positions in the level.
    /// </summary>
    public IReadOnlyList<StartPosition> StartPositions => _readOnlyStartPositions;

    /// <summary>
    /// Gets the players referenced by the entities in this level.
    /// </summary>
    public IReadOnlyList<GamePlayer> Players => _readOnlyPlayers;

    /// <summary>
    /// Gets the optional live production simulation attached to this level.
    /// </summary>
    public ProductionSystem? Production
    {
        get; private set;
    }

    /// <summary>
    /// Adds a player with a unique identifier.
    /// </summary>
    /// <param name="player">The player to add.</param>
    public void AddPlayer(GamePlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (_players.Any(existing => existing.Id == player.Id))
        {
            throw new InvalidOperationException($"Player identifier {player.Id} is already in use.");
        }

        _players.Add(player);
    }

    /// <summary>
    /// Adds one player start position.
    /// </summary>
    /// <param name="startPosition">The start position to add.</param>
    public void AddStartPosition(StartPosition startPosition) =>
        _startPositions.Add(startPosition);

    /// <summary>
    /// Creates and attaches production simulation using the playable level players.
    /// </summary>
    /// <returns>The attached production system.</returns>
    public ProductionSystem EnableProduction()
    {
        if (Production is not null)
        {
            return Production;
        }

        PlayerProductionState[] states = _players
            .Select(player => player.ProductionState)
            .OfType<PlayerProductionState>()
            .ToArray();
        if (states.Length == 0)
        {
            throw new InvalidOperationException("A level requires a playable player before production can be enabled.");
        }

        Production = new ProductionSystem(Map, states);
        return Production;
    }

    /// <summary>
    /// Creates a level for the specified game map.
    /// </summary>
    /// <param name="map">The terrain and visual tile data of the level.</param>
    public GameLevel(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        Map = map;
        _readOnlyStartPositions = _startPositions.AsReadOnly();
        _readOnlyPlayers = _players.AsReadOnly();
    }
}
