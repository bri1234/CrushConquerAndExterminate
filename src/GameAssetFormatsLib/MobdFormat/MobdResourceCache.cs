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

namespace GameAssetFormatsLib.MobdFormat;

/// <summary>
/// Shares immutable decoded image and palette buffers referenced repeatedly by one MOBD entry.
/// </summary>
internal sealed class MobdResourceCache
{
    private readonly Dictionary<(int Position, uint Flags), ImageData> _images = [];
    private readonly Dictionary<int, PaletteData> _palettes = [];

    /// <summary>Gets previously decoded image data.</summary>
    /// <param name="position">The image position within the MOBD entry.</param>
    /// <param name="flags">The raster flags affecting the decoded pixels.</param>
    /// <param name="data">Receives the cached image data.</param>
    /// <returns><see langword="true"/> when the image was already decoded.</returns>
    internal bool TryGetImage(int position, uint flags, out ImageData data) =>
        _images.TryGetValue((position, flags), out data);

    /// <summary>Adds decoded image data.</summary>
    /// <param name="position">The image position within the MOBD entry.</param>
    /// <param name="flags">The raster flags affecting the decoded pixels.</param>
    /// <param name="data">The decoded image data.</param>
    internal void AddImage(int position, uint flags, ImageData data) =>
        _images.Add((position, flags), data);

    /// <summary>Gets previously decoded palette data.</summary>
    /// <param name="position">The palette position within the MOBD entry.</param>
    /// <param name="data">Receives the cached palette data.</param>
    /// <returns><see langword="true"/> when the palette was already decoded.</returns>
    internal bool TryGetPalette(int position, out PaletteData data) =>
        _palettes.TryGetValue(position, out data);

    /// <summary>Adds decoded palette data.</summary>
    /// <param name="position">The palette position within the MOBD entry.</param>
    /// <param name="data">The decoded palette data.</param>
    internal void AddPalette(int position, PaletteData data) =>
        _palettes.Add(position, data);

    /// <summary>Contains one immutable decoded MOBD image.</summary>
    /// <param name="Width">The image width.</param>
    /// <param name="Height">The image height.</param>
    /// <param name="Pixels">The row-major palette indices.</param>
    /// <param name="Has256Colors">Whether the 256-color encoding was used.</param>
    /// <param name="MaxPixelValue">The largest palette index in the image.</param>
    internal readonly record struct ImageData(
        int Width,
        int Height,
        byte[] Pixels,
        bool Has256Colors,
        int MaxPixelValue);

    /// <summary>Contains one immutable decoded MOBD palette.</summary>
    /// <param name="ColorsRgb">The palette colors in RGB order.</param>
    /// <param name="ColorsBgr">The palette colors in BGR order.</param>
    internal readonly record struct PaletteData(uint[] ColorsRgb, uint[] ColorsBgr);
}
