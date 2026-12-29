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

using GameApp.Application;
using GameApp.GameScreen;
using GameApp.Multiplayer;
using GameApp.Networking;
using GameApp.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies the non-graphical state of the in-match screen controller.
/// </summary>
public sealed class MatchScreenControllerTests
{
    /// <summary>Escape closes chat only when no higher layer owns the keyboard.</summary>
    [Fact]
    public void ChatYieldsEscapeToTheVisibleDialog()
    {
        var dialogs = new MatchDialogController();
        Assert.True(dialogs.Layers(false, true).ChatFocused);
        dialogs.SynchronizePause(playing: true, paused: true);
        dialogs.ConfirmEnd(true);
        MatchLayers confirmation = dialogs.Layers(false, true);
        Assert.True(confirmation.ShowPopup);
        Assert.False(confirmation.ChatFocused);
        Assert.Equal(MatchDialog.Confirmation, confirmation.Active);
        Assert.False(dialogs.Layers(true, true).ShowPopup);
        Assert.False(dialogs.Layers(false, true, drawModalLayers: false).ShowPopup);

        dialogs.ShowError("draw", canRetry: true);
        Assert.Equal(new MatchLayers(MatchDialog.RuntimeError, false, false), dialogs.Layers(true, true, false));
        Assert.False(dialogs.CanResumeError(true, 2, 1));
        Assert.False(dialogs.CanResumeError(false, 1, 1));
        Assert.True(dialogs.CanResumeError(true, 1, 1));
    }

    /// <summary>A click through a confirmation cannot activate the save action behind it.</summary>
    [Fact]
    public void ConfirmationConsumesClicksUntilEscapeReturnsToThePopup()
    {
        var host = new TestMatchScreenHost();
        using var controller = new MatchScreenController(host);
        var viewport = new Viewport(0, 0, 1280, 720);
        var metrics = new UiMetrics(viewport, 1f);
        Point save = FindPopupItemCenter(viewport, GamePopupMenuItem.SaveGame);
        controller.ShowPopupMenu();
        controller.ProcessLeftClick(FindPopupItemCenter(viewport, GamePopupMenuItem.EndGame), metrics);
        controller.ProcessLeftClick(save, metrics);
        Assert.Equal(0, host.SaveMatchCount);
        controller.ProcessBackAction();
        controller.ProcessLeftClick(save, metrics);
        Assert.Equal(1, host.SaveMatchCount);
    }

    /// <summary>Retries a failed draw through the actual pause owner and the Continue button.</summary>
    [Fact]
    public void RenderFailurePausesTheSessionAndContinueRestoresGameplay()
    {
        using MultiplayerSession session = MultiplayerSession.StartLocal("Player", ["TIDAL REACH"]);
        session.EnsureLobbyOpponent();
        session.StartGame();
        using var controller = new MatchScreenController(new TestMatchScreenHost { Session = session });
        var host = new TestApplicationRecoveryHost
        {
            IsMatchRunning = true,
            ShowError = controller.ShowRuntimeError,
            Pause = () => session.RequestMatchPause(isPaused: true),
        };
        var recovery = new ApplicationRecoveryController(host, NullLogger.Instance);

        recovery.HandleScreenDrawFailure(new InvalidOperationException("test draw failure"), host.RecoverDrawingState);
        Assert.True(controller.HasRuntimeError);
        Assert.True(controller.SynchronizePauseUi());
        Assert.True(session.IsMatchPaused);
        Assert.False(recovery.IsMatchUpdateSuppressed);

        var metrics = new UiMetrics(new Viewport(0, 0, 1280, 720), 1f);
        Point retry = MatchRuntimeErrorDialogRenderer.GetActionBounds(metrics, 0).Center;
        controller.ProcessLeftClick(retry, metrics);

        Assert.False(controller.HasRuntimeError);
        Assert.False(session.IsMatchPaused);
        Assert.True(controller.SynchronizePauseUi());
        Assert.False(controller.IsModalVisible);
    }

