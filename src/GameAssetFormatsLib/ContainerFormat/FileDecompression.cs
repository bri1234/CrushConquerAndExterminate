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

namespace GameAssetFormatsLib.ContainerFormat;

/// <summary>
/// Decompresses asset files.
/// </summary>
public class FileDecompression
{
    /// <summary>
    /// Loads and decompresses a file.
    /// </summary>
    /// <param name="filePath">Path to the compressed file.</param>
    /// <returns>The decompressed data.</returns>
    public static byte[] LoadAndUncompressFile(string filePath)
    {
        using FileStream file = File.OpenRead(filePath);
        using BinaryReader reader = new(file);

        ReadHeader(reader, out var uncompressedSize, out _, out _);

        var uncompressedData = UncompressBody(reader, uncompressedSize);

        if (uncompressedData.Length != uncompressedSize)
        {
            throw new InvalidDataException($"Uncompressed data size mismatch. Expected: {uncompressedSize}, Actual: {uncompressedData.Length}");
        }

        return uncompressedData;
    }

    /// <summary>
    /// Reads the file header.
    /// </summary>
    /// <param name="reader">Reader positioned at the file header.</param>
    /// <param name="uncompressedSize">Receives the uncompressed file size.</param>
    /// <param name="version">Receives the file version.</param>
    /// <param name="timestamp">Receives the file timestamp.</param>
    private static void ReadHeader(BinaryReader reader, out uint uncompressedSize, out uint version, out uint timestamp)
    {
        version = reader.ReadUInt32();
        timestamp = reader.ReadUInt32();
        uncompressedSize = BinaryPrimitives.ReverseEndianness(reader.ReadUInt32());
        var rrlcSize = reader.ReadUInt32();
    }

    /// <summary>
    /// Decompresses all body chunks.
    /// </summary>
    /// <param name="reader">Reader positioned at the file body.</param>
    /// <param name="uncompressedSize">Expected decompressed size.</param>
    /// <returns>The decompressed data.</returns>
    private static byte[] UncompressBody(BinaryReader reader, uint uncompressedSize)
    {
        if (uncompressedSize > int.MaxValue)
        {
            throw new InvalidDataException($"The uncompressed size {uncompressedSize} exceeds the supported maximum.");
        }

        byte[] uncompressedData = new byte[uncompressedSize];
        int writePosition = 0;

        while (writePosition < uncompressedData.Length)
        {
            uint chunkUncompressedSize = reader.ReadUInt32();
            uint chunkCompressedSize = reader.ReadUInt32();

            if (chunkUncompressedSize == 0)
            {
                throw new InvalidDataException("A chunk cannot have an uncompressed size of zero.");
            }

            int remainingSize = uncompressedData.Length - writePosition;
            if (chunkUncompressedSize > remainingSize)
            {
                throw new InvalidDataException("The chunk exceeds the uncompressed file size declared in the header.");
            }

            int expectedChunkSize = (int)chunkUncompressedSize;

            if (chunkCompressedSize == chunkUncompressedSize)
            {
                ReadUncompressedData(reader, uncompressedData, writePosition, expectedChunkSize);
                writePosition += expectedChunkSize;
            }
            else
            {
                ReadCompressedData(reader, uncompressedData, ref writePosition, chunkCompressedSize, expectedChunkSize);
            }
        }

        return uncompressedData;
    }

    /// <summary>
    /// Copies an uncompressed chunk into the output buffer.
    /// </summary>
    /// <param name="reader">Reader positioned at the chunk data.</param>
    /// <param name="destination">Destination buffer.</param>
    /// <param name="index">Start index in the destination buffer.</param>
    /// <param name="count">Number of bytes to copy.</param>
    private static void ReadUncompressedData(BinaryReader reader, byte[] destination, int index, int count)
    {
        int bytesRead = 0;

        while (bytesRead < count)
        {
            int currentReadCount = reader.Read(destination, index + bytesRead, count - bytesRead);

            if (currentReadCount == 0)
            {
                throw new EndOfStreamException($"Could not read {count} bytes of uncompressed chunk data.");
            }

            bytesRead += currentReadCount;
        }
    }

