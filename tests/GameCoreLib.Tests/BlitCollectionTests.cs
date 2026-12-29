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

using System.Buffers.Binary;
using System.Text;
using GameAssetFormatsLib.BlitFormat;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies decoding of faction-interface BLIT collections.
/// </summary>
public sealed class BlitCollectionTests
{
    /// <summary>
    /// Reads a selected collection slot and converts RGB555 indices to RGBA pixels.
    /// </summary>
    [Fact]
    public void ReadUncompressedDecodesSelectedBlitCollection()
    {
        const int collectionOffset = 4;
        const int imageOffset = 32;
        const int paletteOffset = 64;
        const int exportTableOffset = 600;
        const int exportDirectoryOffset = 700;
        var data = new byte[720];

        WriteInt32(data, 0, exportDirectoryOffset);
        WriteInt32(data, collectionOffset, 1);
        WriteInt32(data, collectionOffset + 4, -1);
        WriteInt32(data, collectionOffset + 8, paletteOffset);
        Encoding.ASCII.GetBytes("8TLB").CopyTo(data, collectionOffset + 12);
        WriteInt32(data, collectionOffset + 16, imageOffset);

        WriteInt32(data, imageOffset, 2);
        WriteInt32(data, imageOffset + 4, 1);
        data[imageOffset + 16] = 1;
        data[imageOffset + 17] = 2;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(paletteOffset + 2), 0x7c00);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(paletteOffset + 4), 0x001f);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(paletteOffset + 258), 0x03e0);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(paletteOffset + 260), 0x7fe0);

        WriteInt32(data, exportTableOffset + 2 * sizeof(uint), collectionOffset);
        Encoding.ASCII.GetBytes("BLIT").CopyTo(data, exportDirectoryOffset);
        WriteInt32(data, exportDirectoryOffset + 4, exportTableOffset);

        BlitCollection collection = BlitCollection.ReadUncompressed(data, 2);

        BlitImage image = Assert.Single(collection.Images);
        Assert.Equal(2, image.Width);
        Assert.Equal(1, image.Height);
        Assert.Equal(new byte[] { 1, 2 }, image.PaletteIndices.ToArray());
        Assert.Equal(
            new byte[] { 255, 0, 0, 255, 0, 0, 255, 255 },
            image.RgbaPixels.ToArray());
        Assert.Equal(
            new byte[] { 0, 255, 0, 255, 255, 255, 0, 255 },
            image.CreateRgbaPixels(0x80));
        Assert.Equal(
            new byte[] { 0, 255, 0, 255, 0, 0, 255, 255 },
            image.CreateRgbaPixels(new Dictionary<byte, byte> { [1] = 129 }));
    }

    /// <summary>
    /// Writes one signed little-endian value into a synthetic container.
    /// </summary>
    /// <param name="data">The destination byte array.</param>
    /// <param name="offset">The destination offset.</param>
    /// <param name="value">The value to write.</param>
    private static void WriteInt32(byte[] data, int offset, int value) =>
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset), value);
}
