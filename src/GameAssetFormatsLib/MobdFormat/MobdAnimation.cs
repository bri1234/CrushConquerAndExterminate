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
/// Represents a sequence of MOBD frames.
/// </summary>
public sealed class MobdAnimation
{
    private readonly List<MobdFrame> _frames = [];

    /// <summary>
    /// Initializes an empty MOBD animation.
    /// </summary>
    public MobdAnimation(
        int animationIndex,
        int sequenceOffset,
        int spriteId,
        Faction faction,
        string spriteName = "")
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sequenceOffset);
        AnimationIndex = animationIndex;
        SequenceOffset = sequenceOffset;
        SpriteId = spriteId;
        SpriteName = spriteName;
        FactionId = faction;
        FrameList = _frames.AsReadOnly();
    }

    /// <summary>
    /// Gets the animation frames.
    /// </summary>
    public IReadOnlyList<MobdFrame> FrameList
    {
        get;
    }

    /// <summary>
    /// Gets the sequential animation index within the sprite.
    /// </summary>
    public int AnimationIndex
    {
        get;
    }

    /// <summary>
    /// Gets the sequence offset relative to the MOBD sprite root.
    /// </summary>
    public int SequenceOffset
    {
        get;
    }

    /// <summary>
    /// Gets the raw animation timing value.
    /// </summary>
    public uint TimingRaw
    {
        get; private set;
    }

    /// <summary>
    /// Gets the decoded timing value stored in the upper 24 bits of <see cref="TimingRaw"/>.
    /// </summary>
    public uint TimingValue => TimingRaw >> 8;

    /// <summary>
    /// Gets the animation terminator. A value of -1 loops the animation and 0 stops it.
    /// </summary>
    public int Terminator
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether the animation loops after its last frame.
    /// </summary>
    public bool IsLooping => Terminator == -1;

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
    public Faction FactionId
    {
        get;
    }

    /// <summary>
    /// Gets the maximum frame dimensions.
    /// </summary>
    /// <param name="width">Receives the maximum frame width.</param>
    /// <param name="height">Receives the maximum frame height.</param>
    public void GetMaxSize(out int width, out int height)
    {
        width = 0;
        height = 0;

        foreach (MobdFrame frame in FrameList)
        {
            width = Math.Max(width, frame.Image.Width);
            height = Math.Max(height, frame.Image.Height);
        }
    }

    /// <summary>
    /// Reads one animation and returns the position immediately after it.
    /// </summary>
    /// <param name="data">The raw MOBD entry data.</param>
    /// <param name="position">The animation position relative to the entry.</param>
    /// <param name="fileOffset">The MOBD entry offset in the container.</param>
    /// <param name="firstFrameOffset">Receives the smallest relative frame offset.</param>
    /// <returns>The position immediately after the animation table.</returns>
    public int Read(byte[] data, int position, int fileOffset, out int firstFrameOffset)
    {
        return Read(data, position, fileOffset, null, out firstFrameOffset);
    }

    /// <summary>
    /// Reads one animation while sharing decoded raster resources through an optional cache.
    /// </summary>
    /// <param name="data">The raw MOBD entry data.</param>
    /// <param name="position">The animation position relative to the entry.</param>
    /// <param name="fileOffset">The MOBD entry offset in the container.</param>
    /// <param name="resourceCache">The optional decoded-resource cache.</param>
    /// <param name="firstFrameOffset">Receives the smallest relative frame offset.</param>
    /// <returns>The position immediately after the animation table.</returns>
    internal int Read(
        byte[] data,
        int position,
        int fileOffset,
        MobdResourceCache? resourceCache,
        out int firstFrameOffset)
    {
        ArgumentNullException.ThrowIfNull(data);
        MobdHelper.RecordStructure(position, $"MobdAnimation {AnimationIndex:000}");

        _frames.Clear();
        TimingRaw = data.ReadUInt32LE(position);
        position += sizeof(uint);
        firstFrameOffset = data.Length;
        int frameIndex = 0;
        uint framePointer = data.ReadUInt32LE(position);

        while (framePointer != 0 && framePointer != uint.MaxValue)
        {
            long framePositionValue = (long)framePointer - fileOffset;
            if (framePositionValue < 0 || framePositionValue >= data.Length)
            {
                throw new InvalidDataException($"Invalid MOBD frame pointer: {framePointer}.");
            }

            int framePosition = (int)framePositionValue;
            var frame = new MobdFrame(AnimationIndex, frameIndex, SpriteId, FactionId, SpriteName);
            frame.Read(data, framePosition, fileOffset, resourceCache);
            _frames.Add(frame);

            firstFrameOffset = Math.Min(firstFrameOffset, framePosition);
            frameIndex++;
            position += sizeof(uint);
            framePointer = data.ReadUInt32LE(position);
        }

        Terminator = data.ReadInt32LE(position);
        return position + sizeof(uint);
    }
}
