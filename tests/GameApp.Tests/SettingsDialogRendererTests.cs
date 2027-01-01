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
/// Verifies that the settings dialog keeps its rows apart and inside the interface canvas.
/// </summary>
/// <remarks>
/// The dialog height and the action-button position are constants while the rows are laid out
/// from an index, so adding a setting moves the rows without moving anything below them. These
/// tests are what turns that into a failing build instead of a control drawn off screen.
/// </remarks>
public sealed class SettingsDialogRendererTests
{
    /// <summary>
    /// Keeps every clickable settings row clear of the others.
    /// </summary>
    [Fact]
    public void SettingRowsNeverOverlap()
    {
        var metrics = new UiMetrics(new Viewport(0, 0, 1280, 720), 1f);
        Rectangle[] rows =
        [
            SettingsDialogRenderer.GetLanguageSettingBounds(metrics),
            SettingsDialogRenderer.GetMapDragSettingBounds(metrics),
            SettingsDialogRenderer.GetMinimapSizeSettingBounds(metrics),
            SettingsDialogRenderer.GetGraphicsQualitySettingBounds(metrics),
            SettingsDialogRenderer.GetRenderScaleSettingBounds(metrics),
            SettingsDialogRenderer.GetFrameRateLimitSettingBounds(metrics),
            SettingsDialogRenderer.GetTerrainStyleSettingBounds(metrics),
            SettingsDialogRenderer.GetMusicVolumeSettingBounds(metrics),
            SettingsDialogRenderer.GetSoundEffectsVolumeSettingBounds(metrics),
            SettingsDialogRenderer.GetAutosaveSettingBounds(metrics),
            SettingsDialogRenderer.GetHttpDiagnosticsSettingBounds(metrics),
            SettingsDialogRenderer.GetControlHintsBounds(metrics),
        ];

        for (int index = 1; index < rows.Length; index++)
        {
            Assert.False(
                rows[index].Intersects(rows[index - 1]),
                $"Settings row {index} overlaps row {index - 1}.");
            Assert.True(
                rows[index].Y > rows[index - 1].Y,
                $"Settings row {index} is not below row {index - 1}.");
        }
    }

    /// <summary>
    /// Keeps every row and every action button inside the viewport.
    /// </summary>
    [Fact]
    public void EverythingStaysInsideTheViewport()
    {
        var viewport = new Viewport(0, 0, 1280, 720);
        var bounds = new Rectangle(0, 0, viewport.Width, viewport.Height);

        Assert.True(
            bounds.Contains(SettingsDialogRenderer.GetControlHintsBounds(new UiMetrics(viewport, 1f))),
            "The control hints row leaves the viewport.");
        Assert.True(
            bounds.Contains(SettingsDialogRenderer.GetAutosaveSettingBounds(new UiMetrics(viewport, 1f))),
            "The autosave row leaves the viewport.");
        Assert.True(bounds.Contains(SettingsDialogRenderer.GetHttpDiagnosticsSettingBounds(new UiMetrics(viewport, 1f))));
        for (int index = 0; index < 2; index++)
        {
            Assert.True(
                bounds.Contains(SettingsDialogRenderer.GetActionButtonBounds(new UiMetrics(viewport, 1f), index)),
                $"Action button {index} leaves the viewport.");
        }
    }

    /// <summary>
    /// Keeps the action buttons clear of the last settings row.
    /// </summary>
    [Fact]
    public void ActionButtonsStayBelowTheRows()
    {
        var metrics = new UiMetrics(new Viewport(0, 0, 1280, 720), 1f);
        Rectangle lastRow = SettingsDialogRenderer.GetControlHintsBounds(metrics);

        for (int index = 0; index < 2; index++)
        {
            Rectangle button = SettingsDialogRenderer.GetActionButtonBounds(metrics, index);
            Assert.False(button.Intersects(lastRow), $"Action button {index} overlaps a row.");
            Assert.True(button.Y > lastRow.Bottom, $"Action button {index} is not below the rows.");
        }
    }
}
