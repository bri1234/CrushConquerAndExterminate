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
/// Verifies centered in-game popup-menu layout and hit testing.
/// </summary>
public sealed class GamePopupMenuRendererTests
{
    /// <summary>
    /// Centers the complete popup panel and its six rows in the viewport.
    /// </summary>
    [Fact]
    public void PanelAndRowsAreCentered()
    {
        var metrics = new UiMetrics(new Viewport(10, 20, 1280, 720), 1f);

        Rectangle panel = GamePopupMenuRenderer.GetPanelBounds(metrics);

        Assert.Equal(new Rectangle(500, 214, 300, 332), panel);
        Assert.Equal(new Rectangle(530, 234, 240, 42),
            GamePopupMenuRenderer.GetItemBounds(metrics, 0));
        Assert.Equal(new Rectangle(530, 284, 240, 42),
            GamePopupMenuRenderer.GetItemBounds(metrics, 1));
        Assert.Equal(new Rectangle(530, 334, 240, 42),
            GamePopupMenuRenderer.GetItemBounds(metrics, 2));
        Assert.Equal(new Rectangle(530, 384, 240, 42),
            GamePopupMenuRenderer.GetItemBounds(metrics, 3));
        Assert.Equal(new Rectangle(530, 434, 240, 42),
            GamePopupMenuRenderer.GetItemBounds(metrics, 4));
    }

    /// <summary>
    /// Keeps every row inside the panel that frames them.
    /// </summary>
    /// <remarks>
    /// The panel height is a constant while the row count comes from the menu list, so adding
    /// an entry without resizing the panel would draw it over the border.
    /// </remarks>
    [Fact]
    public void EveryRowStaysInsideThePanel()
    {
        var metrics = new UiMetrics(new Viewport(0, 0, 1280, 720), 1f);
        Rectangle panel = GamePopupMenuRenderer.GetPanelBounds(metrics);

        for (int index = 0; index < 6; index++)
        {
            Rectangle row = GamePopupMenuRenderer.GetItemBounds(metrics, index);
            Assert.True(panel.Contains(row), $"Row {index} leaves the popup panel.");
        }
    }

    /// <summary>
    /// Maps each visible row to its corresponding action.
    /// </summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(4, 4)]
    [InlineData(5, 5)]
    public void HitTestingReturnsMenuAction(int index, int expectedValue)
    {
        var metrics = new UiMetrics(new Viewport(0, 0, 1280, 720), 1f);
        Rectangle bounds = GamePopupMenuRenderer.GetItemBounds(metrics, index);

        Assert.True(GamePopupMenuRenderer.TryGetItem(
            metrics,
            bounds.Center,
            out GamePopupMenuItem item));
        Assert.Equal((GamePopupMenuItem)expectedValue, item);
    }
}
