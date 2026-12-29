/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Text.Json;
using GameApp.Diagnostics;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;

namespace GameApp.Tests;

/// <summary>Builds small asset-free matches and serializes diagnostic results through the production contract.</summary>
internal static class DiagnosticTestScenario
{
    /// <summary>Creates two separated forces with unexplored enemy terrain.</summary>
    internal static LockstepGameState CreateState()
    {
        var state = LockstepGameState.CreateInitialState(2, 42, fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
        state.Map.AddEntity(new Vehicle(FixedVector2.FromPixels(128, 128), 100, 1, 42, 0));
        state.Map.AddEntity(new Vehicle(FixedVector2.FromPixels(1800, 1800), 100, 2, 42, 0));
        state.FogOfWar.Update(state.Map, state.Match);
        return state;
    }

    /// <summary>Serializes a detached response with the same naming and numeric conversion as HTTP.</summary>
    internal static JsonElement Json(DiagnosticResponse response) =>
        JsonSerializer.SerializeToElement(response.Data, DiagnosticJson.Options);
}
