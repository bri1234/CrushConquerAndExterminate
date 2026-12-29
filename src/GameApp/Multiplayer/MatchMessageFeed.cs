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
/// Holds the short-lived lines shown above the running match: chat and alliance news.
/// </summary>
internal sealed class MatchMessageFeed
{
    /// <summary>The number of lines shown at once; the oldest line makes room for a new one.</summary>
    internal const int MaximumLineCount = 6;

    /// <summary>How long one line stays on screen.</summary>
    internal static readonly TimeSpan LineDuration = TimeSpan.FromSeconds(12);

    private readonly List<Line> _lines = [];

    /// <summary>Gets the current lines from the oldest to the newest.</summary>
    internal IEnumerable<string> Lines => _lines.Select(line => line.Text);

    /// <summary>
    /// Adds one line to the feed.
    /// </summary>
    /// <param name="text">The line, which may hold text written on another machine.</param>
    internal void Add(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (_lines.Count == MaximumLineCount)
        {
            _lines.RemoveAt(0);
        }

        _lines.Add(new Line(MatchText.Sanitize(text), LineDuration));
    }

    /// <summary>
    /// Ages every line and removes those whose time is up.
    /// </summary>
    /// <param name="elapsed">The elapsed interface time.</param>
    internal void Update(TimeSpan elapsed)
    {
        for (int index = _lines.Count - 1; index >= 0; index--)
        {
            TimeSpan remaining = _lines[index].Remaining - elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                _lines.RemoveAt(index);
            }
            else
            {
                _lines[index] = _lines[index] with { Remaining = remaining };
            }
        }
    }

    /// <summary>Removes every line.</summary>
    internal void Clear() => _lines.Clear();

    /// <summary>
    /// One line of the feed.
    /// </summary>
    /// <param name="Text">The drawable text.</param>
    /// <param name="Remaining">The time left on screen.</param>
    private readonly record struct Line(string Text, TimeSpan Remaining);
}
