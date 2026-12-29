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
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;

namespace GameCoreLib.Navigation;

/// <summary>
/// Reuses the static navigation data of one gameplay map for as long as its structures stay unchanged.
/// </summary>
/// <remarks>
/// <para>
/// The simulation creates several navigation maps in every tick, and each one used to collect the
/// structure obstacles again. This cache compares the structures and tech bunkers of the map with
/// those of the last snapshot instead - their order, definitions, positions, and owners are all
/// the obstacle map depends on - and creates a new snapshot only when one of them differs. The
/// result is therefore always the same as collecting the obstacles anew.
/// </para>
/// <para>
/// The threat map of every player is reused the same way: it is rebuilt only when the attack
/// areas of the player's enemies differ from those it was built from.
/// </para>
/// <para>
/// Terrain is not compared. A map uses this cache only after it has become a gameplay map, whose
/// terrain no longer changes; replacing the terrain discards the cache.
/// </para>
/// <para>
/// Every cached value is immutable and replaced as a whole, so readers need no lock. Two threads
/// that miss at the same time both build the same value, and either one may stay.
/// </para>
/// </remarks>
internal sealed class NavigationSnapshotCache
{
    private readonly PlayerThreatMap?[] _threatMaps = new PlayerThreatMap?[GameRules.MaximumPlayerCount + 1];
    private CachedObstacles? _obstacles;

    /// <summary>
    /// Gets the snapshot matching the current structures of the map.
    /// </summary>
    /// <param name="map">The map owning this cache.</param>
    /// <returns>The current snapshot, reused when no structure changed.</returns>
    internal NavigationObstacleSnapshot GetSnapshot(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        CachedObstacles? cached = Volatile.Read(ref _obstacles);
        if (cached is not null && HasSameSources(map, cached.Sources))
        {
            return cached.Snapshot;
        }

        cached = new CachedObstacles(CollectSources(map), NavigationObstacleSnapshot.Create(map));
        Volatile.Write(ref _obstacles, cached);
        return cached.Snapshot;
    }

    /// <summary>
    /// Gets the threat map of one player matching the current enemy attack areas.
    /// </summary>
    /// <param name="map">The map owning this cache.</param>
    /// <param name="playerId">The player whose enemies contribute threats.</param>
    /// <param name="match">The optional current team relationships.</param>
    /// <returns>The current threat map, reused when no attack area changed.</returns>
    internal PlayerThreatMap GetThreatMap(GameMap map, int playerId, MultiplayerMatchState? match)
    {
        List<ThreatSource> sources = PlayerThreatMap.CollectSources(map, playerId, match);
        PlayerThreatMap? threatMap = Volatile.Read(ref _threatMaps[playerId]);
        if (threatMap is not null && threatMap.Sources.SequenceEqual(sources))
        {
            return threatMap;
        }

        threatMap = new PlayerThreatMap(map, playerId, sources);
        Volatile.Write(ref _threatMaps[playerId], threatMap);
        return threatMap;
    }

    /// <summary>
    /// Gets whether the map still contains exactly the recorded obstacle sources.
    /// </summary>
    /// <param name="map">The map to compare.</param>
    /// <param name="sources">The sources recorded with the cached snapshot.</param>
    /// <returns>Whether every source matches in order.</returns>
    private static bool HasSameSources(GameMap map, ObstacleSource[] sources)
    {
        int index = 0;
        foreach (GameEntity entity in map.Entities)
        {
            if (!ObstacleSource.TryCreate(entity, out ObstacleSource source))
            {
                continue;
            }

            if (index >= sources.Length || sources[index] != source)
            {
                return false;
            }

            index++;
        }

        return index == sources.Length;
    }

    /// <summary>
    /// Records the current obstacle sources of the map.
    /// </summary>
    /// <param name="map">The map to record.</param>
    /// <returns>The sources in map entity order.</returns>
    private static ObstacleSource[] CollectSources(GameMap map)
    {
        var sources = new List<ObstacleSource>();
        foreach (GameEntity entity in map.Entities)
        {
            if (ObstacleSource.TryCreate(entity, out ObstacleSource source))
            {
                sources.Add(source);
            }
        }

        return [.. sources];
    }

    /// <summary>
    /// Pairs a snapshot with the obstacle sources it was created from.
    /// </summary>
    /// <param name="Sources">The structures and tech bunkers in map entity order.</param>
    /// <param name="Snapshot">The snapshot created from them.</param>
    private sealed record CachedObstacles(ObstacleSource[] Sources, NavigationObstacleSnapshot Snapshot);

    /// <summary>
    /// Contains everything of one structure or tech bunker that the obstacle map depends on.
    /// </summary>
    /// <param name="DefinitionId">The structure definition, or -1 for a tech bunker.</param>
    /// <param name="Position">The world position.</param>
    /// <param name="OwnerId">The owning player.</param>
    private readonly record struct ObstacleSource(int DefinitionId, FixedVector2 Position, int OwnerId)
    {
        /// <summary>
        /// Describes one entity when it can block navigation.
        /// </summary>
        /// <param name="entity">The entity to describe.</param>
        /// <param name="source">Receives the description.</param>
        /// <returns>Whether the entity is a structure or tech bunker.</returns>
        internal static bool TryCreate(GameEntity entity, out ObstacleSource source)
        {
            switch (entity)
            {
                case StructureEntity structure:
                    source = new ObstacleSource(structure.DefinitionId, structure.Position, structure.OwnerId);
                    return true;
                case TechBunker bunker:
                    source = new ObstacleSource(-1, bunker.Position, bunker.OwnerId);
                    return true;
                default:
                    source = default;
                    return false;
            }
        }
    }
}
