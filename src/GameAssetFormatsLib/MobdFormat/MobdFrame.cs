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
using GameAssetFormatsLib.Helper;

namespace GameAssetFormatsLib.MobdFormat;

/// <summary>
/// Represents one image frame of a MOBD animation.
/// </summary>
public sealed class MobdFrame
{
    private const uint SprcRasterType = 0x53505243;
    private const uint SpnsRasterType = 0x53504E53;
    private readonly List<MobdCollisionBox> _collisionBoxes = [];
    private readonly List<MobdPoint> _points = [];

    /// <summary>
    /// Initializes an empty MOBD frame.
    /// </summary>
    public MobdFrame(int animationIndex, int frameIndex, int spriteId, Faction faction, string spriteName = "")
    {
        AnimationIndex = animationIndex;
        FrameIndex = frameIndex;
        SpriteId = spriteId;
        SpriteName = spriteName;
        Faction = faction;
        FactionName = MobdHelper.GetFactionName(faction);
        ColorPalette = new MobdColorPalette(animationIndex, frameIndex);
        Image = new MobdImage(animationIndex, frameIndex, spriteId, faction, spriteName);
        CollisionBoxes = _collisionBoxes.AsReadOnly();
        PointList = _points.AsReadOnly();
    }

    /// <summary>
    /// Gets the horizontal drawing origin in pixels.
    /// </summary>
    public int OriginX
    {
        get; private set;
    }

    /// <summary>
    /// Gets the vertical drawing origin in pixels.
    /// </summary>
    public int OriginY
    {
        get; private set;
    }

    /// <summary>
    /// Gets the collision boxes associated with this frame.
    /// </summary>
    public IReadOnlyList<MobdCollisionBox> CollisionBoxes
    {
        get;
    }

    /// <summary>
    /// Gets points used for turrets, muzzles, and projectile launch offsets.
    /// </summary>
    public IReadOnlyList<MobdPoint> PointList
    {
        get;
    }

    /// <summary>
    /// Gets the local frame palette.
    /// </summary>
    public MobdColorPalette ColorPalette
    {
        get; private set;
    }

    /// <summary>
    /// Gets the indexed frame image.
    /// </summary>
    public MobdImage Image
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
    /// Gets the faction name.
    /// </summary>
    public string? FactionName
    {
        get;
    }

    /// <summary>
    /// Reads a MOBD frame.
    /// </summary>
    public void Read(byte[] data, int framePosition, int fileOffset)
    {
        Read(data, framePosition, fileOffset, null);
    }

    /// <summary>
    /// Reads a MOBD frame while sharing decoded raster resources through an optional cache.
    /// </summary>
    /// <param name="data">The raw MOBD entry data.</param>
    /// <param name="framePosition">The frame position within the entry.</param>
    /// <param name="fileOffset">The MOBD entry offset in the container.</param>
    /// <param name="resourceCache">The optional decoded-resource cache.</param>
    internal void Read(
        byte[] data,
        int framePosition,
        int fileOffset,
        MobdResourceCache? resourceCache)
    {
        ArgumentNullException.ThrowIfNull(data);
        MobdHelper.RecordStructure(framePosition, $"MobdFrame animation {AnimationIndex:000} frame {FrameIndex:000}");

        _points.Clear();
        _collisionBoxes.Clear();
        OriginX = data.ReadInt32LE(framePosition);
        OriginY = data.ReadInt32LE(framePosition + 4);

        uint rasterDescriptorPointer = data.ReadUInt32LE(framePosition + 12);
        uint collisionBoxListPointer = data.ReadUInt32LE(framePosition + 16);
        uint pointListPointer = data.ReadUInt32LE(framePosition + 24);

        if (pointListPointer != 0)
        {
            ReadPointList(data, GetRelativeOffset(pointListPointer, fileOffset, data.Length));
        }

        if (rasterDescriptorPointer != 0)
        {
            ReadRasterDescriptor(
                data,
                GetRelativeOffset(rasterDescriptorPointer, fileOffset, data.Length),
                fileOffset,
                resourceCache);
        }

        if (collisionBoxListPointer != 0)
        {
            ReadCollisionBoxes(data, GetRelativeOffset(collisionBoxListPointer, fileOffset, data.Length), fileOffset);
        }
    }

