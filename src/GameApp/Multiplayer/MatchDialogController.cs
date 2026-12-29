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

namespace GameApp.Multiplayer;

/// <summary>Identifies the layer that receives match input.</summary>
internal enum MatchDialog
{
    None,
    Popup,
    Confirmation,
    Result,
    RuntimeError,
}

/// <summary>Describes the visible layers and the owner of keyboard input.</summary>
internal readonly record struct MatchLayers(MatchDialog Active, bool ShowPopup, bool ShowChat)
{
    /// <summary>Gets whether the chat line can consume keys, including Escape.</summary>
    internal bool ChatFocused => ShowChat && Active == MatchDialog.None;
}

/// <summary>Tracks local dialog state while the network session owns the pause.</summary>
internal sealed class MatchDialogController
{
    internal bool IsPaused { get; private set; }
    internal bool PopupVisible { get; private set; }
    internal bool ConfirmationVisible { get; private set; }
    internal string? Error { get; private set; }
    internal bool CanRetry { get; private set; }

    /// <summary>Resolves the top layer without hiding the popup behind a confirmation.</summary>
    internal MatchDialog Active(bool hasResult)
    {
        if (Error is not null) return MatchDialog.RuntimeError;
        if (hasResult) return MatchDialog.Result;
        if (ConfirmationVisible) return MatchDialog.Confirmation;
        return PopupVisible ? MatchDialog.Popup : MatchDialog.None;
    }

    /// <summary>Resolves the visible stack, including the menu behind a confirmation.</summary>
    internal MatchLayers Layers(bool hasResult, bool chatOpen, bool drawModalLayers = true)
    {
        if (Error is not null)
        {
            return new(MatchDialog.RuntimeError, false, false);
        }

        MatchDialog active = drawModalLayers ? Active(hasResult) : MatchDialog.None;
        bool showPopup = PopupVisible && active is MatchDialog.Popup or MatchDialog.Confirmation;
        return new(active, showPopup, chatOpen);
    }

    /// <summary>Allows retry only for the local owner of a recoverable pause.</summary>
    internal bool CanResumeError(bool paused, int? pausedBy, int localPlayer) =>
        CanRetry && paused && pausedBy == localPlayer;

    /// <summary>Clears the previous match's dialogs.</summary>
    internal void Reset()
    {
        IsPaused = false;
        PopupVisible = false;
        ConfirmationVisible = false;
        Error = null;
        CanRetry = false;
    }

    /// <summary>Responds to a change in the session pause without requesting one.</summary>
    internal bool SynchronizePause(bool playing, bool paused)
    {
        if (!playing)
        {
            IsPaused = false;
            return false;
        }

        if (IsPaused == paused) return false;

        IsPaused = paused;
        PopupVisible = paused && Error is null;
        if (!paused) ConfirmationVisible = false;
        return true;
    }

    /// <summary>Shows the pause menu or covers it with settings.</summary>
    internal void ShowPopup(bool visible) => PopupVisible = visible;

    /// <summary>Opens or dismisses the confirmation above the pause menu.</summary>
    internal void ConfirmEnd(bool visible) => ConfirmationVisible = visible;

    /// <summary>Suspends other dialogs until retry or reset.</summary>
    internal void ShowError(string message, bool canRetry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        Error = message;
        CanRetry = canRetry;
        PopupVisible = false;
        ConfirmationVisible = false;
    }

    /// <summary>Restores the pause menu while waiting for the host to resume.</summary>
    internal void Retry()
    {
        Error = null;
        CanRetry = false;
        PopupVisible = true;
    }
}
