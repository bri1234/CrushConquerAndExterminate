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
/// Contains one imported sprite backed by an encoded PNG sheet or direct indexed frame pixels.
/// </summary>
public sealed class GameSpriteData
{
    private readonly byte[]? _pngData;
    private readonly IReadOnlyDictionary<GameSpriteFrame, ReadOnlyMemory<byte>>? _indexedFramePixels;

    /// <summary>Creates imported sprite data.</summary>
    public GameSpriteData(
        int id,
        string name,
        GameSpriteCategory category,
        GameSpriteFaction faction,
        int imageWidth,
        int imageHeight,
        byte[] pngData,
        IEnumerable<GameSpriteAnimation> animations,
        IEnumerable<GameSpriteDirectionTable> directionTables)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(pngData);
        ArgumentNullException.ThrowIfNull(animations);
        ArgumentNullException.ThrowIfNull(directionTables);

        Id = id;
        Name = name;
        Category = category;
        Faction = faction;
        ImageWidth = imageWidth;
        ImageHeight = imageHeight;
        _pngData = (byte[])pngData.Clone();
        Animations = Array.AsReadOnly(animations.ToArray());
        DirectionTables = Array.AsReadOnly(directionTables.ToArray());
    }

    /// <summary>
    /// Creates imported sprite data backed directly by palette-indexed frame pixels.
    /// </summary>
    /// <param name="id">The stable sprite identifier.</param>
    /// <param name="name">The optional imported sprite name.</param>
    /// <param name="category">The gameplay sprite category.</param>
    /// <param name="faction">The associated faction.</param>
    /// <param name="animations">The imported animations.</param>
    /// <param name="directionTables">The animation direction tables.</param>
    /// <param name="indexedFramePixels">The palette indices keyed by their frame metadata.</param>
    internal GameSpriteData(
        int id,
        string name,
        GameSpriteCategory category,
        GameSpriteFaction faction,
        IEnumerable<GameSpriteAnimation> animations,
        IEnumerable<GameSpriteDirectionTable> directionTables,
        IDictionary<GameSpriteFrame, ReadOnlyMemory<byte>> indexedFramePixels)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(animations);
        ArgumentNullException.ThrowIfNull(directionTables);
        ArgumentNullException.ThrowIfNull(indexedFramePixels);

        Id = id;
        Name = name;
        Category = category;
        Faction = faction;
        Animations = Array.AsReadOnly(animations.ToArray());
        DirectionTables = Array.AsReadOnly(directionTables.ToArray());

        var pixelsByFrame = new Dictionary<GameSpriteFrame, ReadOnlyMemory<byte>>(indexedFramePixels.Count);
        foreach (GameSpriteAnimation animation in Animations)
        {
            foreach (GameSpriteFrame frame in animation.Frames)
            {
                if (!indexedFramePixels.TryGetValue(frame, out ReadOnlyMemory<byte> pixels))
                {
                    throw new ArgumentException("Every sprite frame must have indexed pixels.", nameof(indexedFramePixels));
                }

                int expectedLength = checked(frame.SourceRectangle.Width * frame.SourceRectangle.Height);
                if (pixels.Length != expectedLength)
                {
                    throw new ArgumentException(
                        $"Frame {frame.Index} requires {expectedLength} indexed pixels but has {pixels.Length}.",
                        nameof(indexedFramePixels));
                }

                pixelsByFrame.Add(frame, pixels);
            }
        }

        if (pixelsByFrame.Count != indexedFramePixels.Count)
        {
            throw new ArgumentException("Indexed pixels contain frames outside the sprite.", nameof(indexedFramePixels));
        }

        _indexedFramePixels = pixelsByFrame;
    }

    /// <summary>Gets the stable sprite identifier.</summary>
    public int Id
    {
        get;
    }

    /// <summary>Gets the optional imported sprite name.</summary>
    public string Name
    {
        get;
    }

    /// <summary>Gets the gameplay category associated with the sprite.</summary>
    public GameSpriteCategory Category
    {
        get;
    }

    /// <summary>Gets the faction associated with the sprite.</summary>
    public GameSpriteFaction Faction
    {
        get;
    }

    /// <summary>Gets the PNG width in pixels, or zero for directly indexed frame data.</summary>
    public int ImageWidth
    {
        get;
    }

    /// <summary>Gets the PNG height in pixels, or zero for directly indexed frame data.</summary>
    public int ImageHeight
    {
        get;
    }

    /// <summary>Gets the encoded PNG data.</summary>
    /// <exception cref="InvalidOperationException">The sprite contains direct indexed pixels instead.</exception>
    public byte[] PngData => _pngData
        ?? throw new InvalidOperationException("The sprite is backed by direct indexed pixels, not PNG data.");

    /// <summary>Gets whether this sprite is backed by an encoded PNG sheet.</summary>
    internal bool HasPngData => _pngData is not null;

    /// <summary>Gets the sprite animations.</summary>
    public IReadOnlyList<GameSpriteAnimation> Animations
    {
        get;
    }

    /// <summary>Gets the direction tables that select animations.</summary>
    public IReadOnlyList<GameSpriteDirectionTable> DirectionTables
    {
        get;
    }

    /// <summary>
    /// Gets direct indexed pixels for a frame when this sprite came from the optimized LPK path.
    /// </summary>
    /// <param name="frame">The frame whose pixels are requested.</param>
    /// <param name="pixels">Receives the palette indices.</param>
    /// <returns><see langword="true"/> when direct frame pixels are available.</returns>
    public bool TryGetIndexedPixels(GameSpriteFrame frame, out ReadOnlyMemory<byte> pixels)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (_indexedFramePixels is not null && _indexedFramePixels.TryGetValue(frame, out pixels))
        {
            return true;
        }

        pixels = default;
        return false;
    }
}