    /// <summary>
    /// Decodes a compressed chunk into the output buffer.
    /// </summary>
    /// <param name="reader">Reader positioned at the compressed chunk.</param>
    /// <param name="uncompressedData">Destination buffer.</param>
    /// <param name="writePosition">Current write position in the destination buffer.</param>
    /// <param name="compressedSize">Compressed chunk size.</param>
    /// <param name="uncompressedSize">Expected decompressed chunk size.</param>
    private static void ReadCompressedData(BinaryReader reader, byte[] uncompressedData, ref int writePosition, uint compressedSize, int uncompressedSize)
    {
        int startWritePosition = writePosition;
        uint bytesRead = 0;

        while (bytesRead < compressedSize)
        {
            EnsureCompressedBytesAvailable(bytesRead, compressedSize, sizeof(ushort));

            ushort bitMasks = reader.ReadUInt16();
            bytesRead += sizeof(ushort);

            for (int bitIndex = 0; bitIndex < 16 && bytesRead < compressedSize; bitIndex++)
            {
                if ((bitMasks & (1 << bitIndex)) == 0)
                {
                    EnsureCompressedBytesAvailable(bytesRead, compressedSize, sizeof(byte));
                    EnsureChunkOutputAvailable(writePosition - startWritePosition, uncompressedSize, sizeof(byte));

                    uncompressedData[writePosition++] = reader.ReadByte();
                    bytesRead += sizeof(byte);
                }
                else
                {
                    EnsureCompressedBytesAvailable(bytesRead, compressedSize, 2);

                    byte sizeAndOffset = reader.ReadByte();
                    byte offsetLowByte = reader.ReadByte();
                    bytesRead += 2;

                    int readSize = 1 + (sizeAndOffset & 0x0f);
                    int readOffset = ((sizeAndOffset & 0xf0) << 4) | offsetLowByte;

                    if (readOffset == 0 || readOffset > writePosition)
                    {
                        throw new InvalidDataException($"Invalid compressed-data offset {readOffset} at output position {writePosition}.");
                    }

                    EnsureChunkOutputAvailable(writePosition - startWritePosition, uncompressedSize, readSize);

                    for (int index = 0; index < readSize; index++)
                    {
                        uncompressedData[writePosition] = uncompressedData[writePosition - readOffset];
                        writePosition++;
                    }
                }
            }
        }

        int actualUncompressedSize = writePosition - startWritePosition;
        if (actualUncompressedSize != uncompressedSize)
        {
            throw new InvalidDataException(
                "The uncompressed chunk size does not match the size declared in its header.");
        }
    }

    /// <summary>
    /// Ensures that an encoded value fits in the compressed chunk.
    /// </summary>
    /// <param name="bytesRead">Number of consumed bytes.</param>
    /// <param name="compressedSize">Total compressed chunk size.</param>
    /// <param name="requiredBytes">Number of bytes required for the next value.</param>
    private static void EnsureCompressedBytesAvailable(uint bytesRead, uint compressedSize, uint requiredBytes)
    {
        if (requiredBytes > compressedSize - bytesRead)
        {
            throw new InvalidDataException("The compressed chunk ends in the middle of an encoded value.");
        }
    }

    /// <summary>
    /// Ensures that decoded data fits in the output chunk.
    /// </summary>
    /// <param name="bytesWritten">Number of decoded bytes.</param>
    /// <param name="uncompressedSize">Expected decompressed chunk size.</param>
    /// <param name="requiredBytes">Number of bytes produced by the next value.</param>
    private static void EnsureChunkOutputAvailable(int bytesWritten, int uncompressedSize, int requiredBytes)
    {
        if (requiredBytes > uncompressedSize - bytesWritten)
        {
            throw new InvalidDataException("The compressed chunk produces more data than declared in its header.");
        }
    }
}
