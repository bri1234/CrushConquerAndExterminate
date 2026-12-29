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

using GameApp.Networking;
using GameApp.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Multiplayer;

/// <summary>
/// Draws local-game discovery and the manual multiplayer connection fallback.
/// </summary>
internal sealed class MultiplayerJoinRenderer
{
    private const int HostRowHeight = 28;
    private static readonly string[] ActionLabels = ["JOIN", "BACK"];
    private readonly MultiplayerConnectionUi _ui;

    /// <summary>
    /// Creates the join renderer using shared connection-screen controls.
    /// </summary>
    /// <param name="ui">The shared connection-screen graphics.</param>
    internal MultiplayerJoinRenderer(MultiplayerConnectionUi ui)
    {
        ArgumentNullException.ThrowIfNull(ui);
        _ui = ui;
    }

    /// <summary>Gets the panel containing discovered local hosts.</summary>
    internal Rectangle GetDiscoveredHostsBounds(UiMetrics metrics) =>
        IndustrialUiPrimitives.ScaleRectangle(
            metrics,
            new Rectangle(170, 155, 760, 174));

    /// <summary>
    /// Gets one selectable row in the discovered-host panel.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="index">The zero-based visible host index.</param>
    /// <returns>The row bounds.</returns>
    internal Rectangle GetDiscoveredHostBounds(
        UiMetrics metrics,
        int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(
            index,
            MultiplayerSetupState.MaximumVisibleHostCount);
        return IndustrialUiPrimitives.ScaleRectangle(
            metrics,
            new Rectangle(176, 158 + index * HostRowHeight, 748, HostRowHeight));
    }

    /// <summary>Gets the button that repeats local-game discovery.</summary>
    internal Rectangle GetRefreshBounds(UiMetrics metrics) =>
        IndustrialUiPrimitives.ScaleRectangle(
            metrics,
            new Rectangle(960, 155, 180, MultiplayerConnectionUi.ButtonHeight));

    /// <summary>Gets the manual host-name or IP-address field.</summary>
    internal Rectangle GetHostBounds(UiMetrics metrics) =>
        IndustrialUiPrimitives.ScaleRectangle(
            metrics,
            new Rectangle(270, 410, 520, 58));

    /// <summary>Gets the manual remote UDP-port field.</summary>
    internal Rectangle GetPortBounds(UiMetrics metrics) =>
        IndustrialUiPrimitives.ScaleRectangle(
            metrics,
            new Rectangle(810, 410, 200, 58));

    /// <summary>
    /// Gets one join-screen action button.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="index">The zero-based action index: join or back.</param>
    /// <returns>The action bounds.</returns>
    internal Rectangle GetActionBounds(UiMetrics metrics, int index) =>
        IndustrialUiPrimitives.ScaleRectangle(
            metrics,
            new Rectangle(
                315 + index * 340,
                525,
                MultiplayerConnectionUi.ButtonWidth,
                MultiplayerConnectionUi.ButtonHeight));

    /// <summary>Draws the complete local-game search and manual join screen.</summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="setup">The connection and discovery state.</param>
    /// <param name="mousePosition">The current mouse position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        MultiplayerSetupState setup,
        Point mousePosition,
        UiMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(setup);
        GameDisplayScale.Validate(metrics.Scale);
        float scale = metrics.Scale;
        spriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        _ui.DrawBackground(spriteBatch, metrics.Viewport);
        IndustrialUiPrimitives.DrawCanvasCenteredText(
            spriteBatch,
            font,
            "FIND MULTIPLAYER GAME",
            metrics,
            38,
            0.82f,
            IndustrialPalette.Accent);
        IndustrialUiPrimitives.DrawCanvasCenteredText(
            spriteBatch,
            font,
            GameText.Format("PLAYER: {0}", setup.PlayerName.Value.Trim()),
            metrics,
            84,
            0.38f,
            IndustrialPalette.TextMuted);

        DrawDiscoveredHosts(spriteBatch, font, setup, mousePosition, metrics);
        Rectangle refreshBounds = GetRefreshBounds(metrics);
        _ui.DrawButton(
            spriteBatch,
            font,
            "REFRESH",
            refreshBounds,
            refreshBounds.Contains(mousePosition),
            scale);

