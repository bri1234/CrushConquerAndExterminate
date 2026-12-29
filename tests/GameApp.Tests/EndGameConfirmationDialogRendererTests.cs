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
/// Verifies end-game confirmation layout and hit testing.
/// </summary>
public sealed class EndGameConfirmationDialogRendererTests
{
    /// <summary>
    /// Centers the dialog and places both actions in a centered row.
    /// </summary>
    [Fact]
    public void PanelAndActionsAreCentered()
    {
        var metrics = new UiMetrics(new Viewport(10, 20, 1280, 720), 1f);

        Assert.Equal(
            new Rectangle(400, 285, 500, 190),
            EndGameConfirmationDialogRenderer.GetPanelBounds(metrics));
        Assert.Equal(
            new Rectangle(468, 409, 170, 44),
            EndGameConfirmationDialogRenderer.GetActionBounds(metrics, 0));
        Assert.Equal(
            new Rectangle(662, 409, 170, 44),
            EndGameConfirmationDialogRenderer.GetActionBounds(metrics, 1));
    }

    /// <summary>
    /// Maps Yes and No while rejecting positions outside the dialog actions.
    /// </summary>
    [Fact]
    public void HitTestingReturnsConfirmationAction()
    {
        var metrics = new UiMetrics(new Viewport(0, 0, 1280, 720), 1f);

        Assert.True(EndGameConfirmationDialogRenderer.TryGetAction(
            metrics,
            EndGameConfirmationDialogRenderer.GetActionBounds(metrics, 0).Center,
            out EndGameConfirmationAction yes));
        Assert.Equal(EndGameConfirmationAction.Yes, yes);

        Assert.True(EndGameConfirmationDialogRenderer.TryGetAction(
            metrics,
            EndGameConfirmationDialogRenderer.GetActionBounds(metrics, 1).Center,
            out EndGameConfirmationAction no));
        Assert.Equal(EndGameConfirmationAction.No, no);
        Assert.False(EndGameConfirmationDialogRenderer.TryGetAction(
            metrics,
            Point.Zero,
            out _));
    }
}
