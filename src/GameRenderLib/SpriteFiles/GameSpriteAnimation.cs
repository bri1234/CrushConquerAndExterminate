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

namespace GameCoreLib.SpriteFiles;

/// <summary>
/// Represents one sprite animation.
/// </summary>
public sealed class GameSpriteAnimation
{
    /// <summary>Creates a sprite animation.</summary>
    public GameSpriteAnimation(
        int index,
        int sequenceOffset,
        uint timingRaw,
        int terminator,
        IEnumerable<GameSpriteFrame> frames)
    {
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentOutOfRangeException.ThrowIfNegative(sequenceOffset);
        Index = index;
        SequenceOffset = sequenceOffset;
        TimingRaw = timingRaw;
        Terminator = terminator;
        Frames = Array.AsReadOnly(frames.ToArray());
    }

    /// <summary>Gets the sequential animation index within the sprite.</summary>
    public int Index
    {
        get;
    }

    /// <summary>Gets the sequence offset relative to the MOBD sprite root.</summary>
    public int SequenceOffset
    {
        get;
    }

    /// <summary>Gets the raw MOBD timing value.</summary>
    public uint TimingRaw
    {
        get;
    }

    /// <summary>Gets the decoded timing value from the upper 24 bits.</summary>
    public uint TimingValue => TimingRaw >> 8;

    /// <summary>Gets the sequence terminator, where minus one loops and zero stops.</summary>
    public int Terminator
    {
        get;
    }

    /// <summary>Gets whether the animation loops after its final frame.</summary>
    public bool IsLooping => Terminator == -1;

    /// <summary>Gets the ordered animation frames.</summary>
    public IReadOnlyList<GameSpriteFrame> Frames
    {
        get;
    }
}