        IndustrialUiPrimitives.DrawCanvasCenteredText(
            spriteBatch,
            font,
            "MANUAL CONNECTION",
            metrics,
            365,
            0.38f,
            new Color(140, 183, 198));
        _ui.DrawInput(
            spriteBatch,
            font,
            "HOST / IP ADDRESS",
            setup.Host,
            GetHostBounds(metrics),
            setup.FocusedInput == MultiplayerSetupInputField.Host,
            scale);
        _ui.DrawInput(
            spriteBatch,
            font,
            "PORT",
            setup.Port,
            GetPortBounds(metrics),
            setup.FocusedInput == MultiplayerSetupInputField.Port,
            scale);

        for (int index = 0; index < ActionLabels.Length; index++)
        {
            Rectangle bounds = GetActionBounds(metrics, index);
            bool enabled = index != 0 || setup.HasJoinTarget;
            _ui.DrawButton(
                spriteBatch,
                font,
                ActionLabels[index],
                bounds,
                enabled && bounds.Contains(mousePosition),
                scale,
                enabled);
        }

        IndustrialUiPrimitives.DrawCanvasCenteredText(
            spriteBatch,
            font,
            setup.Status,
            metrics,
            625,
            0.38f,
            new Color(156, 170, 166));
        spriteBatch.End();
    }

    /// <summary>Draws the local-host panel and its selectable result rows.</summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="setup">The connection state containing discovered hosts.</param>
    /// <param name="mousePosition">The current mouse position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    private void DrawDiscoveredHosts(
        SpriteBatch spriteBatch,
        SpriteFont font,
        MultiplayerSetupState setup,
        Point mousePosition,
        UiMetrics metrics)
    {
        Rectangle panel = GetDiscoveredHostsBounds(metrics);
        spriteBatch.Draw(_ui.WhitePixel, panel, new Color(8, 23, 31, 240));
        IndustrialUiPrimitives.DrawBorder(
            spriteBatch,
            _ui.WhitePixel,
            panel,
            Math.Max(1, (int)(2 * metrics.Scale)),
            new Color(48, 94, 111));
        spriteBatch.DrawString(
            font,
            GameText.Get("LOCAL GAMES"),
            new Vector2(panel.X, panel.Y - 24 * metrics.Scale),
            new Color(140, 183, 198),
            0,
            Vector2.Zero,
            0.34f * metrics.Scale,
            SpriteEffects.None,
            0);

        if (setup.DiscoveredHosts.Count == 0)
        {
            MultiplayerConnectionUi.DrawText(
                spriteBatch,
                font,
                GameText.Get("Searching / no responding hosts"),
                panel,
                0.38f * metrics.Scale,
                new Color(120, 145, 151));
            return;
        }

        for (int index = 0; index < setup.DiscoveredHosts.Count; index++)
        {
            Rectangle row = GetDiscoveredHostBounds(metrics, index);
            bool selected = setup.SelectedHostIndex == index;
            bool hovered = row.Contains(mousePosition);
            if (selected || hovered)
            {
                spriteBatch.Draw(
                    _ui.WhitePixel,
                    row,
                    selected ? new Color(35, 91, 111, 235) : new Color(24, 60, 74, 220));
            }

            LanGameHost host = setup.DiscoveredHosts[index];
            float textScale = 0.34f * metrics.Scale;
            Vector2 nameSize = font.MeasureString(host.HostName) * textScale;
            Vector2 addressSize = font.MeasureString(host.DisplayAddress) * textScale;
            float textY = row.Center.Y - nameSize.Y / 2;
            Color color = selected ? Color.White : new Color(197, 213, 218);
            spriteBatch.DrawString(
                font,
                host.HostName,
                new Vector2(row.X + 12 * metrics.Scale, textY),
                color,
                0,
                Vector2.Zero,
                textScale,
                SpriteEffects.None,
                0);
            spriteBatch.DrawString(
                font,
                host.DisplayAddress,
                new Vector2(row.Right - 12 * metrics.Scale - addressSize.X, textY),
                color,
                0,
                Vector2.Zero,
                textScale,
                SpriteEffects.None,
                0);
        }
    }
}
