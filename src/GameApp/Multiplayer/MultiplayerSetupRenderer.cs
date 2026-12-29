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

namespace GameApp.Multiplayer;

/// <summary>
/// Draws the multiplayer player settings and role-selection screen.
/// </summary>
internal sealed class MultiplayerSetupRenderer
{
    private static readonly string[] ActionLabels = ["HOST GAME", "JOIN GAME", "BACK"];
    private readonly MultiplayerConnectionUi _ui;

    /// <summary>
    /// Creates the role-selection renderer using shared connection-screen controls.
    /// </summary>
    /// <param name="ui">The shared connection-screen graphics.</param>
    internal MultiplayerSetupRenderer(MultiplayerConnectionUi ui)
    {
        ArgumentNullException.ThrowIfNull(ui);
        _ui = ui;
    }

    /// <summary>Gets the player-name field.</summary>
    internal Rectangle GetPlayerNameBounds(UiMetrics metrics) =>
        IndustrialUiPrimitives.ScaleRectangle(
            metrics,
            new Rectangle(370, 190, 540, 58));

    /// <summary>Gets the shared host/search UDP-port field.</summary>
    internal Rectangle GetPortBounds(UiMetrics metrics) =>
        IndustrialUiPrimitives.ScaleRectangle(
            metrics,
            new Rectangle(490, 290, 300, 58));

    /// <summary>
    /// Gets one role-selection action button.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="index">The zero-based action index: host, join, or back.</param>
    /// <returns>The action bounds.</returns>
    internal Rectangle GetActionBounds(UiMetrics metrics, int index) =>
        IndustrialUiPrimitives.ScaleRectangle(
            metrics,
            new Rectangle(
                485,
                400 + index * 62,
                MultiplayerConnectionUi.ButtonWidth,
                MultiplayerConnectionUi.ButtonHeight));

    /// <summary>Draws the complete multiplayer role-selection screen.</summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="setup">The edited player settings.</param>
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
            "MULTIPLAYER",
            metrics,
            65,
            0.82f,
            IndustrialPalette.Accent);
        IndustrialUiPrimitives.DrawCanvasCenteredText(
            spriteBatch,
            font,
            "CHOOSE HOW TO PLAY",
            metrics,
            112,
            0.42f,
            IndustrialPalette.TextMuted);

        _ui.DrawInput(
            spriteBatch,
            font,
            "PLAYER NAME",
            setup.PlayerName,
            GetPlayerNameBounds(metrics),
            setup.FocusedInput == MultiplayerSetupInputField.PlayerName,
            scale);
        _ui.DrawInput(
            spriteBatch,
            font,
            "NETWORK PORT",
            setup.Port,
            GetPortBounds(metrics),
            setup.FocusedInput == MultiplayerSetupInputField.Port,
            scale);

        for (int index = 0; index < ActionLabels.Length; index++)
        {
            Rectangle bounds = GetActionBounds(metrics, index);
            _ui.DrawButton(
                spriteBatch,
                font,
                ActionLabels[index],
                bounds,
                bounds.Contains(mousePosition),
                scale);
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
}
