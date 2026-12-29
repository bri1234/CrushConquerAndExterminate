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

using GameApp.Multiplayer;
using GameApp.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Application.Screens;

/// <summary>
/// Draws the main menu and executes its entries.
/// </summary>
internal sealed class MainMenuScreen : ApplicationScreenBase, IDisposable
{
    /// <summary>The main menu entries in display order.</summary>
    internal static readonly string[] MenuItems =
    [
        "Start Single Player",
        "Start Multi Player",
        "Load Game",
        "Settings",
        "Controls",
        "Credits",
        "Exit",
    ];

    private readonly ControlsDialog _controls = new();
    private readonly IApplicationShell _shell;
    private readonly MultiplayerFlowController _multiplayer;
    private IndustrialMenuRenderer? _renderer;

    /// <summary>Gets the status line below the menu entries.</summary>
    internal string Status { get; private set; } = "Choose an option";

    /// <summary>Gets the optional asset-loading fraction shown below the menu.</summary>
    internal float? LoadingProgress
    {
        get; private set;
    }

    /// <inheritdoc />
    public override ApplicationScreen Id => ApplicationScreen.MainMenu;

    /// <summary>
    /// Creates the main menu screen.
    /// </summary>
    /// <param name="shell">The navigation operations of the hosting application.</param>
    /// <param name="multiplayer">The controller preparing the connection screen.</param>
    internal MainMenuScreen(IApplicationShell shell, MultiplayerFlowController multiplayer)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(multiplayer);
        _shell = shell;
        _multiplayer = multiplayer;
    }

    /// <summary>
    /// Creates the menu graphics after the graphics device became available.
    /// </summary>
    /// <param name="graphicsDevice">The device the menu textures are created on.</param>
    /// <param name="content">The content manager used to load the menu background.</param>
    internal void LoadContent(GraphicsDevice graphicsDevice, ContentManager content) =>
        _renderer = new IndustrialMenuRenderer(graphicsDevice, content);

    /// <summary>
    /// Replaces the status line below the menu entries.
    /// </summary>
    /// <param name="status">The new status text.</param>
    internal void SetStatus(string status)
    {
        ArgumentNullException.ThrowIfNull(status);
        Status = status;
    }

    /// <summary>
    /// Sets the asset-loading fraction shown in the status plate.
    /// </summary>
    /// <param name="progress">The fraction from zero to one, or nothing to hide the bar.</param>
    internal void SetLoadingProgress(float? progress)
    {
        if (progress is < 0f or > 1f || float.IsNaN(progress ?? 0f))
        {
            throw new ArgumentOutOfRangeException(nameof(progress));
        }

        LoadingProgress = progress;
    }

    /// <inheritdoc />
    public override void ProcessLeftClick(
        Point mousePosition,
        UiMetrics metrics)
    {
        if (_controls.HandleClick(metrics, mousePosition) || _renderer is null)
        {
            return;
        }

        for (int index = 0; index < MenuItems.Length; index++)
        {
            if (!IndustrialMenuRenderer.GetButtonBounds(metrics, index)
                .Contains(mousePosition))
            {
                continue;
            }

            Execute(MenuItems[index]);
            break;
        }
    }

    /// <inheritdoc />
    public override void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Point mousePosition,
        UiMetrics metrics)
    {
        if (_controls.IsOpen)
        {
            _controls.Draw(spriteBatch, font, metrics, mousePosition);
            return;
        }

        _renderer?.Draw(
            spriteBatch,
            font,
            MenuItems,
            Status,
            LoadingProgress,
            mousePosition,
            metrics);
    }

    /// <summary>Dismisses the control reference without exiting the game.</summary>
    internal bool CloseControls() => _controls.Close();

    /// <summary>
    /// Draws the menu as an inactive background behind a modal dialog.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void DrawAsBackground(
        SpriteBatch spriteBatch,
        SpriteFont font,
        UiMetrics metrics) =>
        Draw(spriteBatch, font, new Point(-1, -1), metrics);

    /// <summary>
    /// Releases the generated menu textures.
    /// </summary>
    public void Dispose() => _renderer?.Dispose();

    /// <summary>
    /// Executes one selected menu entry.
    /// </summary>
    /// <param name="menuItem">The label of the selected entry.</param>
    private void Execute(string menuItem)
    {
        switch (menuItem)
        {
            case "Start Single Player":
                StartSinglePlayer();
                break;
            case "Start Multi Player":
                _shell.Navigate(ApplicationScreen.MultiplayerSetup);
                _multiplayer.PrepareSetupScreen();
                break;
            case "Load Game":
                _shell.OpenLoadGame();
                break;
            case "Settings":
                _shell.OpenSettings();
                break;
            case "Controls":
                _controls.IsOpen = true;
                break;
            case "Credits":
                _shell.Navigate(ApplicationScreen.Credits);
                break;
            case "Exit":
                _shell.RequestExit();
                break;
            default:
                Status = $"{menuItem} is not implemented yet";
                break;
        }
    }

    /// <summary>
    /// Opens the single-player lobby and reports a failure below the menu entries.
    /// </summary>
    private void StartSinglePlayer()
    {
        try
        {
            _multiplayer.StartSinglePlayer();
        }
        catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
        {
            Status = exception.Message;
        }
    }
}
