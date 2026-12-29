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

namespace GameCoreLib.Map.Analysis;

/// <summary>Tracks growing watershed basins and their peaks with a union-find structure.</summary>
internal sealed class WatershedBasins
{
    private readonly List<int> _parents = [0];
    private readonly List<int> _tileCounts = [0];
    private readonly List<int> _highestAltitudes = [0];
    private readonly List<int> _highestTiles = [0];

    /// <summary>Creates a basin containing only its peak tile.</summary>
    /// <param name="tile">The row-major index of the peak tile.</param>
    /// <param name="altitude">The altitude of the peak tile.</param>
    /// <returns>The positive basin identifier.</returns>
    internal int Add(int tile, int altitude)
    {
        int basin = _parents.Count;
        _parents.Add(basin);
        _tileCounts.Add(1);
        _highestAltitudes.Add(altitude);
        _highestTiles.Add(tile);
        return basin;
    }

    /// <summary>Gets the representative identifier of the merged basin.</summary>
    /// <param name="basin">Any identifier that was assigned to the basin.</param>
    /// <returns>The representative basin identifier.</returns>
    internal int Find(int basin)
    {
        while (_parents[basin] != basin)
        {
            _parents[basin] = _parents[_parents[basin]];
            basin = _parents[basin];
        }

        return basin;
    }

    /// <summary>Counts one more tile in a basin whose peak is already known.</summary>
    /// <param name="basin">The basin receiving the tile.</param>
    internal void AddTile(int basin) => _tileCounts[Find(basin)]++;

    /// <summary>Merges two basins, keeping the larger one as representative.</summary>
    /// <param name="first">The first basin.</param>
    /// <param name="second">The second basin.</param>
    /// <returns>The representative identifier of the merged basin.</returns>
    internal int Union(int first, int second)
    {
        first = Find(first);
        second = Find(second);
        if (first == second)
        {
            return first;
        }

        if (_tileCounts[second] > _tileCounts[first])
        {
            (first, second) = (second, first);
        }

        _parents[second] = first;
        _tileCounts[first] += _tileCounts[second];
        if (_highestAltitudes[second] > _highestAltitudes[first] ||
            (_highestAltitudes[second] == _highestAltitudes[first] &&
                _highestTiles[second] < _highestTiles[first]))
        {
            _highestAltitudes[first] = _highestAltitudes[second];
            _highestTiles[first] = _highestTiles[second];
        }

        return first;
    }

    /// <summary>Gets the number of tiles in a basin.</summary>
    /// <param name="basin">Any identifier of the basin.</param>
    /// <returns>The tile count.</returns>
    internal int GetTileCount(int basin) => _tileCounts[Find(basin)];

    /// <summary>Gets the highest altitude in a basin.</summary>
    /// <param name="basin">Any identifier of the basin.</param>
    /// <returns>The peak altitude.</returns>
    internal int GetHighestAltitude(int basin) => _highestAltitudes[Find(basin)];

    /// <summary>Gets the first tile with the highest altitude in a basin.</summary>
    /// <param name="basin">Any identifier of the basin.</param>
    /// <returns>The row-major index of the peak tile.</returns>
    internal int GetHighestTile(int basin) => _highestTiles[Find(basin)];
}
