/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

using Microsoft.Extensions.Logging;

namespace GameApp.Application;

/// <summary>Coordinates bounded recovery from application update and rendering failures.</summary>
/// <remarks>
/// The host owns graphics and input. This controller owns the recovery budget, match update
/// suppression, and the decision to fall back to a minimal presentation.
/// </remarks>
internal sealed class ApplicationRecoveryController
{
    private const int MaximumHandledRuntimeFailures = 16;

    private readonly IApplicationRecoveryHost _host;
    private readonly ILogger _logger;
    private int _handledRuntimeFailureCount;

    /// <summary>Gets whether the failed match must no longer receive updates.</summary>
    internal bool IsMatchUpdateSuppressed { get; private set; }

    /// <summary>Gets whether only the minimal error presentation may run.</summary>
    internal bool IsMinimalPresentation { get; private set; }

    /// <summary>Gets the cause shown by the minimal error presentation.</summary>
    internal string? MinimalPresentationMessage { get; private set; }

    /// <summary>Connects recovery decisions to application navigation and logging.</summary>
    internal ApplicationRecoveryController(IApplicationRecoveryHost host, ILogger logger)
    {
        _host = host;
        _logger = logger;
    }

    /// <summary>Clears update suppression when leaving or preparing a match, without renewing the budget.</summary>
    internal void ResetMatchSuppression() => IsMatchUpdateSuppressed = false;

    /// <summary>Renews the recovery budget only after a match has successfully started.</summary>
    /// <remarks>Returning to a menu after a failure must not make repeating failures unbounded.</remarks>
    internal void OnMatchStarted() => _handledRuntimeFailureCount = 0;

    /// <summary>Stops an unsafe match update or restores the main menu after an update failure.</summary>
    internal void HandleUpdateFailure(Exception exception)
    {
        _handledRuntimeFailureCount++;
        if (FallBackIfBudgetExhausted(exception))
        {
            return;
        }

        if (_host.IsMatchRunning)
        {
            // A failed tick can leave partially applied simulation state. Automatic rollback
            // has already declined this failure, so the player must not resume the match.
            IsMatchUpdateSuppressed = true;
            ReportMatchFailure(exception, "update", canResume: false);
            return;
        }

        ReturnToMainMenuAfterFailure(exception, "update");
    }

    /// <summary>Restores drawing state and chooses a safe response to a screen renderer failure.</summary>
    /// <param name="exception">The exception raised by the screen renderer.</param>
    /// <param name="recoverDrawingState">Closes an unfinished batch and restores the viewport scissor.</param>
    internal void HandleScreenDrawFailure(Exception exception, Action recoverDrawingState)
    {
        _handledRuntimeFailureCount++;
        recoverDrawingState();
        if (FallBackIfBudgetExhausted(exception))
        {
            return;
        }

        if (_host.HasMatchRuntimeError)
        {
            _logger.LogError(exception, "The in-match error dialog could not be drawn");
            UseMinimalPresentation(exception);
            return;
        }

        if (_host.IsMatchRunning)
        {
            // Rendering does not mutate simulation state, so retrying it is safe.
            ReportMatchFailure(exception, "render", canResume: true);
            return;
        }

        ReturnToMainMenuAfterFailure(exception, "render");
    }

    /// <summary>Falls back directly when the frame surrounding the active screen fails.</summary>
    internal void HandlePresentationFailure(Exception exception)
    {
        _handledRuntimeFailureCount++;
        _logger.LogError(exception, "An exception interrupted the frame presentation");
        UseMinimalPresentation(exception);
    }

    /// <summary>Stops regular recovery once repeated failures have exhausted the shared budget.</summary>
    private bool FallBackIfBudgetExhausted(Exception exception)
    {
        if (_handledRuntimeFailureCount < MaximumHandledRuntimeFailures)
        {
            return false;
        }

        _logger.LogError(
            exception,
            "The recovery budget of {Budget} failures is used up; " +
            "falling back to the plain presentation",
            MaximumHandledRuntimeFailures);
        UseMinimalPresentation(exception);
        return true;
    }

    /// <summary>Records the reason and switches to the last-resort presentation.</summary>
    private void UseMinimalPresentation(Exception exception)
    {
        IsMinimalPresentation = true;
        MinimalPresentationMessage = RuntimeFailurePolicy.Describe(exception);
    }

    /// <summary>Restores the menu and falls back to minimal presentation if cleanup also fails.</summary>
    private void ReturnToMainMenuAfterFailure(Exception exception, string operation)
    {
        _logger.LogError(
            exception,
            "An exception interrupted the {Operation} outside a running match; " +
            "returning to the main menu",
            operation);
        try
        {
            _host.ReturnToMainMenu();
            _host.SetMainMenuStatus(RuntimeFailurePolicy.Describe(exception));
        }
        catch (Exception returnException) when (RuntimeFailurePolicy.IsRecoverable(returnException))
        {
            _logger.LogError(returnException, "Could not return to the main menu after a failure");
            _host.SelectMainMenu();
            UseMinimalPresentation(exception);
        }
    }

    /// <summary>Shows the match failure and attempts synchronized pause without hiding a pause failure.</summary>
    private void ReportMatchFailure(Exception exception, string operation, bool canResume)
    {
        _logger.LogError(
            exception,
            "An exception interrupted the in-match {Operation}; requesting synchronized pause",
            operation);
        _host.ShowMatchRuntimeError(RuntimeFailurePolicy.Describe(exception), canResume);

        try
        {
            _host.RequestMatchPause();
        }
        catch (Exception pauseException) when (RuntimeFailurePolicy.IsRecoverable(pauseException))
        {
            _logger.LogError(
                pauseException,
                "Could not request synchronized pause after an in-match exception");
        }
    }
}