    /// <summary>Network resume clears both menu layers even during end-game confirmation.</summary>
    [Fact]
    public void PauseAndDialogLayersFollowSessionTransitions()
    {
        var dialogs = new MatchDialogController();
        Assert.True(dialogs.SynchronizePause(playing: true, paused: true));
        dialogs.ConfirmEnd(true);
        Assert.True(dialogs.PopupVisible);
        Assert.Equal(MatchDialog.Confirmation, dialogs.Active(false));
        Assert.Equal(MatchDialog.Result, dialogs.Active(true));
        Assert.True(dialogs.SynchronizePause(playing: true, paused: false));
        Assert.Equal(MatchDialog.None, dialogs.Active(false));

        dialogs.ShowError("retry", canRetry: true);
        dialogs.SynchronizePause(playing: true, paused: true);
        Assert.Equal(MatchDialog.RuntimeError, dialogs.Active(true));
        Assert.False(dialogs.PopupVisible);
        dialogs.Retry();
        Assert.Equal(MatchDialog.Popup, dialogs.Active(false));
        dialogs.Reset();
        Assert.Equal(MatchDialog.None, dialogs.Active(false));
    }

    /// <summary>
    /// Makes a runtime error modal until per-match state is reset.
    /// </summary>
    [Fact]
    public void RuntimeErrorOwnsInputUntilReset()
    {
        using var controller = new MatchScreenController(new TestMatchScreenHost());

        controller.ShowRuntimeError("InvalidOperationException: test failure", canResume: true);

        Assert.True(controller.HasRuntimeError);
        Assert.True(controller.IsModalVisible);
        Assert.True(controller.IsMouseVisible);

        controller.Reset();

        Assert.False(controller.HasRuntimeError);
        Assert.False(controller.IsModalVisible);
    }

    /// <summary>
    /// Triggers a save from the in-match popup menu.
    /// </summary>
    /// <remarks>
    /// The popup holds the match in a synchronized pause, so the state cannot move while it is
    /// written, and the menu stays open so the player sees the confirmation.
    /// </remarks>
    [Fact]
    public void PopupMenuSaveEntryAsksTheHostToSave()
    {
        var host = new TestMatchScreenHost();
        using var controller = new MatchScreenController(host);
        var viewport = new Viewport(0, 0, 1280, 720);
        controller.ShowPopupMenu();

        controller.ProcessLeftClick(
            FindPopupItemCenter(viewport, GamePopupMenuItem.SaveGame),
            new UiMetrics(viewport, 1f));

        Assert.Equal(1, host.SaveMatchCount);
        Assert.True(controller.IsModalVisible);
    }

    /// <summary>
    /// Records and expires the save confirmation shown above the match.
    /// </summary>
    [Fact]
    public void SaveStatusExpiresOnItsOwn()
    {
        using var controller = new MatchScreenController(new TestMatchScreenHost());

        controller.SetSaveStatus("Saved as \"MLTI_02 00:03:00\"");

        Assert.Equal("Saved as \"MLTI_02 00:03:00\"", controller.SaveStatus);

        AdvanceUpdates(controller, TimeSpan.FromSeconds(5));

        Assert.Null(controller.SaveStatus);
    }

    /// <summary>Processes debug hotkeys on press edges and resets metrics only when showing the overlay.</summary>
    [Fact]
    public void PerformanceHotkeyOnlyTogglesOnNewPress()
    {
        var host = new TestMatchScreenHost();
        using var controller = new MatchScreenController(host);
        var pressed = new KeyboardEdge(new KeyboardState(Keys.F10), default);
        var held = new KeyboardEdge(new KeyboardState(Keys.F10), new KeyboardState(Keys.F10));

        UpdateWithKeyboard(controller, pressed);
        Assert.Equal(1, host.ResetPerformanceMetricsCount);

        UpdateWithKeyboard(controller, held);
        UpdateWithKeyboard(controller, pressed);
        Assert.Equal(1, host.ResetPerformanceMetricsCount);

        UpdateWithKeyboard(controller, pressed);
        Assert.Equal(2, host.ResetPerformanceMetricsCount);
    }

