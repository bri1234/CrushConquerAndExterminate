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

namespace GameAssetFormatsLib.MobdFormat;

/// <summary>
/// Represents indexed pixel data stored in a MOBD frame.
/// </summary>
public sealed class MobdImage
{
    private byte[] _pixels = [];

    /// <summary>
    /// Initializes an empty MOBD image.
    /// </summary>
    public MobdImage(int animationIndex, int frameIndex, int spriteId, Faction faction, string spriteName = "")
    {
        AnimationIndex = animationIndex;
        FrameIndex = frameIndex;
        SpriteId = spriteId;
        SpriteName = spriteName;
        Faction = faction;
    }

    /// <summary>
    /// Gets the image width in pixels.
    /// </summary>
    public int Width
    {
        get; private set;
    }

    /// <summary>
    /// Gets the image height in pixels.
    /// </summary>
    public int Height
    {
        get; private set;
    }

    /// <summary>
    /// Gets the palette indices stored row by row.
    /// </summary>
    public ReadOnlyMemory<byte> Pixels => _pixels;

    /// <summary>
    /// Gets whether pixel indices use the 256-color encoding.
    /// </summary>
    public bool Has256Colors
    {
        get; private set;
    }

    /// <summary>
    /// Gets the animation index.
    /// </summary>
    public int AnimationIndex
    {
        get;
    }

    /// <summary>
    /// Gets the frame index.
    /// </summary>
    public int FrameIndex
    {
        get;
    }

    /// <summary>
    /// Gets the optional MOBD container index.
    /// </summary>
    public int SpriteId
    {
        get;
    }

    /// <summary>
    /// Gets the optional MOBD file name.
    /// </summary>
    public string SpriteName
    {
        get;
    }

    /// <summary>
    /// Gets the faction identifier.
    /// </summary>
    public Faction Faction
    {
        get;
    }

    /// <summary>
    /// Gets the highest palette index used by the image.
    /// </summary>
    public int MaxPixelValue
    {
        get; private set;
    }

    /// <summary>
    /// Gets the number of colors in the local palette.
    /// </summary>
    public int LocalPaletteColorCount
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether some pixels require an external palette.
    /// </summary>
    public bool NeedsExternalPalette
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether the image uses a team-color index space.
    /// </summary>
    public bool UsesTeamPaletteIndexSpace
    {
        get; private set;
    }

    /// <summary>
    /// Gets the required team palette name.
    /// </summary>
    public string? RequiredTeamPaletteName
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether faction-specific team palettes can be used.
    /// </summary>
    public bool CanUseTeamPalette
    {
        get; private set;
    }

    /// <summary>
    /// Gets a palette index at a pixel position.
    /// </summary>
    public byte GetPixel(int column, int row)
    {
        if ((uint)column >= (uint)Width || (uint)row >= (uint)Height)
        {
            throw new ArgumentOutOfRangeException(nameof(column), "The pixel position is outside the image.");
        }

        return _pixels[column + row * Width];
    }

    /// <summary>
    /// Reads and optionally decompresses a MOBD image.
    /// </summary>
    public void Read(byte[] data, int imagePosition, uint flags)
    {
        Read(data, imagePosition, flags, null);
    }

    /// <summary>
    /// Reads a MOBD image while sharing decoded buffers through an optional entry-local cache.
    /// </summary>
    /// <param name="data">The raw MOBD entry data.</param>
    /// <param name="imagePosition">The image position within the entry.</param>
    /// <param name="flags">The raster flags controlling decompression and orientation.</param>
    /// <param name="cache">The optional decoded-resource cache.</param>
    internal void Read(byte[] data, int imagePosition, uint flags, MobdResourceCache? cache)
    {
        ArgumentNullException.ThrowIfNull(data);
        MobdHelper.RecordStructure(imagePosition, $"MobdImage animation {AnimationIndex:000} frame {FrameIndex:000}");

        if (cache is not null && cache.TryGetImage(imagePosition, flags, out MobdResourceCache.ImageData cached))
        {
            Width = cached.Width;
            Height = cached.Height;
            _pixels = cached.Pixels;
            Has256Colors = cached.Has256Colors;
            MaxPixelValue = cached.MaxPixelValue;
            return;
        }

        Width = data.ReadInt32LE(imagePosition);
        Height = data.ReadInt32LE(imagePosition + sizeof(int));
        if (Width <= 0 || Height <= 0)
        {
            throw new InvalidDataException($"Invalid MOBD image dimensions: {Width} x {Height}.");
        }

        int pixelCount = checked(Width * Height);
        bool isFlipped = (flags & (1u << 31)) != 0;
        bool isCompressed = (flags & (1u << 27)) != 0;
        Has256Colors = (flags & (1u << 26)) != 0;
        int pixelDataPosition = imagePosition + 2 * sizeof(int);

        if (isCompressed)
        {
            _pixels = DecompressImageData(data, pixelDataPosition, Width, Height, Has256Colors);
        }
        else
        {
            if (pixelDataPosition > data.Length - pixelCount)
            {
                throw new InvalidDataException("The MOBD image data is incomplete.");
            }

            _pixels = data[pixelDataPosition..(pixelDataPosition + pixelCount)];
        }

        if (isFlipped)
        {
            _pixels = FlipImagePixels(_pixels, Width, Height);
        }

        MaxPixelValue = _pixels.Length == 0 ? 0 : _pixels.Max();
        cache?.AddImage(
            imagePosition,
            flags,
            new MobdResourceCache.ImageData(Width, Height, _pixels, Has256Colors, MaxPixelValue));
    }

    /// <summary>
    /// Updates the team-palette information using the local frame palette.
    /// </summary>
    public void UpdateTeamPaletteInfo(MobdColorPalette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);

