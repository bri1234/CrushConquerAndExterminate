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
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Application.Screens;

/// <summary>
/// Draws the credits and returns to the main menu.
/// </summary>
internal sealed class CreditsScreen : ApplicationScreenBase, IDisposable
{
    private readonly IApplicationShell _shell;
    private CreditsScreenRenderer? _renderer;

    /// <inheritdoc />
    public override ApplicationScreen Id => ApplicationScreen.Credits;

    /// <summary>
    /// Creates the credits screen.
    /// </summary>
    /// <param name="shell">The navigation operations of the hosting application.</param>
    internal CreditsScreen(IApplicationShell shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        _shell = shell;
    }

    /// <summary>
    /// Creates the credits graphics after the graphics device became available.
    /// </summary>
    /// <param name="graphicsDevice">The device the credits textures are created on.</param>
    /// <param name="content">The content manager used to load the shared background.</param>
    internal void LoadContent(GraphicsDevice graphicsDevice, ContentManager content) =>
        _renderer = new CreditsScreenRenderer(graphicsDevice, content);

    /// <inheritdoc />
    public override void ProcessLeftClick(
        Point mousePosition,
        UiMetrics metrics)
    {
        if (CreditsScreenRenderer.GetBackButtonBounds(metrics)
            .Contains(mousePosition))
        {
            _shell.ReturnToMainMenu();
        }
    }

    /// <inheritdoc />
    public override void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Point mousePosition,
        UiMetrics metrics) =>
        _renderer?.Draw(spriteBatch, font, mousePosition, metrics);

    /// <summary>
    /// Releases the generated credits textures.
    /// </summary>
    public void Dispose() => _renderer?.Dispose();
}
