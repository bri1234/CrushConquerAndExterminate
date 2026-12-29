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
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GameApp.Tests;

/// <summary>Verifies recovery decisions and their failure boundaries without graphical resources.</summary>
public sealed class ApplicationRecoveryControllerTests
{
    /// <summary>Restores the menu after an update or draw failure outside a running match.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailureOutsideMatchRestoresMenu(bool rendering)
    {
        var host = new TestApplicationRecoveryHost();
        var recovery = new ApplicationRecoveryController(host, NullLogger.Instance);

        HandleFailure(recovery, host, rendering);

        Assert.Equal(
            rendering ? ["restore drawing", "return", "menu status"] : new[] { "return", "menu status" },
            host.Actions);
        Assert.Equal("InvalidOperationException: frame failed", host.Message);
        Assert.False(recovery.IsMatchUpdateSuppressed);
        Assert.False(recovery.IsMinimalPresentation);
    }

    /// <summary>Allows render retries but prevents resuming a partially applied match update.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MatchFailureShowsDialogBeforeRequestingPause(bool rendering)
    {
        var host = new TestApplicationRecoveryHost { IsMatchRunning = true };
        var recovery = new ApplicationRecoveryController(host, NullLogger.Instance);

        HandleFailure(recovery, host, rendering);

        Assert.Equal(
            rendering ? ["restore drawing", "match error", "pause"] : new[] { "match error", "pause" },
            host.Actions);
        Assert.Equal("InvalidOperationException: frame failed", host.Message);
        Assert.Equal(rendering, host.CanResume);
        Assert.Equal(!rendering, recovery.IsMatchUpdateSuppressed);
        Assert.False(recovery.IsMinimalPresentation);
    }

    /// <summary>A broken error dialog falls back instead of trying to display another dialog.</summary>
    [Fact]
    public void ErrorDialogDrawFailureUsesMinimalPresentation()
    {
        var host = new TestApplicationRecoveryHost { IsMatchRunning = true };
        var recovery = new ApplicationRecoveryController(host, NullLogger.Instance);
        HandleFailure(recovery, host, rendering: false);
        host.Actions.Clear();

        recovery.HandleScreenDrawFailure(new InvalidOperationException("dialog failed"), host.RecoverDrawingState);

        Assert.Equal(new[] { "restore drawing" }, host.Actions);
        Assert.True(recovery.IsMatchUpdateSuppressed);
        Assert.True(recovery.IsMinimalPresentation);
        Assert.Equal("InvalidOperationException: dialog failed", recovery.MinimalPresentationMessage);
    }

    /// <summary>Update and draw failures share a budget that menu recovery cannot replenish.</summary>
    [Fact]
    public void SixteenthFailureStopsRegularRecovery()
    {
        var host = new TestApplicationRecoveryHost();
        var recovery = new ApplicationRecoveryController(host, NullLogger.Instance);
        for (int index = 0; index < 15; index++)
        {
            HandleFailure(recovery, host, rendering: index % 2 == 0);
            recovery.ResetMatchSuppression();
            Assert.False(recovery.IsMinimalPresentation);
        }

        host.Actions.Clear();
        HandleFailure(recovery, host, rendering: true);

        Assert.Equal(new[] { "restore drawing" }, host.Actions);
        Assert.True(recovery.IsMinimalPresentation);
        Assert.Equal("InvalidOperationException: frame failed", recovery.MinimalPresentationMessage);
    }

    /// <summary>A successfully started match receives the full recovery budget again.</summary>
    [Fact]
    public void SuccessfulMatchStartRenewsBudget()
    {
        var host = new TestApplicationRecoveryHost();
        var recovery = new ApplicationRecoveryController(host, NullLogger.Instance);
        for (int index = 0; index < 15; index++)
        {
            HandleFailure(recovery, host, rendering: false);
        }

        recovery.OnMatchStarted();

        for (int index = 0; index < 15; index++)
        {
            HandleFailure(recovery, host, rendering: false);
            Assert.False(recovery.IsMinimalPresentation);
        }

        HandleFailure(recovery, host, rendering: false);
        Assert.True(recovery.IsMinimalPresentation);
    }

