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

namespace GameApp.Application.Screens;

/// <summary>
/// Routes the multiplayer lobby screen to the multiplayer flow controller.
/// </summary>
/// <param name="multiplayer">The controller owning the active session.</param>
internal sealed class MultiplayerLobbyScreen(MultiplayerFlowController multiplayer)
    : ApplicationScreenBase
{
    /// <inheritdoc />
    public override ApplicationScreen Id => ApplicationScreen.MultiplayerLobby;

    /// <inheritdoc />
    public override void ProcessLeftClick(
        Point mousePosition,
        UiMetrics metrics) =>
        multiplayer.ProcessLobbyLeftClick(mousePosition, metrics);

    /// <inheritdoc />
    public override void ProcessRightClick(
        Point mousePosition,
        UiMetrics metrics) =>
        multiplayer.ProcessLobbyRightClick(mousePosition, metrics);

    /// <inheritdoc />
    public override void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Point mousePosition,
        UiMetrics metrics) =>
        multiplayer.DrawLobby(spriteBatch, font, mousePosition, metrics);
}
