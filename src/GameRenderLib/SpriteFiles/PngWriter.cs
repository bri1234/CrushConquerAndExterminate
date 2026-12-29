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
using System.IO.Compression;
using System.Text;

namespace GameCoreLib.SpriteFiles;

/// <summary>
/// Writes PNG images used by imported and portable game assets.
/// </summary>
public static class PngWriter
{
    private static readonly byte[] Signature = [137, 80, 78, 71, 13, 10, 26, 10];

    /// <summary>
    /// Reads and validates the fixed PNG signature and IHDR fields.
    /// </summary>
    /// <param name="data">The complete or leading PNG data.</param>
    /// <returns>The width, height, bit depth, and color type.</returns>
    internal static (int Width, int Height, byte BitDepth, byte ColorType) ReadInfo(ReadOnlySpan<byte> data)
    {
        const int requiredLength = 33;
        if (data.Length < requiredLength || !data[..Signature.Length].SequenceEqual(Signature))
        {
            throw new InvalidDataException("The image is not a valid PNG file.");
        }

        uint headerLength = BinaryPrimitives.ReadUInt32BigEndian(data[8..]);
        if (headerLength != 13 || !data.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            throw new InvalidDataException("The PNG does not begin with a valid IHDR chunk.");
        }

        int width = checked((int)BinaryPrimitives.ReadUInt32BigEndian(data[16..]));
        int height = checked((int)BinaryPrimitives.ReadUInt32BigEndian(data[20..]));
        if (width <= 0 || height <= 0)
        {
            throw new InvalidDataException("The PNG dimensions must be positive.");
        }

        return (width, height, data[24], data[25]);
    }

    /// <summary>
    /// Writes an eight-bit grayscale PNG whose samples represent palette indices.
    /// </summary>
    /// <param name="width">The image width in pixels.</param>
    /// <param name="height">The image height in pixels.</param>
    /// <param name="indices">The row-major eight-bit index samples.</param>
    /// <returns>The encoded PNG data.</returns>
    internal static byte[] WriteGrayscale8(int width, int height, ReadOnlySpan<byte> indices)
    {
        ValidateImageData(width, height, bytesPerPixel: 1, indices.Length);
        return Write(width, height, colorType: 0, bytesPerPixel: 1, indices);
    }

    /// <summary>
    /// Writes an eight-bit RGBA PNG.
    /// </summary>
    /// <param name="width">The image width in pixels.</param>
    /// <param name="height">The image height in pixels.</param>
    /// <param name="rgba">The row-major red, green, blue, and alpha samples.</param>
    /// <returns>The encoded PNG data.</returns>
    public static byte[] WriteRgba32(int width, int height, ReadOnlySpan<byte> rgba)
    {
        ValidateImageData(width, height, bytesPerPixel: 4, rgba.Length);
        return Write(width, height, colorType: 6, bytesPerPixel: 4, rgba);
    }

    /// <summary>
    /// Writes a complete eight-bit PNG stream.
    /// </summary>
    /// <param name="width">The image width in pixels.</param>
    /// <param name="height">The image height in pixels.</param>
    /// <param name="colorType">The PNG color type stored in the IHDR chunk.</param>
    /// <param name="bytesPerPixel">The number of source bytes stored for each pixel.</param>
    /// <param name="pixels">The unfiltered row-major pixel samples.</param>
    /// <returns>The encoded PNG data.</returns>
    private static byte[] Write(
        int width,
        int height,
        byte colorType,
        int bytesPerPixel,
        ReadOnlySpan<byte> pixels)
    {
        using var output = new MemoryStream();
        output.Write(Signature);

        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(header[4..], (uint)height);
        header[8] = 8;
        header[9] = colorType;
        header[10] = 0;
        header[11] = 0;
        header[12] = 0;
        WriteChunk(output, "IHDR", header);

        byte[] compressed = CompressScanlines(width, height, bytesPerPixel, pixels);
        WriteChunk(output, "IDAT", compressed);
        WriteChunk(output, "IEND", ReadOnlySpan<byte>.Empty);
        return output.ToArray();
    }