    /// <summary>Leaving a failed match clears suppression for the next activity.</summary>
    [Fact]
    public void MatchTransitionClearsUpdateSuppression()
    {
        var host = new TestApplicationRecoveryHost { IsMatchRunning = true };
        var recovery = new ApplicationRecoveryController(host, NullLogger.Instance);
        HandleFailure(recovery, host, rendering: false);
        Assert.True(recovery.IsMatchUpdateSuppressed);

        recovery.ResetMatchSuppression();

        Assert.False(recovery.IsMatchUpdateSuppressed);
    }

    /// <summary>A failure around the screen bypasses regular recovery immediately.</summary>
    [Fact]
    public void FramePresentationFailureUsesMinimalPresentation()
    {
        var host = new TestApplicationRecoveryHost { IsMatchRunning = true };
        var recovery = new ApplicationRecoveryController(host, NullLogger.Instance);

        recovery.HandlePresentationFailure(new InvalidOperationException("presentation failed"));

        Assert.Empty(host.Actions);
        Assert.True(recovery.IsMinimalPresentation);
        Assert.Equal("InvalidOperationException: presentation failed", recovery.MinimalPresentationMessage);
    }

    /// <summary>Failed menu cleanup retains the original failure in the minimal presentation.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedMenuRecoveryUsesMinimalPresentation(bool rendering)
    {
        var host = new TestApplicationRecoveryHost { ReturnFailure = new IOException("cleanup failed") };
        var recovery = new ApplicationRecoveryController(host, NullLogger.Instance);

        HandleFailure(recovery, host, rendering);

        Assert.Equal(
            rendering ? ["restore drawing", "return", "select menu"] : new[] { "return", "select menu" },
            host.Actions);
        Assert.True(recovery.IsMinimalPresentation);
        Assert.Equal("InvalidOperationException: frame failed", recovery.MinimalPresentationMessage);
    }

    /// <summary>A failed pause request does not hide the error or permit an unsafe resume.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecoverablePauseFailureKeepsMatchError(bool rendering)
    {
        var host = new TestApplicationRecoveryHost
        {
            IsMatchRunning = true,
            PauseFailure = new IOException("pause failed"),
        };
        var recovery = new ApplicationRecoveryController(host, NullLogger.Instance);

        HandleFailure(recovery, host, rendering);

        Assert.True(host.HasMatchRuntimeError);
        Assert.Equal(rendering, host.CanResume);
        Assert.Equal(!rendering, recovery.IsMatchUpdateSuppressed);
        Assert.False(recovery.IsMinimalPresentation);
    }

    /// <summary>Fatal failures during cleanup or pause propagate through the recovery boundary.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FatalRecoveryFailureIsNotSwallowed(bool inMatch)
    {
        var fatal = new OutOfMemoryException("fatal failure");
        var host = new TestApplicationRecoveryHost
        {
            IsMatchRunning = inMatch,
            ReturnFailure = fatal,
            PauseFailure = fatal,
        };
        var recovery = new ApplicationRecoveryController(host, NullLogger.Instance);

        Exception thrown = Assert.Throws<OutOfMemoryException>(
            () => HandleFailure(recovery, host, rendering: false));

        Assert.Same(fatal, thrown);
        Assert.False(recovery.IsMinimalPresentation);
    }

    /// <summary>Reports a representative recoverable update or screen failure.</summary>
    private static void HandleFailure(
        ApplicationRecoveryController recovery,
        TestApplicationRecoveryHost host,
        bool rendering)
    {
        var exception = new InvalidOperationException("frame failed");
        if (rendering)
        {
            recovery.HandleScreenDrawFailure(exception, host.RecoverDrawingState);
        }
        else
        {
            recovery.HandleUpdateFailure(exception);
        }
    }
}
