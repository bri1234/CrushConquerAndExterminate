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
using Microsoft.Xna.Framework;

namespace GameApp.Application;

/// <summary>Distinguishes deliberate exits from operating-system close requests.</summary>
internal sealed class ApplicationExitController(
    ScreenNavigator navigation, MultiplayerFlowController multiplayer, MatchScreenController match,
    MainMenuScreen mainMenu, Action exit)
{
    private bool _isApplicationExitRequested;

    /// <summary>
    /// Prevents the operating-system close control from terminating the process directly.
    /// </summary>
    /// <param name="sender">The game instance raising the exit request.</param>
    /// <param name="args">The cancelable exit request.</param>
    /// <remarks>
    /// Cancelling is only half an answer. A window that refuses to close and then does nothing
    /// visible is indistinguishable from one that has stopped responding, which is what every
    /// screen outside the main menu used to do, with Alt+F4 disabled on top of it. Each screen
    /// now answers: a running match offers its pause menu, and everything else steps back the
    /// way Escape does, towards the menu that holds Exit.
    /// </remarks>
    internal void OnGameExiting(object? sender, ExitingEventArgs args)
    {
        if (_isApplicationExitRequested)
        {
            return;
        }

        args.Cancel = true;
        if (multiplayer.Session?.Phase == MultiplayerSessionPhase.Playing)
        {
            AnswerCloseRequestDuringMatch();
            return;
        }

        if (navigation.Current != ApplicationScreen.MainMenu)
        {
            navigation.ProcessBackAction(RequestApplicationExit);
        }

        if (navigation.Current == ApplicationScreen.MainMenu)
        {
            mainMenu.SetStatus("Use Exit to close the game");
        }
    }

    /// <summary>
    /// Answers the close control while a match is running.
    /// </summary>
    /// <remarks>
    /// The match must not be lost to a stray click on the window frame, so the request becomes
    /// the synchronized pause and the popup that holds End Game. Stepping back the way Escape
    /// does would be wrong here: on an already paused match that means resume, which is the
    /// opposite of what the player just asked for.
    /// </remarks>
    private void AnswerCloseRequestDuringMatch()
    {
        if (!match.IsSynchronizedPauseActive)
        {
            multiplayer.Session?.RequestMatchPause(isPaused: true);
            return;
        }

        // Already paused, so the menu the player is asking for exists; the settings dialog may
        // simply be covering it.
        navigation.ShowPausedMatch();
    }

    /// <summary>
    /// Marks a deliberate in-game exit before asking MonoGame to close the application.
    /// </summary>
    internal void RequestApplicationExit()
    {
        _isApplicationExitRequested = true;
        exit();
    }
}
