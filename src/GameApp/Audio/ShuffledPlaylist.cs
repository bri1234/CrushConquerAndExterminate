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

namespace GameApp.Audio;

/// <summary>
/// Returns every item once per randomly shuffled playlist cycle.
/// </summary>
/// <typeparam name="T">The playlist item type.</typeparam>
internal sealed class ShuffledPlaylist<T>
{
    private readonly List<T> _items;
    private readonly Random _random;
    private readonly IEqualityComparer<T> _comparer;
    private int _nextIndex;
    private T? _lastItem;
    private bool _hasLastItem;

    /// <summary>
    /// Creates a shuffled playlist containing the supplied items.
    /// </summary>
    /// <param name="items">The items played during each playlist cycle.</param>
    /// <param name="random">The random-number source used for shuffling.</param>
    /// <param name="comparer">The comparer used to avoid repeats between cycles.</param>
    internal ShuffledPlaylist(
        IEnumerable<T> items,
        Random? random = null,
        IEqualityComparer<T>? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        _items = [.. items];
        if (_items.Count == 0)
        {
            throw new ArgumentException("A playlist must contain at least one item.", nameof(items));
        }

        _random = random ?? Random.Shared;
        _comparer = comparer ?? EqualityComparer<T>.Default;
        Shuffle();
    }

    /// <summary>Gets the number of items in one playlist cycle.</summary>
    internal int Count => _items.Count;

    /// <summary>
    /// Gets the next item, reshuffling after every complete playlist cycle.
    /// </summary>
    /// <returns>The next playlist item.</returns>
    internal T Next()
    {
        if (_nextIndex == _items.Count)
        {
            Shuffle();
        }

        T item = _items[_nextIndex++];
        _lastItem = item;
        _hasLastItem = true;
        return item;
    }

    /// <summary>
    /// Applies a Fisher-Yates shuffle and prevents a repeat at the cycle boundary.
    /// </summary>
    private void Shuffle()
    {
        for (int i = _items.Count - 1; i > 0; i--)
        {
            int replacementIndex = _random.Next(i + 1);
            (_items[i], _items[replacementIndex]) = (_items[replacementIndex], _items[i]);
        }

        if (_items.Count > 1 &&
            _hasLastItem &&
            _comparer.Equals(_items[0], _lastItem!))
        {
            int replacementIndex = _random.Next(1, _items.Count);
            (_items[0], _items[replacementIndex]) = (_items[replacementIndex], _items[0]);
        }

        _nextIndex = 0;
    }
}