    /// <summary>Prevents modal or inactive frames from consuming match hotkeys or changing their toggle state.</summary>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    public void BlockedScreenDoesNotProcessPerformanceHotkey(bool isActive, bool showPopup, bool showError)
    {
        var host = new TestMatchScreenHost();
        using var controller = new MatchScreenController(host);
        if (showPopup)
        {
            controller.ShowPopupMenu();
        }

        if (showError)
        {
            controller.ShowRuntimeError("Test failure", canResume: true);
        }

        UpdateWithKeyboard(controller, new KeyboardEdge(new KeyboardState(Keys.F10), default), isActive);

        Assert.Equal(0, host.ResetPerformanceMetricsCount);
    }

    /// <summary>Advances one frame with the supplied keyboard edge and screen activation.</summary>
    private static void UpdateWithKeyboard(
        MatchScreenController controller,
        KeyboardEdge keyboard,
        bool isActive = true)
    {
        controller.Update(
            default,
            default,
            keyboard,
            isActive,
            new UiMetrics(new Viewport(0, 0, 1280, 720), 1f),
            TimeSpan.FromMilliseconds(16));
    }

    /// <summary>
    /// Finds the centre of the popup row carrying one action.
    /// </summary>
    /// <param name="viewport">The current game viewport.</param>
    /// <param name="item">The action to find.</param>
    /// <returns>The centre of the matching row.</returns>
    private static Point FindPopupItemCenter(Viewport viewport, GamePopupMenuItem item)
    {
        for (int index = 0; index < 8; index++)
        {
            Rectangle bounds = GamePopupMenuRenderer.GetItemBounds(new UiMetrics(viewport, 1f), index);
            if (GamePopupMenuRenderer.TryGetItem(new UiMetrics(viewport, 1f), bounds.Center, out GamePopupMenuItem found) &&
                found == item)
            {
                return bounds.Center;
            }
        }

        throw new InvalidOperationException($"The popup menu has no {item} row.");
    }

    /// <summary>
    /// Advances the controller by a span of frame updates.
    /// </summary>
    /// <param name="controller">The controller to advance.</param>
    /// <param name="duration">The simulated elapsed time.</param>
    private static void AdvanceUpdates(MatchScreenController controller, TimeSpan duration)
    {
        var frame = TimeSpan.FromMilliseconds(50);
        for (TimeSpan elapsed = TimeSpan.Zero; elapsed < duration; elapsed += frame)
        {
            controller.Update(
                default,
                default,
                new KeyboardEdge(default, default),
                isActiveScreen: false,
                new UiMetrics(new Viewport(0, 0, 1280, 720), 1f),
                frame);
        }
    }

    /// <summary>
    /// Supplies inert application services to controller state tests.
    /// </summary>
    private sealed class TestMatchScreenHost : IMatchScreenHost
    {
        /// <inheritdoc />
        public MultiplayerSession? Session { get; init; }

        /// <inheritdoc />
        public MapDragMode MapDragMode => MapDragMode.MoveViewport;

        public MinimapSize MinimapSize => MinimapSize.Normal;

        /// <inheritdoc />
        public FramePerformanceMetrics GetPerformanceMetrics() => default;

        /// <inheritdoc />
        public void ResetPerformanceMetrics() => ResetPerformanceMetricsCount++;

        /// <summary>Gets how often the performance overlay requested fresh measurements.</summary>
        public int ResetPerformanceMetricsCount
        {
            get; private set;
        }

        /// <inheritdoc />
        public void PlayUiSelectionSound()
        {
        }

        /// <inheritdoc />
        public void PlayUiRejectionSound()
        {
        }

        /// <inheritdoc />
        public void OpenSettings()
        {
        }

        /// <inheritdoc />
        public void ReturnToMainMenu()
        {
        }

        /// <summary>Gets how often the popup menu asked for a save.</summary>
        public int SaveMatchCount
        {
            get; private set;
        }

        /// <inheritdoc />
        public void SaveMatch() => SaveMatchCount++;
    }
}
