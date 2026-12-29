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

using GameApp.Application.Screens;
using GameApp.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies that the main menu keeps its buttons clear of the status plate.
/// </summary>
/// <remarks>
/// The button block grows downwards with every entry that is added, while the status plate sits
/// at a fixed height. Adding a menu entry without moving the block therefore hides the status,
/// which is where the player is told that assets failed to load or that a match could not be
/// started. These tests use the real menu list, so the next entry fails the build instead.
/// </remarks>
public sealed class IndustrialMenuRendererTests
{
    /// <summary>
    /// Maps normalized loading progress onto the available bar width.
    /// </summary>
    [Theory]
    [InlineData(100, 0f, 0)]
    [InlineData(100, 0.5f, 50)]
    [InlineData(100, 1f, 100)]
    [InlineData(3, 0.5f, 2)]
    public void ProgressFillWidthMatchesFraction(
        int trackWidth,
        float progress,
        int expectedWidth)
    {
        Assert.Equal(
            expectedWidth,
            IndustrialMenuRenderer.GetProgressFillWidth(trackWidth, progress));
    }

    /// <summary>
    /// Keeps every menu button above the status plate.
    /// </summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    [InlineData(2f)]
    public void MenuButtonsStayAboveTheStatusPlate(float displayScale)
    {
        var metrics = new UiMetrics(new Viewport(0, 0, 1920, 1080), displayScale);
        Rectangle status = IndustrialMenuRenderer.GetStatusPlateBounds(metrics);

        for (int index = 0; index < MainMenuScreen.MenuItems.Length; index++)
        {
            Rectangle button = IndustrialMenuRenderer.GetButtonBounds(metrics, index);
            Assert.False(
                button.Intersects(status),
                $"The menu entry '{MainMenuScreen.MenuItems[index]}' covers the status plate.");
            Assert.True(
                button.Bottom <= status.Y,
                $"The menu entry '{MainMenuScreen.MenuItems[index]}' reaches below the status plate.");
        }
    }

    /// <summary>
    /// Keeps the menu buttons apart from each other and in display order.
    /// </summary>
    [Fact]
    public void MenuButtonsNeverOverlap()
    {
        var metrics = new UiMetrics(new Viewport(0, 0, 1280, 720), 1f);

        for (int index = 1; index < MainMenuScreen.MenuItems.Length; index++)
        {
            Rectangle button = IndustrialMenuRenderer.GetButtonBounds(metrics, index);
            Rectangle previous = IndustrialMenuRenderer.GetButtonBounds(metrics, index - 1);

            Assert.False(button.Intersects(previous), $"Menu button {index} overlaps its predecessor.");
            Assert.True(button.Y > previous.Y, $"Menu button {index} is not below its predecessor.");
        }
    }

    /// <summary>
    /// Keeps every menu button and the status plate inside the viewport.
    /// </summary>
    [Fact]
    public void MenuStaysInsideTheViewport()
    {
        var viewport = new Viewport(0, 0, 1280, 720);
        var bounds = new Rectangle(0, 0, viewport.Width, viewport.Height);

        Assert.True(
            bounds.Contains(IndustrialMenuRenderer.GetStatusPlateBounds(new UiMetrics(viewport, 1f))),
            "The status plate leaves the viewport.");
        for (int index = 0; index < MainMenuScreen.MenuItems.Length; index++)
        {
            Assert.True(
                bounds.Contains(IndustrialMenuRenderer.GetButtonBounds(new UiMetrics(viewport, 1f), index)),
                $"The menu entry '{MainMenuScreen.MenuItems[index]}' leaves the viewport.");
        }
    }
}
