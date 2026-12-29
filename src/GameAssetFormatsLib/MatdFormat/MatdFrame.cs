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

using GameAssetFormatsLib.Helper;

namespace GameAssetFormatsLib.MatdFormat;

/// <summary>
/// Represents one frame and its CRPS raster data in a MATD material.
/// </summary>
public sealed class MatdFrame
{
    private const uint CrpsRasterType = 0x53505243;

    /// <summary>
    /// Gets the absolute frame offset within the decompressed container data.
    /// </summary>
    public int ContainerOffset
    {
        get; private set;
    }

    /// <summary>
    /// Gets the horizontal drawing origin.
    /// </summary>
    public int OriginX
    {
        get; private set;
    }

    /// <summary>
    /// Gets the vertical drawing origin.
    /// </summary>
    public int OriginY
    {
        get; private set;
    }

    /// <summary>
    /// Gets the reserved third coordinate value stored by the frame.
    /// </summary>
    public int ReservedZ
    {
        get; private set;
    }

    /// <summary>
    /// Gets the raw auxiliary pointer stored by the frame.
    /// </summary>
    public uint AuxiliaryPointer
    {
        get; private set;
    }

    /// <summary>
    /// Gets the raw frame flags or reserved value.
    /// </summary>
    public int ReservedOrFlags
    {
        get; private set;
    }

    /// <summary>
    /// Gets the raw attachment-point pointer stored by the frame.
    /// </summary>
    public uint AttachmentPointsPointer
    {
        get; private set;
    }

    /// <summary>
    /// Gets the raw CRPS raster flags.
    /// </summary>
    public uint RasterFlags
    {
        get; private set;
    }

    /// <summary>
    /// Gets the local CRPS color table.
    /// </summary>
    public MatdColorTable ColorTable { get; private set; } = new();

    /// <summary>
    /// Gets the raw 8-bit material image.
    /// </summary>
    public MatdImage Image { get; private set; } = new();

    /// <summary>
    /// Reads a MATD frame.
    /// </summary>
    public void Read(byte[] data, int framePosition, int fileOffset)
    {
        ArgumentNullException.ThrowIfNull(data);

        ContainerOffset = checked(fileOffset + framePosition);
        OriginX = data.ReadInt32LE(framePosition);
        OriginY = data.ReadInt32LE(framePosition + 4);
        ReservedZ = data.ReadInt32LE(framePosition + 8);
        uint rasterPointer = data.ReadUInt32LE(framePosition + 12);
        AuxiliaryPointer = data.ReadUInt32LE(framePosition + 16);
        ReservedOrFlags = data.ReadInt32LE(framePosition + 20);
        AttachmentPointsPointer = data.ReadUInt32LE(framePosition + 24);

        ReadRaster(data, GetRelativePosition(rasterPointer, fileOffset, data.Length), fileOffset);
    }

    /// <summary>
    /// Reads the raster descriptor, color table, and indexed image of the frame.
    /// </summary>
    /// <param name="data">The raw MATD entry data.</param>
    /// <param name="rasterPosition">The raster descriptor position relative to the entry.</param>
    /// <param name="fileOffset">The MATD entry offset in the container.</param>
    private void ReadRaster(byte[] data, int rasterPosition, int fileOffset)
    {
        uint rasterType = data.ReadUInt32LE(rasterPosition);
        if (rasterType != CrpsRasterType)
        {
            throw new InvalidDataException($"Invalid MATD raster type at position {rasterPosition}.");
        }

        RasterFlags = data.ReadUInt32LE(rasterPosition + 4);
        uint colorTablePointer = data.ReadUInt32LE(rasterPosition + 8);
        uint imagePointer = data.ReadUInt32LE(rasterPosition + 12);

        ColorTable = new MatdColorTable();
        ColorTable.Read(data, GetRelativePosition(colorTablePointer, fileOffset, data.Length));

        Image = new MatdImage();
        Image.Read(data, GetRelativePosition(imagePointer, fileOffset, data.Length));
    }

    /// <summary>
    /// Converts and validates an absolute container pointer as an entry-relative position.
    /// </summary>
    /// <param name="pointer">The absolute container pointer.</param>
    /// <param name="fileOffset">The MATD entry offset in the container.</param>
    /// <param name="dataLength">The length of the MATD entry.</param>
    /// <returns>The validated entry-relative position.</returns>
    private static int GetRelativePosition(uint pointer, int fileOffset, int dataLength)
    {
        long position = (long)pointer - fileOffset;
        if (position < 0 || position >= dataLength)
        {
            throw new InvalidDataException($"Invalid MATD pointer: {pointer}.");
        }

        return (int)position;
    }
}
