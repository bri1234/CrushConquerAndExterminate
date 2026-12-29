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
/// Verifies runtime-error dialog layout and action hit testing.
/// </summary>
public sealed class MatchRuntimeErrorDialogRendererTests
{
    /// <summary>
    /// Centers the dialog and places both recovery actions in a centered row.
    /// </summary>
    [Fact]
    public void PanelAndActionsAreCentered()
    {
        var metrics = new UiMetrics(new Viewport(10, 20, 1280, 720), 1f);

        Assert.Equal(
            new Rectangle(290, 220, 720, 320),
            MatchRuntimeErrorDialogRenderer.GetPanelBounds(metrics));
        Assert.Equal(
            new Rectangle(418, 470, 220, 44),
            MatchRuntimeErrorDialogRenderer.GetActionBounds(metrics, 0));
        Assert.Equal(
            new Rectangle(662, 470, 220, 44),
            MatchRuntimeErrorDialogRenderer.GetActionBounds(metrics, 1));
    }

    /// <summary>
    /// Maps Continue and End Game while rejecting positions outside the actions.
    /// </summary>
    [Fact]
    public void HitTestingReturnsRuntimeErrorAction()
    {
        var metrics = new UiMetrics(new Viewport(0, 0, 1280, 720), 1f);

        Assert.True(MatchRuntimeErrorDialogRenderer.TryGetAction(
            metrics,
            MatchRuntimeErrorDialogRenderer.GetActionBounds(metrics, 0).Center,
            out MatchRuntimeErrorAction continueAction));
        Assert.Equal(MatchRuntimeErrorAction.Continue, continueAction);

        Assert.True(MatchRuntimeErrorDialogRenderer.TryGetAction(
            metrics,
            MatchRuntimeErrorDialogRenderer.GetActionBounds(metrics, 1).Center,
            out MatchRuntimeErrorAction endGameAction));
        Assert.Equal(MatchRuntimeErrorAction.EndGame, endGameAction);
        Assert.False(MatchRuntimeErrorDialogRenderer.TryGetAction(
            metrics,
            Point.Zero,
            out _));
    }

    /// <summary>Scaled hit tests exclude the gap and include the button's first pixel.</summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    [InlineData(2f)]
    public void ButtonEdgesRespectViewportAndScale(float scale)
    {
        var metrics = new UiMetrics(new Viewport(17, 29, 1920, 1080), scale);
        Rectangle first = MatchRuntimeErrorDialogRenderer.GetActionBounds(metrics, 0);
        Rectangle second = MatchRuntimeErrorDialogRenderer.GetActionBounds(metrics, 1);

        Assert.Equal(metrics.ScalePixels(24), second.Left - first.Right);
        Assert.True(MatchRuntimeErrorDialogRenderer.TryGetAction(metrics, first.Location, out _));
        Assert.False(MatchRuntimeErrorDialogRenderer.TryGetAction(metrics, new Point(first.Right, first.Top), out _));
        Assert.True(MatchRuntimeErrorDialogRenderer.TryGetAction(metrics, second.Location, out _));
    }
}
