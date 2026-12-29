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

/// <summary>
/// Keeps player-written text within what the match interface font can draw.
/// </summary>
/// <remarks>
/// A sprite font throws on a character it has no glyph for, and a message comes from another
/// machine, so nothing it contains may be trusted to be drawable.
/// </remarks>
internal static class MatchText
{
    /// <summary>
    /// Gets whether the interface font has a glyph for one character.
    /// </summary>
    /// <param name="character">The character to inspect.</param>
    /// <returns>Whether the character lies in a region of <c>DefaultFont.spritefont</c>.</returns>
    internal static bool IsDrawable(char character) =>
        character is (>= ' ' and <= '~') or (>= '¡' and <= 'ÿ');

    /// <summary>
    /// Replaces every character the interface font cannot draw.
    /// </summary>
    /// <param name="text">The text to clean.</param>
    /// <returns>The text with a question mark in place of each undrawable character.</returns>
    internal static string Sanitize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return string.Create(text.Length, text, static (buffer, source) =>
        {
            for (int index = 0; index < source.Length; index++)
            {
                buffer[index] = IsDrawable(source[index]) ? source[index] : '?';
            }
        });
    }
}
