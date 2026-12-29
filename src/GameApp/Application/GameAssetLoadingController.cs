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

using GameApp.Application.Screens;
using GameApp.Assets;
using GameApp.Audio;
using GameApp.Multiplayer;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Extensions.Logging;

namespace GameApp.Application;

/// <summary>Coordinates loading and replacement of runtime assets.</summary>
internal sealed class GameAssetLoadingController(
    GameAssetLoader assets, MainMenuScreen mainMenu, SettingsScreenController settingsScreen,
    MatchScreenController match, GameAudioController audio, BotArenaSetupScreen botArenaSetup, ILogger logger)
{
    /// <summary>
    /// Loads the configured asset source during application startup.
    /// </summary>
    internal void BeginLoadingConfiguredGameAssets()
    {
        try
        {
            assets.BeginLoad();
            UpdateAssetLoadingProgress();
            mainMenu.SetStatus("Loading game data");
        }
        catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
        {
            ReportFailedGameAssets(exception);
        }
    }

    /// <summary>Copies the latest thread-safe asset progress into the main-menu view state.</summary>
    internal void UpdateAssetLoadingProgress() =>
        mainMenu.SetLoadingProgress(assets.Progress?.Fraction);

    /// <summary>
    /// Creates the runtime textures of a finished background asset load.
    /// </summary>
    /// <param name="device">The graphics device used to upload textures.</param>
    /// <param name="waitForCompletion">
    /// Whether to block until the background load finished, which the first match start needs.
    /// </param>
    internal void CompleteGameAssetLoading(GraphicsDevice device, bool waitForCompletion)
    {
        try
        {
            bool loaded = waitForCompletion
                ? assets.WaitForLoad(device)
                : assets.TryCompleteLoad(device);
            if (loaded)
            {
                mainMenu.SetStatus("Choose an option");
            }
        }
        catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
        {
            ReportFailedGameAssets(exception);
        }
    }

    /// <summary>Reports a failure of the required project data.</summary>
    private void ReportFailedGameAssets(Exception exception)
    {
        logger.LogWarning(exception, "Could not load game data");
        mainMenu.SetLoadingProgress(null);
        mainMenu.SetStatus("Game data could not be loaded.");
        settingsScreen.SetStatus(exception.Message);
    }

    /// <summary>
    /// Propagates a replaced runtime asset set to the renderer and the sound player.
    /// </summary>
    /// <param name="replacement">The newly loaded asset set.</param>
    internal void OnGameAssetsReplaced(GameAssetSet replacement)
    {
        match.InvalidateGameAssets();
        audio.SetArchive(replacement.Sounds);
        botArenaSetup.State.SetAvailableMaps(replacement.MultiplayerMapNames);
    }
}
