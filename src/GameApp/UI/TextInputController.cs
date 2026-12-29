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

using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework.Input;

namespace GameApp.UI;

/// <summary>
/// Applies caret navigation, deletion, and clipboard shortcuts to a focused text input field.
/// </summary>
/// <param name="logger">The logger recording recoverable clipboard failures.</param>
internal sealed class TextInputController(ILogger logger)
{
    private readonly ILogger _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    /// <summary>
    /// Applies clipboard shortcuts and caret navigation to the focused input.
    /// </summary>
    /// <param name="input">The focused text input buffer.</param>
    /// <param name="keyboard">The keyboard state of the current and previous frame.</param>
    /// <param name="paste">Applies filtered clipboard text to the focused field.</param>
    internal void ProcessKeys(TextInputBuffer input, KeyboardEdge keyboard, Action<string> paste)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(paste);
        if (ProcessClipboardShortcuts(input, keyboard, paste))
        {
            return;
        }

        Navigate(input, keyboard);
    }

    /// <summary>
    /// Applies keyboard navigation to a text input buffer.
    /// </summary>
    /// <param name="input">The input buffer to edit.</param>
    /// <param name="keyboard">The keyboard state of the current and previous frame.</param>
    private static void Navigate(TextInputBuffer input, KeyboardEdge keyboard)
    {
        bool extendSelection = keyboard.IsShiftDown;
        if (keyboard.IsNewPress(Keys.Left))
        {
            input.MoveLeft(extendSelection);
        }
        else if (keyboard.IsNewPress(Keys.Right))
        {
            input.MoveRight(extendSelection);
        }
        else if (keyboard.IsNewPress(Keys.Home))
        {
            input.MoveHome(extendSelection);
        }
        else if (keyboard.IsNewPress(Keys.End))
        {
            input.MoveEnd(extendSelection);
        }
        else if (keyboard.IsNewPress(Keys.Delete))
        {
            input.Delete();
        }
    }

    /// <summary>
    /// Processes select-all, copy, cut, and paste shortcuts for one focused input.
    /// </summary>
    /// <param name="input">The focused text input.</param>
    /// <param name="keyboard">The keyboard state of the current and previous frame.</param>
    /// <param name="paste">Applies filtered clipboard text to the focused field.</param>
    /// <returns>Whether a clipboard shortcut was handled.</returns>
    private bool ProcessClipboardShortcuts(
        TextInputBuffer input,
        KeyboardEdge keyboard,
        Action<string> paste)
    {
        if (!keyboard.IsClipboardModifierDown)
        {
            return false;
        }

        if (keyboard.IsNewPress(Keys.A))
        {
            input.SelectAll();
            return true;
        }

        if (keyboard.IsNewPress(Keys.C))
        {
            if (input.HasSelection)
            {
                TrySetClipboardText(input.SelectedText);
            }

            return true;
        }

        if (keyboard.IsNewPress(Keys.X))
        {
            if (input.HasSelection && TrySetClipboardText(input.SelectedText))
            {
                input.DeleteSelection();
            }

            return true;
        }

        if (keyboard.IsNewPress(Keys.V))
        {
            if (TryGetClipboardText(out string text))
            {
                paste(text);
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// Reads clipboard text and records recoverable platform errors.
    /// </summary>
    /// <param name="text">Receives clipboard text when available.</param>
    /// <returns>Whether clipboard text was read successfully.</returns>
    private bool TryGetClipboardText(out string text)
    {
        try
        {
            text = SdlTextClipboard.GetText();
            return true;
        }
        catch (Exception exception) when (IsClipboardException(exception))
        {
            _logger.LogWarning(exception, "Could not read text from the system clipboard");
            text = string.Empty;
            return false;
        }
    }

    /// <summary>
    /// Writes clipboard text and records recoverable platform errors.
    /// </summary>
    /// <param name="text">The selected text to copy.</param>
    /// <returns>Whether the text was written successfully.</returns>
    private bool TrySetClipboardText(string text)
    {
        try
        {
            SdlTextClipboard.SetText(text);
            return true;
        }
        catch (Exception exception) when (IsClipboardException(exception))
        {
            _logger.LogWarning(exception, "Could not write text to the system clipboard");
            return false;
        }
    }

    /// <summary>
    /// Determines whether a clipboard failure is recoverable by the application.
    /// </summary>
    /// <param name="exception">The clipboard exception to classify.</param>
    /// <returns>Whether the exception represents unavailable clipboard integration.</returns>
    private static bool IsClipboardException(Exception exception) =>
        exception is InvalidOperationException or PlatformNotSupportedException or
            DllNotFoundException or EntryPointNotFoundException or BadImageFormatException;
}
