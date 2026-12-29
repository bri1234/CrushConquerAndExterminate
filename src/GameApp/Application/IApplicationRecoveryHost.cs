/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

namespace GameApp.Application;

/// <summary>Provides navigation and match actions needed after a runtime failure.</summary>
internal interface IApplicationRecoveryHost
{
    /// <summary>Gets whether a match with an active session is currently on screen.</summary>
    bool IsMatchRunning { get; }

    /// <summary>Gets whether the match error dialog is already visible.</summary>
    bool HasMatchRuntimeError { get; }

    /// <summary>Stops the current activity and restores the main menu.</summary>
    void ReturnToMainMenu();

    /// <summary>Selects the main menu without retrying failed session cleanup.</summary>
    void SelectMainMenu();

    /// <summary>Shows the failure description in the main menu.</summary>
    void SetMainMenuStatus(string message);

    /// <summary>Shows a modal match error and whether the player may resume.</summary>
    void ShowMatchRuntimeError(string message, bool canResume);

    /// <summary>Requests a synchronized pause of the active match.</summary>
    void RequestMatchPause();
}
