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
using GameApp.Multiplayer;
using GameApp.Networking;

namespace GameApp.Application;

/// <summary>Routes back, settings and synchronized pause transitions.</summary>
internal sealed class ScreenNavigator(
    SettingsScreenController settingsScreen, MatchScreenController match, MultiplayerFlowController multiplayer,
    TestArenaScreen testArena, BotArenaSetupScreen botArenaSetup, TestArenaMode testArenaMode, MainMenuScreen mainMenu,
    ApplicationRecoveryController recovery)
{
    /// <summary>Gets the screen currently receiving input.</summary>
    internal ApplicationScreen Current { get; private set; }

    /// <summary>Selects a screen after its controller has prepared it.</summary>
    internal void Navigate(ApplicationScreen screen) => Current = screen;

    /// <summary>
    /// Stops any multiplayer endpoint and returns to the main menu.
    /// </summary>
    internal void ReturnToMainMenu()
    {
        recovery.ResetMatchSuppression();
        testArena.Reset();
        multiplayer.Stop();
        multiplayer.ClearFocus();
        Current = ApplicationScreen.MainMenu;
        mainMenu.SetStatus("Choose an option");
    }

    /// <summary>Returns to bot configuration or the main menu after a failed arena start.</summary>
    internal void HandleArenaFailure(string message)
    {
        testArena.Reset();
        if (testArenaMode == TestArenaMode.Bot)
        {
            Current = ApplicationScreen.BotArenaSetup;
            botArenaSetup.SetStatus(message);
        }
        else
        {
            Current = ApplicationScreen.MainMenu;
            mainMenu.SetStatus(message);
        }
    }

    /// <summary>Follows session changes before routing input to the current screen.</summary>
    internal void UpdateSession(Action enterMatch)
    {
        SynchronizeMatchPauseUi();
        if (Current == ApplicationScreen.MultiplayerLobby &&
            multiplayer.Session?.Phase == MultiplayerSessionPhase.Playing)
        {
            enterMatch();
        }

        if (Current == ApplicationScreen.ResumeLobby && multiplayer.Session is null)
        {
            // The restored session ended before it could continue, which happens when the peer
            // that was expected disconnects for good. Waiting on a screen with nothing behind it
            // would leave the player stuck.
            ReturnToMainMenu();
        }
    }

    /// <summary>Shows the paused match again when another screen covered it.</summary>
    internal void ShowPausedMatch()
    {
        Current = ApplicationScreen.MultiplayerGame;
        match.ShowPopupMenu();
    }

    /// <summary>Remembers the current screen before opening settings.</summary>
    internal void OpenSettings()
    {
        settingsScreen.Open(Current);
        Current = ApplicationScreen.Settings;
    }

    /// <summary>
    /// Applies the host's canonical pause state to the local interface.
    /// </summary>
    private void SynchronizeMatchPauseUi()
    {
        bool wasPaused = match.IsSynchronizedPauseActive;
        if (!match.SynchronizePauseUi())
        {
            return;
        }

        if (!wasPaused)
        {
            settingsScreen.PrepareForMatchPause();
        }

        Current = ApplicationScreen.MultiplayerGame;
    }

    /// <summary>Restores the covered screen or the synchronized pause menu.</summary>
    internal void CloseSettings(ApplicationScreen returnScreen)
    {
        if (match.IsSynchronizedPauseActive)
        {
            ShowPausedMatch();
            return;
        }

        Current = returnScreen;
    }

    /// <summary>
    /// Handles escape or gamepad-back according to the active screen.
    /// </summary>
    internal void ProcessBackAction(Action requestExit)
    {
        if (Current == ApplicationScreen.MultiplayerGame)
        {
            match.ProcessBackAction();
            return;
        }

        if (Current == ApplicationScreen.MainMenu)
        {
            requestExit();
            return;
        }

        if (Current is ApplicationScreen.Credits or ApplicationScreen.LoadGame
            or ApplicationScreen.ResumeLobby)
        {
            ReturnToMainMenu();
            return;
        }

        if (Current == ApplicationScreen.Settings)
        {
            settingsScreen.Close();
            return;
        }

        if (Current == ApplicationScreen.TestArena && testArenaMode == TestArenaMode.Bot)
        {
            testArena.Reset();
            botArenaSetup.PrepareReturn();
            Current = ApplicationScreen.BotArenaSetup;
            return;
        }

        if (Current == ApplicationScreen.MultiplayerLobby && multiplayer.CloseMapPicker())
        {
            return;
        }

        if (Current == ApplicationScreen.MultiplayerJoin)
        {
            multiplayer.ReturnFromJoinToSetup();
            return;
        }

        ReturnToMainMenu();
    }
}
