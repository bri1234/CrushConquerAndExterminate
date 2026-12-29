/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

using GameApp.GameScreen;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies cursor modes that do not require a graphics device.
/// </summary>
public sealed class GameCursorRendererTests
{
    /// <summary>Every interaction has an atlas entry, with a shared prohibition sign.</summary>
    [Fact]
    public void MapCursorsCoverAllModes()
    {
        int[] cells = Enum.GetValues<GameCursorMode>()
            .Where(mode => mode != GameCursorMode.Default)
            .Select(GameCursorRenderer.GetCell)
            .ToArray();

        Assert.Equal(Enumerable.Range(0, 11), cells.Distinct().Order());
        Assert.Equal(4, GameCursorRenderer.GetCell(GameCursorMode.RepairTarget));
        Assert.Equal(GameCursorRenderer.GetCell(GameCursorMode.RecycleBuildingUnavailable),
            GameCursorRenderer.GetCell(GameCursorMode.UpgradeBuildingUnavailable));
    }
}