    /// <summary>
    /// Renders the frame as an indexed image with the selected team palette.
    /// </summary>
    /// <param name="teamColorId">The team color, or <see langword="null"/> to use the local palette.</param>
    /// <param name="unitsColorPalettes">The external unit palettes when team colors require them.</param>
    public GameAssetFormatsLib.Image Render(int? teamColorId = 0, UnitsColorPalettes? unitsColorPalettes = null)
    {
        uint[] colors = GetRenderColorsRgb(teamColorId, unitsColorPalettes);
        var rendered = new GameAssetFormatsLib.Image(Image.Width, Image.Height);
        Image.Pixels.Span.CopyTo(rendered.PixelIndices);

        int colorCount = Math.Min(colors.Length, GameAssetFormatsLib.Image.PaletteSize);
        for (int index = 1; index < colorCount; index++)
        {
            rendered.Palette[index] = 0xFF000000 | colors[index];
        }

        foreach (byte pixel in Image.Pixels.Span)
        {
            if (pixel >= colorCount)
            {
                rendered.Palette[pixel] = 0xFF00FF00 | pixel;
            }
        }

        return rendered;
    }

    /// <summary>
    /// Gets the RGB palette used for rendering this frame.
    /// </summary>
    public uint[] GetRenderColorsRgb(int? teamColorId = 0, UnitsColorPalettes? unitsColorPalettes = null)
    {
        if (teamColorId is null || !Image.CanUseTeamPalette || (Image.Faction == Faction.None))
        {
            return ColorPalette.ColorsRgb.ToArray();
        }

        if (Image.RequiredTeamPaletteName == MobdHelper.LocalTeamPaletteName)
        {
            return GetLocalTeamColorsRgb(teamColorId.Value);
        }

        if (unitsColorPalettes is null)
        {
            throw new InvalidOperationException("External unit color palettes are required to render this team color.");
        }

        return unitsColorPalettes.GetTeamPaletteRgb(Image.Faction, teamColorId.Value, Image.RequiredTeamPaletteName);
    }

    /// <summary>
    /// Gets the render palette as little-endian 32-bit RGB values.
    /// </summary>
    public byte[] GetRenderColorsRgbBytes(int? teamColorId = 0, UnitsColorPalettes? unitsColorPalettes = null)
    {
        uint[] colors = GetRenderColorsRgb(teamColorId, unitsColorPalettes);
        var data = new byte[colors.Length * sizeof(uint)];

        for (int index = 0; index < colors.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(index * sizeof(uint)), colors[index]);
        }

