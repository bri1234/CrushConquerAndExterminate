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

using GameApp.UI;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies simple text editing independently from the MonoGame window.
/// </summary>
public sealed class TextInputBufferTests
{
    /// <summary>
    /// Inserts and removes characters at the current caret.
    /// </summary>
    [Fact]
    public void CharactersAreEditedAtCaret()
    {
        var buffer = new TextInputBuffer("ac");
        buffer.MoveLeft();

        buffer.ApplyCharacter('b', 3, char.IsLetter);
        Assert.Equal("abc", buffer.Value);
        Assert.Equal(2, buffer.Caret);

        buffer.ApplyCharacter('\b', 3, char.IsLetter);
        Assert.Equal("ac", buffer.Value);
        Assert.Equal(1, buffer.Caret);
    }

    /// <summary>
    /// Enforces the supplied character filter and maximum length.
    /// </summary>
    [Fact]
    public void CharacterRulesAreEnforced()
    {
        var buffer = new TextInputBuffer("12");

        buffer.ApplyCharacter('x', 3, char.IsDigit);
        buffer.ApplyCharacter('3', 2, char.IsDigit);

        Assert.Equal("12", buffer.Value);
        Assert.Equal(2, buffer.Caret);
    }

    /// <summary>
    /// Keeps caret movement and forward deletion inside the value.
    /// </summary>
    [Fact]
    public void NavigationStaysInsideValue()
    {
        var buffer = new TextInputBuffer("abc");
        buffer.MoveHome();
        buffer.MoveLeft();
        buffer.Delete();
        Assert.Equal("bc", buffer.Value);
        Assert.Equal(0, buffer.Caret);

        buffer.MoveEnd();
        buffer.MoveRight();
        buffer.Delete();
        Assert.Equal("bc", buffer.Value);
        Assert.Equal(2, buffer.Caret);
    }

    /// <summary>
    /// Replaces a value and places the caret after its final character.
    /// </summary>
    [Fact]
    public void SetValueMovesCaretToEnd()
    {
        var buffer = new TextInputBuffer("old");
        buffer.MoveHome();

        buffer.SetValue("new value");

        Assert.Equal("new value", buffer.Value);
        Assert.Equal(9, buffer.Caret);
    }

    /// <summary>
    /// Extends a selection with caret navigation and replaces it with typed text.
    /// </summary>
    [Fact]
    public void SelectionIsExtendedAndReplacedByTypedText()
    {
        var buffer = new TextInputBuffer("abcd");
        buffer.MoveHome();
        buffer.MoveRight(extendSelection: true);
        buffer.MoveRight(extendSelection: true);

        Assert.True(buffer.HasSelection);
        Assert.Equal(0, buffer.SelectionStart);
        Assert.Equal(2, buffer.SelectionLength);
        Assert.Equal("ab", buffer.SelectedText);

        buffer.ApplyCharacter('x', 4, char.IsLetter);

        Assert.Equal("xcd", buffer.Value);
        Assert.Equal(1, buffer.Caret);
        Assert.False(buffer.HasSelection);
    }

    /// <summary>
    /// Filters pasted characters, observes the maximum length, and replaces a selection.
    /// </summary>
    [Fact]
    public void PastedTextUsesFieldRulesAndMaximumLength()
    {
        var buffer = new TextInputBuffer("old");
        buffer.SelectAll();

        buffer.ApplyText("12x345", 4, char.IsDigit);

        Assert.Equal("1234", buffer.Value);
        Assert.Equal(4, buffer.Caret);
        Assert.False(buffer.HasSelection);
    }

    /// <summary>
    /// Deletes a reverse selection and collapses the caret at its start.
    /// </summary>
    [Fact]
    public void ReverseSelectionCanBeDeleted()
    {
        var buffer = new TextInputBuffer("abcd");
        buffer.MoveLeft(extendSelection: true);
        buffer.MoveLeft(extendSelection: true);

        bool deleted = buffer.DeleteSelection();

        Assert.True(deleted);
        Assert.Equal("ab", buffer.Value);
        Assert.Equal(2, buffer.Caret);
        Assert.False(buffer.HasSelection);
    }

    /// <summary>
    /// Collapses a selection toward the requested navigation direction.
    /// </summary>
    [Fact]
    public void NavigationWithoutShiftCollapsesSelection()
    {
        var buffer = new TextInputBuffer("abcd");
        buffer.MoveLeft(extendSelection: true);
        buffer.MoveLeft(extendSelection: true);

        buffer.MoveLeft();
        Assert.Equal(2, buffer.Caret);
        Assert.False(buffer.HasSelection);

        buffer.SelectAll();
        buffer.MoveRight();
        Assert.Equal(4, buffer.Caret);
        Assert.False(buffer.HasSelection);
    }
}
