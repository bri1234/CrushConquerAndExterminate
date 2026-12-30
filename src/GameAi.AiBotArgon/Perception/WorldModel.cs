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

using GameCoreLib.Actions;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Perception;

/// <summary>
/// Retains what this player has observed across ticks and reports what changed since the last one.
/// </summary>
/// <remarks>
/// Argon sees the whole map in every fog-of-war mode: a player with full vision knows every enemy unit and structure
/// at its current position in every update, so its plans never rest on an outdated or missing sighting. This is
/// deliberate and goes beyond what a human player sees. The game still accepts attack orders on visible targets only,
/// so the world view's visible lists stay as they are and only this model knows more.
/// <para>
/// Without full vision the model retains what a single observation cannot say: a base scouted ten seconds ago is still
/// there, and a unit type seen once is still evidence of what the opponent invested in. Remembered structures are
/// dropped when their destruction was witnessed or when their tile is visible and they are not, rather than after an
/// arbitrary timeout. Remembered units move, so they are kept by the rules of <see cref="EnemyUnitMemory"/>.
/// </para>
/// <para>
/// From these memories the model derives what later decisions build on: the status of every enemy
/// start position, an estimate of the enemy's strength and, once the terrain regions are known, when
/// each part of the map was last seen.
/// </para>
/// </remarks>
public sealed class WorldModel
{
    private readonly Dictionary<Guid, RememberedStructure> _enemyStructures = [];
    private readonly Dictionary<int, EnemyUnitSighting> _enemyUnitTypes = [];
    private readonly List<WorldEvent> _events = [];
    private readonly EnemyUnitMemory _enemyUnits = new();
    private readonly EnemyStartTracker _enemyStarts;
    private readonly bool _hasFullVision;

    /// <summary>The strength estimate of the current observation, computed when first requested.</summary>
    private EnemyStrengthEstimate? _enemyStrength;

    /// <summary>Creates an empty model.</summary>
    /// <param name="startPositions">
    /// The start position of every participant by player identifier, as the lobby shows them, or null when
    /// they are unknown.
    /// </param>
    /// <param name="hasFullVision">Whether the player sees the whole map regardless of the fog of war.</param>
    public WorldModel(IReadOnlyDictionary<int, StartPosition>? startPositions = null, bool hasFullVision = true)
    {
        _hasFullVision = hasFullVision;
        _enemyStarts = new EnemyStartTracker(startPositions ?? new Dictionary<int, StartPosition>());
    }

    /// <summary>Gets the observation of the most recent update, or null before the first one.</summary>
    public WorldObservation? Current
    {
        get; private set;
    }

    /// <summary>Gets the observation preceding <see cref="Current"/>, or null before the second update.</summary>
    public WorldObservation? Previous
    {
        get; private set;
    }

    /// <summary>Gets the changes detected by the most recent update; the next update replaces them.</summary>
    public IReadOnlyList<WorldEvent> Events => _events;

    /// <summary>Gets every enemy structure still believed to exist, in an unspecified but reproducible order.</summary>
    /// <remarks>Callers that need a canonical order must sort; the enumeration order is stable per run only.</remarks>
    public IReadOnlyCollection<RememberedStructure> EnemyStructures => _enemyStructures.Values;

    /// <summary>Gets every enemy unit still believed to exist, in an unspecified but reproducible order.</summary>
    /// <remarks>Callers that need a canonical order must sort; the enumeration order is stable per run only.</remarks>
    public IReadOnlyCollection<RememberedUnit> EnemyUnits => _enemyUnits.Units;

    /// <summary>Gets the start position of every current enemy with its status, ordered by player identifier.</summary>
    public IReadOnlyList<EnemyStartPosition> EnemyStarts => _enemyStarts.Starts;

    /// <summary>Gets the terrain regions of the map, or null until the commander provides them.</summary>
    public RegionMap? Regions
    {
        get; private set;
    }

    /// <summary>Gets when each part of every region was last seen, or null until the regions are known.</summary>
    public ExplorationMap? Exploration
    {
        get; private set;
    }

    /// <summary>Gets the estimated strength of the remembered enemy units and structures.</summary>
    /// <remarks>It is computed from the current memory when first requested after an update.</remarks>
    public EnemyStrengthEstimate EnemyStrength =>
        _enemyStrength ??= EnemyStrengthEstimate.Create(EnemyUnits, EnemyStructures, Regions);