        LocalPaletteColorCount = palette.NumberOfColors;
        NeedsExternalPalette = MaxPixelValue >= LocalPaletteColorCount;
        bool usesLocalTeamPalette = !Has256Colors && !NeedsExternalPalette &&
            LocalPaletteColorCount >= 128 && MaxPixelValue < 16;

        UsesTeamPaletteIndexSpace = Has256Colors || NeedsExternalPalette || usesLocalTeamPalette;
        RequiredTeamPaletteName = null;

        if (usesLocalTeamPalette)
        {
            RequiredTeamPaletteName = MobdHelper.LocalTeamPaletteName;
        }
        else if (UsesTeamPaletteIndexSpace)
        {
            RequiredTeamPaletteName = MobdHelper.GetRequiredTeamPaletteName(MaxPixelValue, Has256Colors);
        }

        CanUseTeamPalette = (Faction != Faction.None) && UsesTeamPaletteIndexSpace;
    }

    /// <summary>
    /// Decompresses row-encoded MOBD pixels into a row-major palette-index buffer.
    /// </summary>
    /// <param name="data">The raw MOBD entry data.</param>
    /// <param name="pixelDataPosition">The compressed pixel-data position.</param>
    /// <param name="width">The image width in pixels.</param>
    /// <param name="height">The image height in pixels.</param>
    /// <param name="has256Colors">Whether pixels use the 256-color encoding.</param>
    /// <returns>The decompressed palette indices.</returns>
    private static byte[] DecompressImageData(byte[] data, int pixelDataPosition, int width, int height, bool has256Colors)
    {
        int expectedSize = checked(width * height);
        var pixels = new List<byte>(expectedSize);
        int position = pixelDataPosition;

        while (pixels.Count < expectedSize)
        {
            int compressedSize;
            if (has256Colors)
            {
                compressedSize = data.ReadUInt16LE(position);
                position += sizeof(ushort);
            }
            else
            {
                compressedSize = ReadByte(data, ref position);
            }

            if (compressedSize == 0)
            {
                AddZeros(pixels, width);
            }
            else if (!has256Colors && compressedSize > 0x80)
            {
                int pixelCount = compressedSize - 0x80;
                int count = 0;

                for (int index = 0; index < pixelCount; index++)
                {
                    byte twoPixels = ReadByte(data, ref position);
                    pixels.Add((byte)(twoPixels >> 4));
                    count++;

                    if (count < width)
                    {
                        pixels.Add((byte)(twoPixels & 0x0F));
                        count++;
                    }
                }
            }
            else
            {
                int lineEnd = checked(position + compressedSize);
                if (lineEnd > data.Length)
                {
                    throw new InvalidDataException("The compressed MOBD image row is incomplete.");
                }

                while (position < lineEnd)
                {
                    int chunkSize = ReadByte(data, ref position);
                    if (chunkSize < 0x80)
                    {
                        AddZeros(pixels, chunkSize);
                        continue;
                    }

                    int pixelCount = chunkSize - 0x80;
                    if (has256Colors)
                    {
                        if (position > data.Length - pixelCount)
                        {
                            throw new InvalidDataException("The compressed MOBD pixel chunk is incomplete.");
                        }

                        for (int index = 0; index < pixelCount; index++)
                        {
                            pixels.Add(data[position + index]);
                        }

                        position += pixelCount;
                    }
                    else
                    {
                        int byteCount = (pixelCount + 1) / 2;
                        for (int index = 0; index < byteCount; index++)
                        {
                            byte twoPixels = ReadByte(data, ref position);
                            pixels.Add((byte)(twoPixels >> 4));

                            if (index + 1 < byteCount || pixelCount % 2 == 0)
                            {
                                pixels.Add((byte)(twoPixels & 0x0F));
                            }
                        }
                    }
                }
            }

            int padding = (width - pixels.Count % width) % width;
            AddZeros(pixels, padding);

            if (pixels.Count > expectedSize)
            {
                throw new InvalidDataException("The compressed MOBD image contains too many pixels.");
            }
        }

        return pixels.ToArray();
    }

    /// <summary>
    /// Mirrors an image horizontally while preserving its row order.
    /// </summary>
    /// <param name="pixels">The source palette indices.</param>
    /// <param name="width">The image width in pixels.</param>
    /// <param name="height">The image height in pixels.</param>
    /// <returns>The horizontally mirrored pixel buffer.</returns>
    private static byte[] FlipImagePixels(byte[] pixels, int width, int height)
    {
        var flipped = new byte[pixels.Length];
        for (int row = 0; row < height; row++)
        {
            int rowOffset = row * width;
            for (int column = 0; column < width; column++)
            {
                flipped[rowOffset + column] = pixels[rowOffset + width - column - 1];
            }
        }

        return flipped;
    }

    /// <summary>
    /// Reads one compressed byte and advances the data position.
    /// </summary>
    /// <param name="data">The compressed source data.</param>
    /// <param name="position">The current position, advanced after a successful read.</param>
    /// <returns>The byte read from the source data.</returns>
    private static byte ReadByte(byte[] data, ref int position)
    {
        if ((uint)position >= (uint)data.Length)
        {
            throw new InvalidDataException("The compressed MOBD image data is incomplete.");
        }

        return data[position++];
    }

    /// <summary>
    /// Appends transparent palette indices to a pixel buffer.
    /// </summary>
    /// <param name="pixels">The target pixel buffer.</param>
    /// <param name="count">The number of zero indices to append.</param>
    private static void AddZeros(List<byte> pixels, int count)
    {
        for (int index = 0; index < count; index++)
        {
            pixels.Add(0);
        }
    }
}
