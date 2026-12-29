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

namespace GameApp.Multiplayer;

/// <summary>
/// Holds the message line the local player is typing during a match.
/// </summary>
internal sealed class MatchChatInput
{
    /// <summary>Maximum message length.</summary>
    internal const int MaximumLength = 45;

    /// <summary>Gets the buffer behind the message line.</summary>
    internal TextInputBuffer Buffer { get; } = new(string.Empty);

    /// <summary>
    /// Applies one typed character.
    /// </summary>
    /// <param name="character">The typed character.</param>
    internal void ApplyCharacter(char character) =>
        Buffer.ApplyCharacter(character, MaximumLength, MatchText.IsDrawable);

    /// <summary>
    /// Applies pasted text.
    /// </summary>
    /// <param name="text">The clipboard text.</param>
    internal void ApplyText(string text) =>
        Buffer.ApplyText(text, MaximumLength, MatchText.IsDrawable);

    /// <summary>
    /// Takes the finished message and empties the line for the next one.
    /// </summary>
    /// <returns>The message, or <see langword="null"/> when nothing but blanks was typed.</returns>
    internal string? TakeMessage()
    {
        string message = Buffer.Value.Trim();
        Buffer.SetValue(string.Empty);
        return message.Length == 0 ? null : message;
    }

    /// <summary>Discards whatever has been typed so far.</summary>
    internal void Clear() => Buffer.SetValue(string.Empty);
}
