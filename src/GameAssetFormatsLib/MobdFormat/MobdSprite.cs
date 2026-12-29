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

using GameAssetFormatsLib.ContainerFormat;
using GameAssetFormatsLib.Helper;

namespace GameAssetFormatsLib.MobdFormat;

/// <summary>
/// Represents one ID-addressable MOBD sprite resource.
/// </summary>
public sealed class MobdSprite
{
    /// <summary>
    /// The number of directions used by the standard KKND2 animation selectors.
    /// </summary>
    public const int Kknd2DirectionCount = 16;

    private readonly List<MobdAnimation> _animations = [];
    private readonly List<MobdDirectionTable> _directionTables = [];

    /// <summary>
    /// Initializes an empty MOBD sprite.
    /// </summary>
    public MobdSprite()
    {
        AnimationList = _animations.AsReadOnly();
        DirectionTableList = _directionTables.AsReadOnly();
    }

    /// <summary>
    /// Initializes and reads a MOBD container entry.
    /// </summary>
    /// <param name="entry">The MOBD container entry to read.</param>
    /// <param name="directionCount">The number of entries in each direction table.</param>
    public MobdSprite(ContainerEntry entry, int directionCount = Kknd2DirectionCount) : this(entry, [directionCount])
    {
    }

    /// <summary>
    /// Initializes and reads a MOBD container entry using the supplied direction-table sizes.
    /// </summary>
    /// <param name="entry">The MOBD container entry to read.</param>
    /// <param name="directionCounts">
    /// Direction-table sizes to recognize, in priority order. MOBD does not store these values.
    /// </param>
    public MobdSprite(ContainerEntry entry, IReadOnlyList<int> directionCounts) : this()
    {
        ArgumentNullException.ThrowIfNull(entry);

        SpriteId = entry.Index;
        SpriteName = entry.FileName;
        FactionId = MobdHelper.GetFactionIdFromSpriteIndex(entry.Index);
        FactionName = MobdHelper.GetFactionName(FactionId);
        Read(entry.Data, entry.ContainerOffset, directionCounts);
    }

    /// <summary>
    /// Gets the animation sequences in the MOBD sprite.
    /// </summary>
    public IReadOnlyList<MobdAnimation> AnimationList
    {
        get;
    }

    /// <summary>
    /// Gets the direction tables in the MOBD sprite.
    /// </summary>
    public IReadOnlyList<MobdDirectionTable> DirectionTableList
    {
        get;
    }

    /// <summary>
    /// Gets the optional sprite identifier.
    /// </summary>
    public int SpriteId
    {
        get; private set;
    }

