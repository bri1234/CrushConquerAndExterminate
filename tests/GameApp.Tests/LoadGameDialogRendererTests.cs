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
/// Verifies the layout and hit-test geometry of the save-game list.
/// </summary>
public sealed class LoadGameDialogRendererTests
{
    /// <summary>
    /// Keeps every save row and the close button clear of each other.
    /// </summary>
    /// <remarks>
    /// Overlapping rows would load a different save than the one the player clicked, which is
    /// the one mistake this screen must not make.
    /// </remarks>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    [InlineData(2f)]
    public void RowsAndCloseButtonNeverOverlap(float displayScale)
    {
        var metrics = new UiMetrics(new Viewport(0, 0, 1920, 1080), displayScale);
        Rectangle close = LoadGameDialogRenderer.GetCloseButtonBounds(metrics);

        for (int index = 0; index < LoadGameDialogRenderer.VisibleRowCount; index++)
        {
            Rectangle row = LoadGameDialogRenderer.GetRowBounds(metrics, index);
            Assert.False(row.Intersects(close), $"Row {index} overlaps the close button.");

            if (index > 0)
            {
                Rectangle previous = LoadGameDialogRenderer.GetRowBounds(
                    metrics,
                    index - 1);
                Assert.False(row.Intersects(previous), $"Row {index} overlaps row {index - 1}.");
                Assert.True(row.Y > previous.Y, $"Row {index} is not below row {index - 1}.");
            }
        }
    }

    /// <summary>
    /// Places every row and the close button inside the viewport.
    /// </summary>
    [Fact]
    public void EverythingStaysInsideTheViewport()
    {
        var viewport = new Viewport(0, 0, 1280, 720);
        var bounds = new Rectangle(0, 0, viewport.Width, viewport.Height);

        Assert.True(bounds.Contains(
            LoadGameDialogRenderer.GetCloseButtonBounds(new UiMetrics(viewport, 1f))));
        for (int index = 0; index < LoadGameDialogRenderer.VisibleRowCount; index++)
        {
            Assert.True(
                bounds.Contains(LoadGameDialogRenderer.GetRowBounds(new UiMetrics(viewport, 1f), index)),
                $"Row {index} leaves the viewport.");
        }
    }

    /// <summary>
    /// Centers the list horizontally in the viewport.
    /// </summary>
    [Fact]
    public void ListIsCenteredHorizontally()
    {
        var viewport = new Viewport(0, 0, 1280, 720);

        Rectangle row = LoadGameDialogRenderer.GetRowBounds(new UiMetrics(viewport, 1f), 0);
        Rectangle close = LoadGameDialogRenderer.GetCloseButtonBounds(new UiMetrics(viewport, 1f));

        Assert.Equal(viewport.Width / 2, row.Center.X);
        Assert.Equal(viewport.Width / 2, close.Center.X);
    }

    /// <summary>
    /// Rejects a row index outside the visible list.
    /// </summary>
    [Fact]
    public void RowIndexOutsideTheListIsRejected()
    {
        var metrics = new UiMetrics(new Viewport(0, 0, 1280, 720), 1f);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => LoadGameDialogRenderer.GetRowBounds(metrics, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => LoadGameDialogRenderer.GetRowBounds(
            metrics,
            LoadGameDialogRenderer.VisibleRowCount));
    }

    /// <summary>
    /// Shows as many rows as the rotation keeps automatic saves.
    /// </summary>
    /// <remarks>
    /// A list shorter than the rotation would hide autosaves that still exist on disk.
    /// </remarks>
    [Fact]
    public void ListShowsEveryAutosaveSlot()
    {
        Assert.True(
            LoadGameDialogRenderer.VisibleRowCount >= Saves.GameSaveStore.AutosaveSlotCount);
    }
}