        return data;
    }

    /// <summary>
    /// Gets the local 16-color team palette selected by a team color identifier.
    /// </summary>
    /// <param name="teamColorId">The zero-based team color identifier.</param>
    /// <returns>The selected team colors, or the complete local palette when the identifier is unavailable.</returns>
    private uint[] GetLocalTeamColorsRgb(int teamColorId)
    {
        int start = teamColorId * 16;
        if (start < 0 || start > ColorPalette.ColorsRgb.Length - 16)
        {
            return ColorPalette.ColorsRgb.ToArray();
        }

        var colors = new uint[16];
        ColorPalette.ColorsRgb.Span.Slice(start, colors.Length).CopyTo(colors);
        return colors;
    }

    /// <summary>
    /// Reads the frame raster descriptor, color palette, and indexed image.
    /// </summary>
    /// <param name="data">The raw MOBD entry data.</param>
    /// <param name="position">The raster descriptor position relative to the entry.</param>
    /// <param name="fileOffset">The MOBD entry offset in the container.</param>
    /// <param name="resourceCache">The optional decoded-resource cache.</param>
    private void ReadRasterDescriptor(
        byte[] data,
        int position,
        int fileOffset,
        MobdResourceCache? resourceCache)
    {
        MobdHelper.RecordStructure(position, $"Mobd raster descriptor animation {AnimationIndex:000} frame {FrameIndex:000}");

        uint rasterType = data.ReadUInt32LE(position);
        if (rasterType != SprcRasterType && rasterType != SpnsRasterType)
        {
            throw new InvalidDataException($"Invalid MOBD raster type at position {position}.");
        }

        uint flags = data.ReadUInt32LE(position + 4);
        uint palettePointer = data.ReadUInt32LE(position + 8);
        uint imagePointer = data.ReadUInt32LE(position + 12);

        ColorPalette = new MobdColorPalette(AnimationIndex, FrameIndex);
        ColorPalette.Read(
            data,
            GetRelativeOffset(palettePointer, fileOffset, data.Length),
            resourceCache);

        Image = new MobdImage(AnimationIndex, FrameIndex, SpriteId, Faction, SpriteName);
        Image.Read(
            data,
            GetRelativeOffset(imagePointer, fileOffset, data.Length),
            flags,
            resourceCache);
        Image.UpdateTeamPaletteInfo(ColorPalette);
    }

    /// <summary>
    /// Reads the zero-terminated list of collision-box pointers for the frame.
    /// </summary>
    /// <param name="data">The raw MOBD entry data.</param>
    /// <param name="position">The collision-box pointer-list position.</param>
    /// <param name="fileOffset">The MOBD entry offset in the container.</param>
    private void ReadCollisionBoxes(byte[] data, int position, int fileOffset)
    {
        MobdHelper.RecordStructure(position, $"Collision box list animation {AnimationIndex:000} frame {FrameIndex:000}");

        int collisionBoxIndex = 0;
        uint collisionBoxPointer = data.ReadUInt32LE(position);
        while (collisionBoxPointer != 0)
        {
            int collisionBoxPosition = GetRelativeOffset(collisionBoxPointer, fileOffset, data.Length);
            MobdHelper.RecordStructure(collisionBoxPosition,
                $"MobdCollisionBox animation {AnimationIndex:000} frame {FrameIndex:000} box {collisionBoxIndex:000}");
            _collisionBoxes.Add(new MobdCollisionBox(data, collisionBoxPosition));

            collisionBoxIndex++;
            position += sizeof(uint);
            collisionBoxPointer = data.ReadUInt32LE(position);
        }
    }

    /// <summary>
    /// Reads frame points until the list terminator is reached.
    /// </summary>
    /// <param name="data">The raw MOBD entry data.</param>
    /// <param name="position">The point-list position relative to the entry.</param>
    private void ReadPointList(byte[] data, int position)
    {
        MobdHelper.RecordStructure(position, $"Point list animation {AnimationIndex:000} frame {FrameIndex:000}");

        while (data.ReadUInt32LE(position) != uint.MaxValue)
        {
            var point = new MobdPoint();
            position = point.Read(data, position);
            _points.Add(point);
        }
    }

    /// <summary>
    /// Converts and validates an absolute container pointer as an entry-relative offset.
    /// </summary>
    /// <param name="pointer">The absolute container pointer.</param>
    /// <param name="fileOffset">The MOBD entry offset in the container.</param>
    /// <param name="dataLength">The length of the MOBD entry.</param>
    /// <returns>The validated entry-relative offset.</returns>
    private static int GetRelativeOffset(uint pointer, int fileOffset, int dataLength)
    {
        long offset = (long)pointer - fileOffset;
        if (offset < 0 || offset >= dataLength)
        {
            throw new InvalidDataException($"Invalid MOBD pointer: {pointer}.");
        }

        return (int)offset;
    }
}
