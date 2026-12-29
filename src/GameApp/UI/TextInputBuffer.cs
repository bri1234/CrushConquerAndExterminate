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

namespace GameApp.UI;

/// <summary>
/// Stores and edits the value and caret of one simple text input field.
/// </summary>
internal sealed class TextInputBuffer
{
    private int _selectionAnchor;

    /// <summary>Gets the current text value.</summary>
    internal string Value
    {
        get; private set;
    }

    /// <summary>Gets the zero-based caret position.</summary>
    internal int Caret
    {
        get; private set;
    }

    /// <summary>Gets the start of the current selection.</summary>
    internal int SelectionStart => Math.Min(Caret, _selectionAnchor);

    /// <summary>Gets the number of selected characters.</summary>
    internal int SelectionLength => Math.Abs(Caret - _selectionAnchor);

    /// <summary>Gets whether the input contains selected text.</summary>
    internal bool HasSelection => SelectionLength > 0;

    /// <summary>Gets the currently selected text.</summary>
    internal string SelectedText => Value.Substring(SelectionStart, SelectionLength);

    /// <summary>
    /// Creates a text input buffer with its caret at the end.
    /// </summary>
    /// <param name="initialValue">The initial value.</param>
    internal TextInputBuffer(string initialValue)
    {
        ArgumentNullException.ThrowIfNull(initialValue);
        Value = initialValue;
        Caret = initialValue.Length;
        _selectionAnchor = Caret;
    }

    /// <summary>
    /// Replaces the complete value and moves the caret to its end.
    /// </summary>
    /// <param name="value">The replacement value.</param>
    internal void SetValue(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        Value = value;
        Caret = value.Length;
        _selectionAnchor = Caret;
    }

    /// <summary>
    /// Moves the caret one character to the left and optionally extends the selection.
    /// </summary>
    /// <param name="extendSelection">Whether the current selection anchor remains fixed.</param>
    internal void MoveLeft(bool extendSelection = false)
    {
        Caret = !extendSelection && HasSelection
            ? SelectionStart
            : Math.Max(0, Caret - 1);
        CompleteNavigation(extendSelection);
    }

    /// <summary>
    /// Moves the caret one character to the right and optionally extends the selection.
    /// </summary>
    /// <param name="extendSelection">Whether the current selection anchor remains fixed.</param>
    internal void MoveRight(bool extendSelection = false)
    {
        Caret = !extendSelection && HasSelection
            ? SelectionStart + SelectionLength
            : Math.Min(Value.Length, Caret + 1);
        CompleteNavigation(extendSelection);
    }

    /// <summary>Moves the caret to the start of the value.</summary>
    /// <param name="extendSelection">Whether the current selection anchor remains fixed.</param>
    internal void MoveHome(bool extendSelection = false)
    {
        Caret = 0;
        CompleteNavigation(extendSelection);
    }

    /// <summary>Moves the caret to the end of the value.</summary>
    /// <param name="extendSelection">Whether the current selection anchor remains fixed.</param>
    internal void MoveEnd(bool extendSelection = false)
    {
        Caret = Value.Length;
        CompleteNavigation(extendSelection);
    }

    /// <summary>Selects the complete value.</summary>
    internal void SelectAll()
    {
        _selectionAnchor = 0;
        Caret = Value.Length;
    }

    /// <summary>Deletes the selection or the character at the caret.</summary>
    internal void Delete()
    {
        if (DeleteSelection())
        {
            return;
        }

        if (Caret < Value.Length)
        {
            Value = Value.Remove(Caret, 1);
        }
    }

    /// <summary>Deletes the current selection.</summary>
    /// <returns>Whether selected text was deleted.</returns>
    internal bool DeleteSelection()
    {
        if (!HasSelection)
        {
            return false;
        }

        int selectionStart = SelectionStart;
        Value = Value.Remove(selectionStart, SelectionLength);
        Caret = selectionStart;
        _selectionAnchor = Caret;
        return true;
    }

    /// <summary>
    /// Applies one typed character using field-specific limits.
    /// </summary>
    /// <param name="character">The typed character.</param>
    /// <param name="maximumLength">The maximum permitted length.</param>
    /// <param name="isAllowed">Determines whether a character may be inserted.</param>
    internal void ApplyCharacter(char character, int maximumLength, Func<char, bool> isAllowed)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumLength);
        ArgumentNullException.ThrowIfNull(isAllowed);

        if (character == '\b')
        {
            if (!DeleteSelection() && Caret > 0)
            {
                Value = Value.Remove(Caret - 1, 1);
                Caret--;
                _selectionAnchor = Caret;
            }

            return;
        }

        if (Value.Length - SelectionLength < maximumLength && isAllowed(character))
        {
            DeleteSelection();
            Value = Value.Insert(Caret, character.ToString());
            Caret++;
            _selectionAnchor = Caret;
        }
    }

    /// <summary>
    /// Inserts filtered text at the caret or replaces the current selection.
    /// </summary>
    /// <param name="text">The text to insert.</param>
    /// <param name="maximumLength">The maximum permitted length.</param>
    /// <param name="isAllowed">Determines whether a character may be inserted.</param>
    internal void ApplyText(string text, int maximumLength, Func<char, bool> isAllowed)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumLength);
        ArgumentNullException.ThrowIfNull(isAllowed);

        int availableLength = maximumLength - (Value.Length - SelectionLength);
        if (availableLength <= 0)
        {
            return;
        }

        string acceptedText = new(text
            .Where(isAllowed)
            .Take(availableLength)
            .ToArray());
        if (acceptedText.Length == 0)
        {
            return;
        }

        DeleteSelection();
        Value = Value.Insert(Caret, acceptedText);
        Caret += acceptedText.Length;
        _selectionAnchor = Caret;
    }

    /// <summary>
    /// Completes caret navigation and collapses the selection when it is not being extended.
    /// </summary>
    /// <param name="extendSelection">Whether the current selection anchor remains fixed.</param>
    private void CompleteNavigation(bool extendSelection)
    {
        if (!extendSelection)
        {
            _selectionAnchor = Caret;
        }
    }
}