    /// <summary>Gets every enemy unit type observed so far, in an unspecified but reproducible order.</summary>
    /// <remarks>Unit types are never forgotten, because past investment stays evidence.</remarks>
    public IReadOnlyCollection<EnemyUnitSighting> EnemyUnitTypes => _enemyUnitTypes.Values;

    /// <summary>Gets the tick of the first enemy sighting of the match, or null while none has happened.</summary>
    public int? FirstContactTick
    {
        get; private set;
    }

    /// <summary>Checks whether nothing is left to scout, because the player sees the whole map.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <returns>True with full vision or in a match without fog of war.</returns>
    public bool SeesEverything(AiWorldView world) =>
        _hasFullVision || world.FogOfWarMode == MultiplayerFogOfWarMode.Off;

    /// <summary>Captures the current observation, updates the retained knowledge, and collects the changes.</summary>
    /// <param name="world">The world view of the current decision, which is not retained.</param>
    public void Update(AiWorldView world)
    {
        ArgumentNullException.ThrowIfNull(world);
        _events.Clear();
        Previous = Current;
        AiMapSnapshot? fullView = _hasFullVision ? world.CreateMapSnapshot(ignoreFogOfWar: true) : null;
        AiMapView map = fullView?.MapView ?? world.MapView;
        WorldObservation current = new(world, fullView);
        Current = current;

        ObserveFirstContact(current);
        RememberEnemyStructures(current);
        RememberEnemyUnitTypes(current);
        ForgetResolvedStructures(current, map);
        ForgetFormerEnemies(world, current.Tick);
        _enemyUnits.Update(current, map, forgetsUnlisted: _hasFullVision);
        _enemyStarts.Update(world, map, EnemyStructures, EnemyUnits);
        Exploration?.Update(map, current.Tick);
        _enemyStrength = null;
        ReportOwnChanges(Previous, current);
    }

    /// <summary>Starts to track the terrain regions, and records what the current observation shows of them.</summary>
    /// <remarks>
    /// The regions come from the opening's terrain analysis, which runs after the first update, so this is
    /// a separate step of the preparation rather than part of the constructor.
    /// </remarks>
    /// <param name="regions">The terrain regions of the map.</param>
    /// <param name="world">The world view of the preparation, which is not retained.</param>
    public void UseRegions(RegionMap regions, AiWorldView world)
    {
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(world);
        Regions = regions;
        Exploration = new ExplorationMap(regions);
        Exploration.Update(_hasFullVision ? world.CreateMapSnapshot(ignoreFogOfWar: true).MapView : world.MapView,
            world.CurrentTick);
        _enemyStrength = null;
    }

    /// <summary>Describes the derived knowledge of the model for diagnostics.</summary>
    /// <remarks>Only reads the model; the strength estimate it computes would be computed on request anyway.</remarks>
    /// <param name="entries">The list receiving the facts.</param>
    internal void DescribeState(ICollection<AiStateEntry> entries)
    {
        const string source = nameof(WorldModel);
        foreach (EnemyStartPosition start in EnemyStarts)
        {
            entries.Add(new AiStateEntry(source, "EnemyStart", new Dictionary<string, object?>
            {
                ["playerId"] = start.PlayerId,
                ["tile"] = start.Tile,
                ["status"] = start.Status.ToString(),
                ["lastSeenTick"] = start.LastSeenTick,
            }));
        }

        EnemyStrengthEstimate strength = EnemyStrength;
        entries.Add(new AiStateEntry(source, "EnemyStrength", new Dictionary<string, object?>
        {
            ["units"] = EnemyUnits.Count,
            ["stalePositions"] = EnemyUnits.Count(unit => unit.IsPositionStale),
            ["structures"] = EnemyStructures.Count,
            ["groundUnitsAgainstGround"] = strength.GroundUnits.AgainstGround,
            ["groundUnitsAgainstAir"] = strength.GroundUnits.AgainstAir,
            ["aircraftAgainstGround"] = strength.Aircraft.AgainstGround,
            ["aircraftAgainstAir"] = strength.Aircraft.AgainstAir,
            ["structuresAgainstGround"] = strength.Structures.AgainstGround,
            ["structuresAgainstAir"] = strength.Structures.AgainstAir,
        }));

        if (Exploration is { } exploration)
        {
            int[] regionIds = Enumerable.Range(1, exploration.RegionCount).ToArray();
            entries.Add(new AiStateEntry(source, "Exploration", new Dictionary<string, object?>
            {
                ["regions"] = exploration.RegionCount,
                ["regionsNeverSeen"] = regionIds.Count(id => Enumerable.Range(0, exploration.GetSamples(id).Count)
                    .All(sample => exploration.GetLastSeenTick(id, sample) is null)),
                ["regionsFullySeen"] = regionIds.Count(id => exploration.GetLastSeenTick(id) is not null),
            }));
        }
    }