    /// <summary>
    /// Prepends a no-filter byte to each scanline and compresses the result with zlib.
    /// </summary>
    /// <param name="width">The image width in pixels.</param>
    /// <param name="height">The image height in pixels.</param>
    /// <param name="bytesPerPixel">The number of source bytes stored for each pixel.</param>
    /// <param name="pixels">The unfiltered row-major pixel samples.</param>
    /// <returns>The zlib-compressed PNG image data.</returns>
    private static byte[] CompressScanlines(
        int width,
        int height,
        int bytesPerPixel,
        ReadOnlySpan<byte> pixels)
    {
        int sourceStride = checked(width * bytesPerPixel);
        byte[] scanlines = new byte[checked((sourceStride + 1) * height)];
        for (int row = 0; row < height; row++)
        {
            int destinationOffset = row * (sourceStride + 1);
            scanlines[destinationOffset] = 0;
            pixels.Slice(row * sourceStride, sourceStride)
                .CopyTo(scanlines.AsSpan(destinationOffset + 1, sourceStride));
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(scanlines);
        }

        return compressed.ToArray();
    }

    /// <summary>
    /// Writes one PNG chunk including its length and CRC value.
    /// </summary>
    /// <param name="output">The PNG destination stream.</param>
    /// <param name="type">The four-character PNG chunk type.</param>
    /// <param name="data">The chunk payload.</param>
    private static void WriteChunk(Stream output, string type, ReadOnlySpan<byte> data)
    {
        byte[] typeBytes = Encoding.ASCII.GetBytes(type);
        if (typeBytes.Length != 4)
        {
            throw new ArgumentException("A PNG chunk type must contain exactly four ASCII characters.", nameof(type));
        }

        Span<byte> integer = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(integer, (uint)data.Length);
        output.Write(integer);
        output.Write(typeBytes);
        output.Write(data);

        uint crc = ComputeCrc(typeBytes, data);
        BinaryPrimitives.WriteUInt32BigEndian(integer, crc);
        output.Write(integer);
    }

    /// <summary>
    /// Computes the PNG CRC-32 value across a chunk type and payload.
    /// </summary>
    /// <param name="type">The four-byte chunk type.</param>
    /// <param name="data">The chunk payload.</param>
    /// <returns>The CRC-32 value.</returns>
    private static uint ComputeCrc(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        uint crc = uint.MaxValue;
        UpdateCrc(ref crc, type);
        UpdateCrc(ref crc, data);
        return crc ^ uint.MaxValue;
    }

    /// <summary>
    /// Updates a PNG CRC-32 accumulator with a byte sequence.
    /// </summary>
    /// <param name="crc">The CRC accumulator to update.</param>
    /// <param name="data">The bytes to include.</param>
    private static void UpdateCrc(ref uint crc, ReadOnlySpan<byte> data)
    {
        foreach (byte value in data)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                uint mask = (uint)-(int)(crc & 1);
                crc = (crc >> 1) ^ (0xEDB88320u & mask);
            }
        }
    }

    /// <summary>
    /// Validates image dimensions and the source buffer length.
    /// </summary>
    /// <param name="width">The image width in pixels.</param>
    /// <param name="height">The image height in pixels.</param>
    /// <param name="bytesPerPixel">The number of bytes stored for each pixel.</param>
    /// <param name="dataLength">The source buffer length in bytes.</param>
    private static void ValidateImageData(
        int width,
        int height,
        int bytesPerPixel,
        int dataLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bytesPerPixel);
        int expectedLength = checked(width * height * bytesPerPixel);
        if (dataLength != expectedLength)
        {
            throw new ArgumentException(
                $"The pixel buffer must contain exactly {expectedLength} bytes.",
                nameof(dataLength));
        }
    }
}
