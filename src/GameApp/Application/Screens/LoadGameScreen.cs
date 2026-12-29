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

using GameApp.Saves;
using GameApp.UI;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Application.Screens;

/// <summary>
/// Lists the save games and resumes the one the player picks.
/// </summary>
internal sealed class LoadGameScreen : ApplicationScreenBase, IDisposable
{
    private readonly IApplicationShell _shell;
    private readonly MultiplayerFlowController _multiplayer;
    private readonly MainMenuScreen _mainMenu;
    private readonly ILogger _logger;
    private IReadOnlyList<GameSaveEntry> _entries = [];
    private LoadGameDialogRenderer? _renderer;
    private string _statusText = string.Empty;

    /// <inheritdoc />
    public override ApplicationScreen Id => ApplicationScreen.LoadGame;

    /// <summary>
    /// Creates the save-game list screen.
    /// </summary>
    /// <param name="shell">The navigation operations of the hosting application.</param>
    /// <param name="multiplayer">The controller that resumes a save.</param>
    /// <param name="mainMenu">The menu drawn behind the list.</param>
    /// <param name="logger">The logger of the hosting application.</param>
    internal LoadGameScreen(
        IApplicationShell shell,
        MultiplayerFlowController multiplayer,
        MainMenuScreen mainMenu,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(multiplayer);
        ArgumentNullException.ThrowIfNull(mainMenu);
        ArgumentNullException.ThrowIfNull(logger);
        _shell = shell;
        _multiplayer = multiplayer;
        _mainMenu = mainMenu;
        _logger = logger;
    }

    /// <summary>
    /// Creates the list graphics after the graphics device became available.
    /// </summary>
    /// <param name="graphicsDevice">The device the list textures are created on.</param>
    internal void LoadContent(GraphicsDevice graphicsDevice) =>
        _renderer = new LoadGameDialogRenderer(graphicsDevice);

    /// <summary>
    /// Reads the save directory before the list is shown.
    /// </summary>
    /// <remarks>
    /// The list is read on every open rather than cached. Autosaves appear while the player is
    /// elsewhere in the application, and a stale list would offer a save that is already gone.
    /// </remarks>
    internal void Open()
    {
        try
        {
            _entries = _multiplayer.SaveStore.List();
            _statusText = _entries.Count == 0
                ? "Autosaves appear here once a match has been running"
                : "Select a saved game to continue it";
        }
        catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
        {
            _logger.LogError(exception, "Could not list the save games");
            _entries = [];
            _statusText = GameText.Format("The save directory could not be read: {0}", exception.Message);
        }
    }

    /// <inheritdoc />
    public override void ProcessLeftClick(
        Point mousePosition,
        UiMetrics metrics)
    {
        if (LoadGameDialogRenderer.GetCloseButtonBounds(metrics)
            .Contains(mousePosition))
        {
            _shell.ReturnToMainMenu();
            return;
        }

        int rowCount = Math.Min(_entries.Count, LoadGameDialogRenderer.VisibleRowCount);
        for (int index = 0; index < rowCount; index++)
        {
            if (LoadGameDialogRenderer.GetRowBounds(metrics, index)
                .Contains(mousePosition))
            {
                Resume(_entries[index]);
                return;
            }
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
            _entries,
            _statusText,
            mousePosition,
            metrics);
    }

    /// <summary>
    /// Releases the generated list textures.
    /// </summary>
    public void Dispose() => _renderer?.Dispose();

    /// <summary>
    /// Reads and resumes one selected save.
    /// </summary>
    /// <param name="entry">The selected save.</param>
    /// <remarks>
    /// A save that cannot be resumed leaves the player on this screen with the reason, because
    /// the next save in the list may well work: a missing map, a damaged file, and a foreign
    /// format version all affect one entry rather than all of them.
    /// </remarks>
    private void Resume(GameSaveEntry entry)
    {
        try
        {
            _multiplayer.LoadMatch(GameSaveStore.Read(entry.Path));
        }
        catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
        {
            _logger.LogError(exception, "Could not resume the save game {SaveGamePath}", entry.Path);
            _statusText = RuntimeFailurePolicy.Describe(exception);
            _entries = _multiplayer.SaveStore.List();
        }
    }
}