    /// <summary>Records the first sighting of the match once, preferring a structure as the stable landmark.</summary>
    /// <param name="current">The observation of this tick.</param>
    private void ObserveFirstContact(WorldObservation current)
    {
        if (FirstContactTick is not null)
        {
            return;
        }

        IAiObservation? contact = current.KnownEnemyStructures.Count > 0
            ? current.KnownEnemyStructures[0]
            : current.KnownEnemyUnits.Count > 0 ? current.KnownEnemyUnits[0] : null;
        if (contact is null)
        {
            return;
        }

        FirstContactTick = current.Tick;
        int definitionId = contact is AiStructureObservation structure
            ? structure.DefinitionId
            : ((AiMobileObservation)contact).DefinitionId;
        _events.Add(new WorldEvent(WorldEventKind.EnemyContact, current.Tick, contact.Id, definitionId));
    }

    /// <summary>Adds newly seen enemy structures and refreshes what can change about known ones.</summary>
    /// <param name="current">The observation of this tick.</param>
    private void RememberEnemyStructures(WorldObservation current)
    {
        foreach (AiStructureObservation structure in current.KnownEnemyStructures)
        {
            if (_enemyStructures.TryGetValue(structure.Id, out RememberedStructure? known))
            {
                _enemyStructures[structure.Id] = known with
                {
                    UpgradeLevel = structure.UpgradeLevel,
                    HitPoints = structure.HitPoints,
                    State = structure.State,
                    LastSeenTick = current.Tick,
                };
                continue;
            }

            _enemyStructures.Add(structure.Id, new RememberedStructure(
                structure.Id,
                structure.OwnerId,
                structure.DefinitionId,
                structure.Position,
                structure.UpgradeLevel,
                structure.HitPoints,
                structure.State,
                current.Tick,
                current.Tick));
            _events.Add(new WorldEvent(
                WorldEventKind.EnemyStructureDiscovered, current.Tick, structure.Id, structure.DefinitionId));
        }
    }

    /// <summary>Records which enemy unit types exist and the largest number seen at one time.</summary>
    /// <param name="current">The observation of this tick.</param>
    private void RememberEnemyUnitTypes(WorldObservation current)
    {
        var sightings = new Dictionary<int, (AiMobileObservation First, int Count)>();
        var definitionOrder = new List<int>();
        foreach (AiMobileObservation unit in current.KnownEnemyUnits)
        {
            if (sightings.TryGetValue(unit.DefinitionId, out var sighting))
            {
                sightings[unit.DefinitionId] = (sighting.First, checked(sighting.Count + 1));
            }
            else
            {
                sightings.Add(unit.DefinitionId, (unit, 1));
                definitionOrder.Add(unit.DefinitionId);
            }
        }

        foreach (int definitionId in definitionOrder)
        {
            var (first, count) = sightings[definitionId];
            if (_enemyUnitTypes.TryGetValue(definitionId, out EnemyUnitSighting? known))
            {
                _enemyUnitTypes[definitionId] = known with
                {
                    LastSeenTick = current.Tick,
                    MaximumCountSeen = Math.Max(known.MaximumCountSeen, count),
                };
                continue;
            }

            _enemyUnitTypes.Add(definitionId, new EnemyUnitSighting(definitionId, first.Kind, current.Tick, current.Tick, count));
            _events.Add(new WorldEvent(
                WorldEventKind.EnemyUnitTypeDiscovered, current.Tick, first.Id, definitionId));
        }
    }

    /// <summary>Drops remembered structures whose loss was witnessed or whose absence is currently visible.</summary>
    /// <param name="current">The observation of this tick.</param>
    /// <param name="map">The terrain and visibility view of this decision, which is not retained.</param>
    private void ForgetResolvedStructures(WorldObservation current, AiMapView map)
    {
        HashSet<Guid> visible = current.KnownEnemyStructures.Select(structure => structure.Id).ToHashSet();
        foreach (RememberedStructure known in _enemyStructures.Values.OrderBy(structure => structure.Id).ToArray())
        {
            if (visible.Contains(known.Id))
            {
                continue;
            }

            if (!current.ObservedDestroyedEntityIds.Contains(known.Id) && !IsTileVisible(map, known.Position))
            {
                continue;
            }

            _enemyStructures.Remove(known.Id);
            _events.Add(new WorldEvent(
                WorldEventKind.EnemyStructureGone, current.Tick, known.Id, known.DefinitionId));
        }
    }

