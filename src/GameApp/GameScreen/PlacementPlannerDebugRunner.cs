/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Map;
using GameCoreLib.SpriteFiles;

namespace GameApp.GameScreen;

/// <summary>Runs an adapter for one placement planner and emits presentation-ready steps.</summary>
/// <param name="level">The level selected by the debug framework.</param>
/// <param name="startPosition">The selected level start.</param>
/// <param name="faction">The selected faction.</param>
/// <param name="trace">Receives immutable presentation steps.</param>
/// <param name="cancellationToken">Requests cooperative cancellation.</param>
internal delegate void PlacementPlannerDebugRunner(
    GameLevel level,
    StartPosition startPosition,
    GameSpriteFaction faction,
    Action<PlacementPlannerDebugStep> trace,
    CancellationToken cancellationToken);
