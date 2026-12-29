/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

using GameApp.Application;

namespace GameApp.Tests;

/// <summary>Records recovery actions without creating a window, graphics device, or network session.</summary>
internal sealed class TestApplicationRecoveryHost : IApplicationRecoveryHost
{
    /// <inheritdoc />
    public bool IsMatchRunning { get; set; }

    /// <inheritdoc />
    public bool HasMatchRuntimeError { get; private set; }

    /// <summary>Optionally forwards the error to the match screen under test.</summary>
    internal Action<string, bool>? ShowError { get; init; }

    /// <summary>Optionally requests a pause from a running session.</summary>
    internal Action? Pause { get; init; }

    /// <summary>Gets the ordered actions taken by recovery.</summary>
    internal List<string> Actions { get; } = new();

    /// <summary>Gets the last failure description shown in the menu or match.</summary>
    internal string? Message { get; private set; }

    /// <summary>Gets whether the last match error allowed resuming.</summary>
    internal bool CanResume { get; private set; }

    /// <summary>Gets or sets the failure injected into normal menu cleanup.</summary>
    internal Exception? ReturnFailure { get; set; }

    /// <summary>Gets or sets the failure injected into synchronized pause.</summary>
    internal Exception? PauseFailure { get; set; }

    /// <inheritdoc />
    public void ReturnToMainMenu()
    {
        Actions.Add("return");
        if (ReturnFailure is not null)
        {
            throw ReturnFailure;
        }

        IsMatchRunning = false;
    }

    /// <inheritdoc />
    public void SelectMainMenu() => Actions.Add("select menu");

    /// <inheritdoc />
    public void SetMainMenuStatus(string message)
    {
        Actions.Add("menu status");
        Message = message;
    }

    /// <inheritdoc />
    public void ShowMatchRuntimeError(string message, bool canResume)
    {
        Actions.Add("match error");
        HasMatchRuntimeError = true;
        Message = message;
        CanResume = canResume;
        ShowError?.Invoke(message, canResume);
    }

    /// <inheritdoc />
    public void RequestMatchPause()
    {
        Actions.Add("pause");
        if (PauseFailure is not null)
        {
            throw PauseFailure;
        }

        Pause?.Invoke();
    }

    /// <summary>Records restoration of drawing state before any navigation or dialog action.</summary>
    internal void RecoverDrawingState() => Actions.Add("restore drawing");
}
