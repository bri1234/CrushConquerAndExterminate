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
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameRecordingLib;
using GameRecordingLib.Records;

namespace GameReviewLib.Placement;

/// <summary>A game state the review asks the game's own placement, movement, and combat rules.</summary>
/// <remarks>
/// <see cref="Rebuild"/> restores the terrain, the oil sources, and the structures standing at one tick of a
/// recording. Units are left out: they neither block shots nor count as obstacles in the path search of the game's
/// AI. The same queries run on a live state, which lets a test prove the rebuild exact.
/// </remarks>
internal sealed class PlacementState : IDisposable
{
    /// <summary>Keeps the spatial queries valid for the lifetime of this state.</summary>
    private readonly AiDecisionScope _scope = new();

    /// <summary>The spatial queries of every player asked so far.</summary>
    private readonly Dictionary<int, AiSpatialQueries> _spatial = [];

    /// <summary>Wraps a game state.</summary>
    /// <param name="state">The live or rebuilt state.</param>
    internal PlacementState(LockstepGameState state)
    {
        State = state;
        Attacks = new AttackEvaluator(new LineOfSight(state.Map), state.Match);
    }

    /// <summary>Gets the game state.</summary>
    internal LockstepGameState State { get; }

    /// <summary>Gets the game's attack rules for this state: domains, range limits, and line of sight.</summary>
    internal AttackEvaluator Attacks { get; }

    /// <summary>Rebuilds the state of one tick of a recording.</summary>
    /// <param name="recording">The recording.</param>
    /// <param name="timeline">The structures of the recording.</param>
    /// <param name="tick">The tick.</param>
    /// <param name="isIncluded">Selects the standing structures to restore, or <see langword="null"/> for all.</param>
    /// <returns>The rebuilt state.</returns>
    internal static PlacementState Rebuild(MatchRecording recording, StructureTimeline timeline, int tick,
        Func<RecordedStructure, bool>? isIncluded = null)
    {
        TerrainRecord terrain = recording.Terrain;
        var map = new GameMap(terrain.Width, terrain.Height);
        for (int row = 0; row < terrain.Height; row++)
        {
            for (int column = 0; column < terrain.Width; column++)
            {
                map.Tiles[column, row].Terrain = (TerrainAttribute)terrain.Terrain[row][column];
            }
        }

        foreach (OilPatchRecord oilPatch in terrain.OilPatches)
        {
            map.AddEntity(new OilPatch(FixedVector2.FromPixels(oilPatch.Tile.X * MapTile.WidthInPixels,
                oilPatch.Tile.Y * MapTile.HeightInPixels), 0, 0, oilPatch.Id));
        }

        foreach (RecordedStructure structure in timeline.StandingAt(tick).Where(isIncluded ?? (_ => true)))
        {
            map.AddEntity(Restore(structure, tick));
        }

        HeadlessMatchMetadata match = recording.Setup.Match;
        PlayerProductionState[] players = [.. match.Players.Select(player =>
            new PlayerProductionState(player.PlayerId, player.Faction, 0, match.MaximumTechLevel))];
        var teams = new MultiplayerMatchState(match.Players.ToDictionary(player => player.PlayerId,
            player => player.TeamId), match.VictoryMode);
        return new PlacementState(LockstepGameState.Restore(tick, match.RandomSeed, map, players, teams,
            match.BuildingSpeedMultiplier, 0, [], []));
    }

    /// <summary>Evaluates whether a unit or tower could fire its first weapon from a position at a target.</summary>
    /// <param name="from">The firing position.</param>
    /// <param name="ownerId">The owner of the firing entity.</param>
    /// <param name="combat">The combat definition of the firing entity.</param>
    /// <param name="target">The target.</param>
    /// <returns>The game's verdict: ready, or why not.</returns>
    internal AttackReadiness EvaluateAttack(FixedVector2 from, int ownerId, CombatDefinition combat, AttackTarget target) =>
        Attacks.EvaluateFromPosition(from, ownerId, combat, WeaponCatalog.Get(combat.WeaponIds[0]), target);

    /// <summary>Gets the spatial queries of one player, who knows the whole map.</summary>
    /// <param name="playerId">The player slot.</param>
    /// <returns>The path search and building placement of the game's AI for that player.</returns>
    internal AiSpatialQueries Spatial(int playerId)
    {
        if (!_spatial.TryGetValue(playerId, out AiSpatialQueries? spatial))
        {
            spatial = new AiWorldView(State, State.Production.Players[playerId], _scope)
                .CreateSpatialQueries(ignoreFogOfWar: true);
            _spatial.Add(playerId, spatial);
        }

        return spatial;
    }

    /// <summary>Ends the lifetime of the spatial queries.</summary>
    public void Dispose() => _scope.Invalidate();

    /// <summary>Creates the map entity of a recorded structure in its state at a tick.</summary>
    /// <param name="structure">The recorded structure.</param>
    /// <param name="tick">The tick.</param>
    /// <returns>The entity with the recorded identifier.</returns>
    private static GameEntity Restore(RecordedStructure structure, int tick)
    {
        if (structure.Kind == nameof(TechBunker) ||
            !BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? definition))
        {
            var bunker = new TechBunker(structure.Position, structure.Owner, 0);
            bunker.RestorePersistentState(structure.Id);
            return bunker;
        }

        StructureEntity entity = StructureFactory.Create(definition, structure.Position, structure.Owner);
        entity.RestorePersistentState(structure.Id);
        entity.State = structure.StateAt(tick);
        return entity;
    }
}
