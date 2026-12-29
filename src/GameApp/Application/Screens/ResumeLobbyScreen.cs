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
/// Waits for the participants of a restored match and then continues it.
/// </summary>
internal sealed class ResumeLobbyScreen : ApplicationScreenBase, IDisposable
{
    private readonly IApplicationShell _shell;
    private readonly MultiplayerFlowController _multiplayer;
    private readonly MainMenuScreen _mainMenu;
    private ResumeLobbyRenderer? _renderer;

    /// <inheritdoc />
    public override ApplicationScreen Id => ApplicationScreen.ResumeLobby;

    /// <summary>
    /// Creates the resume screen.
    /// </summary>
    /// <param name="shell">The navigation operations of the hosting application.</param>
    /// <param name="multiplayer">The controller owning the restored session.</param>
    /// <param name="mainMenu">The menu drawn behind the screen.</param>
    internal ResumeLobbyScreen(
        IApplicationShell shell,
        MultiplayerFlowController multiplayer,
        MainMenuScreen mainMenu)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(multiplayer);
        ArgumentNullException.ThrowIfNull(mainMenu);
        _shell = shell;
        _multiplayer = multiplayer;
        _mainMenu = mainMenu;
    }

    /// <summary>
    /// Creates the screen graphics after the graphics device became available.
    /// </summary>
    /// <param name="graphicsDevice">The device the screen textures are created on.</param>
    internal void LoadContent(GraphicsDevice graphicsDevice) =>
        _renderer = new ResumeLobbyRenderer(graphicsDevice);

    /// <inheritdoc />
    public override void ProcessLeftClick(
        Point mousePosition,
        UiMetrics metrics)
    {
        if (ResumeLobbyRenderer.GetCancelButtonBounds(metrics)
            .Contains(mousePosition))
        {
            _shell.ReturnToMainMenu();
            return;
        }

        if (ResumeLobbyRenderer.GetContinueButtonBounds(metrics)
            .Contains(mousePosition))
        {
            _multiplayer.ContinueResumedMatch();
        }
    }

    /// <inheritdoc />
    public override void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Point mousePosition,
        UiMetrics metrics)
    {
        _mainMenu.DrawAsBackground(spriteBatch, font, metrics);
        _renderer?.Draw(
            spriteBatch,
            font,
            _multiplayer.CreateResumeLobbyView(),
            mousePosition,
            metrics);
    }

    /// <summary>
    /// Releases the generated screen textures.
    /// </summary>
    public void Dispose() => _renderer?.Dispose();
}
