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

using GameApp.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies result-dialog layout and confirmation hit testing.
/// </summary>
public sealed class MatchResultDialogRendererTests
{
    /// <summary>Centers the panel, rows, and main-menu confirmation.</summary>
    [Fact]
    public void PanelTableAndConfirmationAreCentered()
    {
        var metrics = new UiMetrics(new Viewport(10, 20, 1280, 720), 1f);

        Assert.Equal(
            new Rectangle(150, 110, 1000, 540),
            MatchResultDialogRenderer.GetPanelBounds(metrics));
        Assert.Equal(
            new Rectangle(540, 586, 220, 44),
            MatchResultDialogRenderer.GetConfirmBounds(metrics));
        Assert.Equal(
            new Rectangle(180, 250, 940, 32),
            MatchResultDialogRenderer.GetPlayerRowBounds(metrics, 0));
    }

    /// <summary>Accepts only positions inside the confirmation button.</summary>
    [Fact]
    public void ConfirmationHitTestingRejectsOutsidePositions()
    {
        var metrics = new UiMetrics(new Viewport(0, 0, 1280, 720), 1f);

        Assert.True(MatchResultDialogRenderer.IsConfirm(
            metrics,
            MatchResultDialogRenderer.GetConfirmBounds(metrics).Center));
        Assert.False(MatchResultDialogRenderer.IsConfirm(
            metrics,
            Point.Zero));
    }

    /// <summary>Allows the zero offset of the first statistics-table column.</summary>
    [Fact]
    public void TableCellsAllowZeroFirstColumnOffset()
    {
        var row = new Rectangle(180, 250, 940, 32);

        Assert.Equal(
            new Rectangle(180, 250, 180, 32),
            MatchResultDialogRenderer.GetCellBounds(row, 0, 1f));
        Assert.Equal(
            new Rectangle(675, 250, 75, 32),
            MatchResultDialogRenderer.GetCellBounds(row, 5, 1f));
    }
}