    /// <summary>
    /// Gets the optional sprite name.
    /// </summary>
    public string SpriteName { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the faction identifier.
    /// </summary>
    public Faction FactionId
    {
        get; private set;
    }

    /// <summary>
    /// Gets the faction name.
    /// </summary>
    public string? FactionName
    {
        get; private set;
    }

    /// <summary>
    /// Reads all animations from raw MOBD data.
    /// </summary>
    /// <param name="data">The raw MOBD entry data.</param>
    /// <param name="fileOffset">The MOBD entry offset in the container.</param>
    /// <param name="directionCount">
    /// Number of entries in each direction table. MOBD does not store this value, so it must be supplied by the consuming format.
    /// </param>
    public void Read(byte[] data, int fileOffset, int directionCount = Kknd2DirectionCount)
    {
        Read(data, fileOffset, [directionCount]);
    }

    /// <summary>
    /// Reads all animations using the supplied direction-table sizes.
    /// </summary>
    /// <param name="data">The raw MOBD entry data.</param>
    /// <param name="fileOffset">The MOBD entry offset in the container.</param>
    /// <param name="directionCounts">
    /// Direction-table sizes to recognize, in priority order. MOBD does not store these values.
    /// </param>
    public void Read(byte[] data, int fileOffset, IReadOnlyList<int> directionCounts)
    {
        ArgumentNullException.ThrowIfNull(data);
        int[] validatedDirectionCounts = ValidateDirectionCounts(directionCounts);

        _animations.Clear();
        _directionTables.Clear();
        MobdHelper.ClearFileStructure();

        int animationIndex = 0;
        int position = 0;
        int firstFrameOffset = data.Length;
        var animationsByOffset = new Dictionary<int, MobdAnimation>();
        var resourceCache = new MobdResourceCache();

        while (position <= data.Length - sizeof(uint))
        {
            uint value = data.ReadUInt32LE(position);
            if ((value & 0xFF000000) == 0 || position >= firstFrameOffset)
            {
                break;
            }

            int animationOffset = position;
            var animation = new MobdAnimation(
                animationIndex,
                animationOffset,
                SpriteId,
                FactionId,
                SpriteName);
            position = animation.Read(
                data,
                position,
                fileOffset,
                resourceCache,
                out int animationFirstFrameOffset);

            if (animation.FrameList.Count == 0)
            {
                continue;
            }

            _animations.Add(animation);
            animationsByOffset[animationOffset] = animation;
            firstFrameOffset = Math.Min(firstFrameOffset, animationFirstFrameOffset);
            animationIndex++;
        }

        var animationIndicesByOffset = animationsByOffset.ToDictionary(item => item.Key, item => item.Value.AnimationIndex);
        int directionTableIndex = 0;
        while (position < firstFrameOffset && position <= data.Length - sizeof(uint))
        {
            if (TryReadDirectionTable(data, position, firstFrameOffset, fileOffset, validatedDirectionCounts,
                animationIndicesByOffset, out int directionCount, out int[] animationIndices))
            {
                MobdHelper.RecordStructure(position, $"MobdDirectionTable {directionTableIndex:000}");
                _directionTables.Add(new MobdDirectionTable(directionTableIndex, animationIndices));
                directionTableIndex++;
                position += directionCount * sizeof(uint);
                continue;
            }

            position += sizeof(uint);
        }

        MobdHelper.RecordStructure(data.Length, "MobdSprite size");
    }

    /// <summary>
    /// Tries the supported table sizes and reads the first valid direction table.
    /// </summary>
    /// <param name="data">The raw MOBD entry data.</param>
    /// <param name="position">The candidate table position.</param>
    /// <param name="endPosition">The exclusive end of the direction-table area.</param>
    /// <param name="fileOffset">The MOBD entry offset in the container.</param>
    /// <param name="directionCounts">The candidate direction counts in priority order.</param>
    /// <param name="animationIndicesByOffset">Animation indices keyed by their entry-relative offsets.</param>
    /// <param name="directionCount">Receives the matched direction count.</param>
    /// <param name="animationIndices">Receives the animation index for each direction.</param>
    /// <returns><see langword="true"/> when a valid table was found; otherwise, <see langword="false"/>.</returns>
    private static bool TryReadDirectionTable(byte[] data, int position, int endPosition, int fileOffset,
        IReadOnlyList<int> directionCounts, IReadOnlyDictionary<int, int> animationIndicesByOffset, out int directionCount,
        out int[] animationIndices)
    {
        foreach (int candidateDirectionCount in directionCounts)
        {
            if (TryReadDirectionTable(data, position, endPosition, fileOffset, candidateDirectionCount,
                animationIndicesByOffset, out animationIndices))
            {
                directionCount = candidateDirectionCount;
                return true;
            }
        }

        directionCount = 0;
        animationIndices = [];
        return false;
    }

    /// <summary>
    /// Tries to read a direction table with one specific number of entries.
    /// </summary>
    /// <param name="data">The raw MOBD entry data.</param>
    /// <param name="position">The candidate table position.</param>
    /// <param name="endPosition">The exclusive end of the direction-table area.</param>
    /// <param name="fileOffset">The MOBD entry offset in the container.</param>
    /// <param name="directionCount">The required number of direction entries.</param>
    /// <param name="animationIndicesByOffset">Animation indices keyed by their entry-relative offsets.</param>
    /// <param name="animationIndices">Receives the animation index for each direction.</param>
    /// <returns><see langword="true"/> when every pointer resolves to an animation; otherwise, <see langword="false"/>.</returns>
    private static bool TryReadDirectionTable(byte[] data, int position, int endPosition, int fileOffset, int directionCount,
        IReadOnlyDictionary<int, int> animationIndicesByOffset, out int[] animationIndices)
    {
        int tableSize = checked(directionCount * sizeof(uint));
        animationIndices = [];
        if (position < 0 || position > endPosition - tableSize || position > data.Length - tableSize)
        {
            return false;
        }

        var candidateIndices = new int[directionCount];
        for (int directionIndex = 0; directionIndex < candidateIndices.Length; directionIndex++)
        {
            uint pointer = data.ReadUInt32LE(position + directionIndex * sizeof(uint));
            long relativeOffset = (long)pointer - fileOffset;
            if (relativeOffset < 0 || relativeOffset > int.MaxValue || !animationIndicesByOffset.TryGetValue((int)relativeOffset, out int animationIndex))
            {
                return false;
            }

            candidateIndices[directionIndex] = animationIndex;
        }

        animationIndices = candidateIndices;
        return true;
    }

    internal static int[] ValidateDirectionCounts(IReadOnlyList<int> directionCounts)
    {
        ArgumentNullException.ThrowIfNull(directionCounts);
        if (directionCounts.Count == 0)
        {
            throw new ArgumentException("At least one direction-table size must be supplied.", nameof(directionCounts));
        }

        var validatedDirectionCounts = new int[directionCounts.Count];
        for (int index = 0; index < directionCounts.Count; index++)
        {
            int directionCount = directionCounts[index];
            if (directionCount <= 0 || directionCount > int.MaxValue / sizeof(uint))
            {
                throw new ArgumentOutOfRangeException(nameof(directionCounts), "Each direction count must be greater than zero.");
            }

            if (validatedDirectionCounts.AsSpan(0, index).Contains(directionCount))
            {
                throw new ArgumentException("Direction-table sizes must be unique.", nameof(directionCounts));
            }

            validatedDirectionCounts[index] = directionCount;
        }

        return validatedDirectionCounts;
    }
}