    /// <summary>Drops the remembered structures and units of players who are no longer enemies.</summary>
    /// <remarks>
    /// An alliance formed during the match turns an enemy into a partner. What was remembered of it would otherwise
    /// stay a target until it was seen destroyed, and attacking it would end the alliance again.
    /// </remarks>
    /// <param name="world">The world view of the current decision, which is not retained.</param>
    /// <param name="tick">The tick of the current decision.</param>
    private void ForgetFormerEnemies(AiWorldView world, int tick)
    {
        foreach (RememberedStructure known in _enemyStructures.Values.OrderBy(structure => structure.Id).ToArray())
        {
            if (world.IsEnemy(known.OwnerId))
            {
                continue;
            }

            _enemyStructures.Remove(known.Id);
            _events.Add(new WorldEvent(WorldEventKind.EnemyStructureGone, tick, known.Id, known.DefinitionId));
        }

        _enemyUnits.ForgetOwners(world.IsEnemy);
    }

    /// <summary>Reports own losses and completions by comparing the two most recent observations.</summary>
    /// <param name="previous">The observation preceding <paramref name="current"/>, when one exists.</param>
    /// <param name="current">The observation of this tick.</param>
    private void ReportOwnChanges(WorldObservation? previous, WorldObservation current)
    {
        if (previous is null || previous.Tick >= current.Tick)
        {
            return;
        }

        Dictionary<Guid, AiMobileObservation> units = current.OwnUnits.ToDictionary(unit => unit.Id);
        Dictionary<Guid, AiStructureObservation> structures = current.OwnStructures.ToDictionary(item => item.Id);
        foreach (AiMobileObservation earlier in previous.OwnUnits)
        {
            bool isPresent = units.TryGetValue(earlier.Id, out AiMobileObservation? unit);
            if (earlier.HitPoints <= 0 || isPresent && unit!.HitPoints > 0 ||
                !isPresent && HasLeftWithoutLoss(earlier, structures))
            {
                continue;
            }

            _events.Add(new WorldEvent(
                WorldEventKind.OwnUnitLost, current.Tick, earlier.Id, earlier.DefinitionId));
        }

        foreach (AiStructureObservation earlier in previous.OwnStructures)
        {
            if (!structures.TryGetValue(earlier.Id, out AiStructureObservation? structure) || structure.HitPoints <= 0)
            {
                if (earlier.HitPoints > 0)
                {
                    _events.Add(new WorldEvent(
                        WorldEventKind.OwnStructureLost, current.Tick, earlier.Id, earlier.DefinitionId));
                }

                continue;
            }

            if (earlier.State != StructureState.Operational && structure.State == StructureState.Operational)
            {
                _events.Add(new WorldEvent(
                    WorldEventKind.OwnStructureCompleted, current.Tick, structure.Id, structure.DefinitionId));
            }
        }
    }

    /// <summary>Checks whether a vanished unit left the map without being destroyed.</summary>
    /// <remarks>
    /// A deploying vehicle becomes a structure with the same identifier, and a technician is
    /// consumed when it enters the building it repairs.
    /// </remarks>
    /// <param name="earlier">The unit as observed before it vanished.</param>
    /// <param name="structures">The own structures of the current observation by identifier.</param>
    /// <returns>True when the unit deployed or entered a building for repair.</returns>
    private static bool HasLeftWithoutLoss(AiMobileObservation earlier,
        IReadOnlyDictionary<Guid, AiStructureObservation> structures) =>
        structures.ContainsKey(earlier.Id) || earlier.PendingActionKind == UnitActionKind.RepairBuilding;

    /// <summary>Checks whether the tile containing a position is inside the current sight range.</summary>
    /// <param name="map">The terrain and visibility view of this decision.</param>
    /// <param name="position">The world position to resolve to a tile.</param>
    /// <returns>True when the tile lies on the map and is visible right now.</returns>
    internal static bool IsTileVisible(AiMapView map, FixedVector2 position)
    {
        Point tile = AiGeometry.GetTile(position);
        return map.IsInside(tile.X, tile.Y) && map.GetVisibility(tile.X, tile.Y) == FogOfWarTileState.Visible;
    }
}
