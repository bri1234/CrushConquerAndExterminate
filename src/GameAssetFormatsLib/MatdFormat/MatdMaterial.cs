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

namespace GameAssetFormatsLib.MatdFormat;

/// <summary>
/// Represents one static or animated MATD material sequence.
/// </summary>
public sealed class MatdMaterial
{
    internal MatdMaterial(int materialIndex, int materialOffset, int containerOffset, uint timingRaw, int terminator, List<MatdFrame> frames)
    {
        MaterialIndex = materialIndex;
        MaterialOffset = materialOffset;
        ContainerOffset = containerOffset;
        TimingRaw = timingRaw;
        Terminator = terminator;
        Frames = frames.AsReadOnly();
    }

    /// <summary>
    /// Gets the sequential material index within the MATD entry.
    /// </summary>
    public int MaterialIndex
    {
        get;
    }

    /// <summary>
    /// Gets the byte offset relative to the MATD entry used by material references.
    /// </summary>
    public int MaterialOffset
    {
        get;
    }

    /// <summary>
    /// Gets the absolute byte offset within the decompressed container data.
    /// </summary>
    public int ContainerOffset
    {
        get;
    }

    /// <summary>
    /// Gets the raw animation timing value.
    /// </summary>
    public uint TimingRaw
    {
        get;
    }

    /// <summary>
    /// Gets the sequence terminator. A value of -1 loops the sequence and 0 stops it.
    /// </summary>
    public int Terminator
    {
        get;
    }

    /// <summary>
    /// Gets whether the material loops after its last frame.
    /// </summary>
    public bool IsLooping => Terminator == -1;

    /// <summary>
    /// Gets the material frames in playback order.
    /// </summary>
    public IReadOnlyList<MatdFrame> Frames
    {
        get;
    }
}
