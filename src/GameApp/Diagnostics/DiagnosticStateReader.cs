/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;

namespace GameApp.Diagnostics;

/// <summary>Captures diagnostic responses exclusively on the simulation thread.</summary>
internal sealed class DiagnosticStateReader : IDisposable
{
    private LockstepGameState? _state;
    private Guid? _matchId;
    private bool _isHost;
    private bool _isPaused;
    private int _localPlayerId;

    /// <summary>Tracks match replacement and the perspective of the local application.</summary>
    internal void Update(LockstepGameState? state, int localPlayerId, bool isHost, bool isPaused)
    {
        if (!ReferenceEquals(state, _state))
        {
            _state = state;
            _matchId = state is null ? null : Guid.NewGuid();
        }
        _localPlayerId = localPlayerId;
        _isHost = isHost;
        _isPaused = isPaused;
    }

    /// <summary>Builds a response entirely from the current completed simulation state.</summary>
    internal DiagnosticResponse Read(DiagnosticQuery query)
    {
        if (query.Kind == "summary")
        {
            return new(200, new
            {
                MatchId = _matchId,
                HasMatch = _state is not null,
                IsHost = _isHost,
                IsPaused = _isPaused,
                Tick = _state?.CurrentTick,
                Seed = _state?.RandomSeed,
                LocalPlayerId = _localPlayerId,
                Players = _state?.Match.Players.Values.OrderBy(player => player.PlayerId).Select(player => new
                {
                    player.PlayerId,
                    player.TeamId,
                    player.IsEliminated,
                    Faction = _state.Production.Players[player.PlayerId].Faction,
                }).ToArray()
            });
        }

        if (_state is null)
        {
            return DiagnosticResponse.Error(409, "No match is currently loaded.");
        }

        if (query.MatchId is not null && query.MatchId != _matchId)
        {
            return DiagnosticResponse.Error(409, "The match has changed. Read summary again.");
        }

        int playerId = query.PlayerId ?? _localPlayerId;
        if (!_state.Production.Players.ContainsKey(playerId))
        {
            return DiagnosticResponse.Error(404, "The player does not exist in this match.");
        }

        var observation = AiPlayerSnapshot.Capture(_state, playerId, query.Omniscient);
        if (query.Kind == "entity")
        {
            object? entity = observation.OwnUnits.Cast<IAiObservation>()
                .Concat(observation.Map.MobileUnits).Concat(observation.Map.Structures)
                .Concat(observation.Map.OilPatches).Concat(observation.Map.TechBunkers)
                .FirstOrDefault(item => item.Id == query.EntityId);
            return entity is null ? DiagnosticResponse.Error(404, "The entity is absent from this perspective.")
                : new(200, new
                {
                    MatchId = _matchId,
                    observation.Tick,
                    PlayerId = playerId,
                    Perspective = query.Omniscient ? "omniscient" : "player",
                    Entity = entity
                });
        }
        return new(200, new
        {
            MatchId = _matchId,
            observation.Tick,
            CapturedUtc = DateTimeOffset.UtcNow,
            Perspective = query.Omniscient ? "omniscient" : "player",
            observation.PlayerId,
            observation.Resources,
            observation.WeaponsUpgradeLevel,
            observation.MaximumTechnologyLevel,
            observation.Kills,
            observation.Losses,
            observation.Players,
            observation.Orders,
            observation.OwnUnits,
            Map = CaptureMap(observation.Map)
        });
    }

    /// <summary>Copies map cells into row-major arrays that JSON clients can address as y * width + x.</summary>
    private static object CaptureMap(AiMapSnapshot map)
    {
        var view = map.MapView;
        var terrain = new int[checked(view.WidthInTiles * view.HeightInTiles)];
        var visibility = new int[terrain.Length];
        for (int y = 0; y < view.HeightInTiles; y++)
        {
            for (int x = 0; x < view.WidthInTiles; x++)
            {
                int index = y * view.WidthInTiles + x;
                terrain[index] = (int)view.GetTerrain(x, y);
                visibility[index] = (int)view.GetVisibility(x, y);
            }
        }

        return new
        {
            view.WidthInTiles,
            view.HeightInTiles,
            TileWidthInPixels = MapTile.WidthInPixels,
            TileHeightInPixels = MapTile.HeightInPixels,
            Terrain = terrain,
            Visibility = visibility,
            TerrainLegend = Enum.GetValues<GameCoreLib.Enums.TerrainAttribute>().ToDictionary(value => (int)value, value => value.ToString()),
            VisibilityLegend = Enum.GetValues<FogOfWarTileState>().ToDictionary(value => (int)value, value => value.ToString()),
            map.MobileUnits,
            map.Structures,
            map.OilPatches,
            map.TechBunkers
        };
    }

    /// <summary>Clears retained match state.</summary>
    public void Dispose()
    {
        _state = null;
        _matchId = null;
    }
}
