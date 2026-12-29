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
/// Verifies the layout and hit-test geometry of the resume screen.
/// </summary>
public sealed class ResumeLobbyRendererTests
{
    /// <summary>
    /// Keeps the two actions apart so that cancelling and continuing cannot be confused.
    /// </summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    [InlineData(2f)]
    public void ContinueAndCancelNeverOverlap(float displayScale)
    {
        var metrics = new UiMetrics(new Viewport(0, 0, 1920, 1080), displayScale);

        Rectangle cont = ResumeLobbyRenderer.GetContinueButtonBounds(metrics);
        Rectangle cancel = ResumeLobbyRenderer.GetCancelButtonBounds(metrics);

        Assert.False(cont.Intersects(cancel));
        Assert.True(cont.X < cancel.X);
    }

    /// <summary>
    /// Keeps every participant row clear of the others and of the actions.
    /// </summary>
    [Fact]
    public void RowsStayClearOfEachOtherAndTheActions()
    {
        var metrics = new UiMetrics(new Viewport(0, 0, 1280, 720), 1f);
        Rectangle cont = ResumeLobbyRenderer.GetContinueButtonBounds(metrics);

        for (int index = 0; index < ResumeLobbyRenderer.VisibleRowCount; index++)
        {
            Rectangle row = ResumeLobbyRenderer.GetRowBounds(metrics, index);
            Assert.False(row.Intersects(cont), $"Row {index} overlaps the continue button.");

            if (index > 0)
            {
                Rectangle previous = ResumeLobbyRenderer.GetRowBounds(metrics, index - 1);
                Assert.False(row.Intersects(previous), $"Row {index} overlaps row {index - 1}.");
                Assert.True(row.Y > previous.Y, $"Row {index} is not below row {index - 1}.");
            }
        }
    }

    /// <summary>
    /// Keeps every row and both actions inside the viewport.
    /// </summary>
    [Fact]
    public void EverythingStaysInsideTheViewport()
    {
        var viewport = new Viewport(0, 0, 1280, 720);
        var bounds = new Rectangle(0, 0, viewport.Width, viewport.Height);

        Assert.True(bounds.Contains(ResumeLobbyRenderer.GetContinueButtonBounds(new UiMetrics(viewport, 1f))));
        Assert.True(bounds.Contains(ResumeLobbyRenderer.GetCancelButtonBounds(new UiMetrics(viewport, 1f))));
        for (int index = 0; index < ResumeLobbyRenderer.VisibleRowCount; index++)
        {
            Assert.True(
                bounds.Contains(ResumeLobbyRenderer.GetRowBounds(new UiMetrics(viewport, 1f), index)),
                $"Row {index} leaves the viewport.");
        }
    }

    /// <summary>
    /// Shows a row for every lobby slot a match can hold.
    /// </summary>
    [Fact]
    public void EveryLobbySlotHasARow()
    {
        Assert.True(ResumeLobbyRenderer.VisibleRowCount >= GameCoreLib.GameRules.MaximumPlayerCount);
    }
}
