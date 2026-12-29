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

using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.SpriteFiles;

/// <summary>
/// Represents one loaded sprite resource and its animation metadata.
/// </summary>
public sealed class GameSprite
{
    private readonly Dictionary<GameSpriteFrame, ReadOnlyMemory<byte>>? _indexedFramePixels;

    /// <summary>
    /// Creates a loaded sprite resource.
    /// </summary>
    internal GameSprite(
        int id,
        string name,
        GameSpriteCategory category,
        GameSpriteFaction faction,
        Texture2D texture,
        IEnumerable<GameSpriteAnimation> animations,
        IEnumerable<GameSpriteDirectionTable> directionTables)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(texture);
        ArgumentNullException.ThrowIfNull(animations);
        ArgumentNullException.ThrowIfNull(directionTables);

        Id = id;
        Name = name;
        Category = category;
        Faction = faction;
        Texture = texture;
        Animations = Array.AsReadOnly(animations.ToArray());
        DirectionTables = Array.AsReadOnly(directionTables.ToArray());
    }

    /// <summary>
    /// Creates a loaded sprite backed directly by palette-indexed frame pixels.
    /// </summary>
    /// <param name="id">The stable sprite identifier.</param>
    /// <param name="name">The optional imported sprite name.</param>
    /// <param name="category">The gameplay sprite category.</param>
    /// <param name="faction">The associated faction.</param>
    /// <param name="animations">The sprite animations.</param>
    /// <param name="directionTables">The animation direction tables.</param>
    /// <param name="indexedFramePixels">The palette indices keyed by frame.</param>
    internal GameSprite(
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
        _indexedFramePixels = new Dictionary<GameSpriteFrame, ReadOnlyMemory<byte>>(indexedFramePixels);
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

    /// <summary>Gets the loaded PNG sprite-sheet texture, or <see langword="null"/> for direct indexed frames.</summary>
    public Texture2D? Texture
    {
        get;
    }

    /// <summary>Gets the animations in the sprite.</summary>
    public IReadOnlyList<GameSpriteAnimation> Animations
    {
        get;
    }

    /// <summary>Gets the direction tables in the sprite.</summary>
    public IReadOnlyList<GameSpriteDirectionTable> DirectionTables
    {
        get;
    }

    /// <summary>
    /// Converts one indexed frame to colors without a GPU readback when direct pixels are available.
    /// </summary>
    /// <param name="frame">The frame to convert.</param>
    /// <param name="palette">The palette applied to its indices.</param>
    /// <param name="additive">Whether to encode additive colors for premultiplied-alpha drawing.</param>
    /// <returns>The row-major frame colors.</returns>
    internal Color[] CreateColoredPixels(GameSpriteFrame frame, GameSpritePalette palette, bool additive = false)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(palette);

        int pixelCount = checked(frame.SourceRectangle.Width * frame.SourceRectangle.Height);
        var coloredPixels = new Color[pixelCount];
        if (_indexedFramePixels is not null)
        {
            if (!_indexedFramePixels.TryGetValue(frame, out ReadOnlyMemory<byte> indexedPixels))
            {
                throw new ArgumentException("The frame does not belong to this sprite.", nameof(frame));
            }

            ReadOnlySpan<byte> indices = indexedPixels.Span;
            for (int index = 0; index < coloredPixels.Length; index++)
            {
                coloredPixels[index] = palette.GetColor(indices[index]);
            }

            ApplyAdditiveBlending(coloredPixels, additive);
            return coloredPixels;
        }

        if (Texture is null)
        {
            throw new InvalidOperationException("The sprite has no pixel source.");
        }

        var texturePixels = new Color[pixelCount];
        Texture.GetData(
            0,
            frame.SourceRectangle,
            texturePixels,
            0,
            texturePixels.Length);
        for (int index = 0; index < coloredPixels.Length; index++)
        {
            coloredPixels[index] = palette.GetColor(texturePixels[index].R);
        }

        ApplyAdditiveBlending(coloredPixels, additive);
        return coloredPixels;
    }

    /// <summary>
    /// Encodes additive pixels without changing the sprite batch's depth order or blend state.
    /// </summary>
    /// <param name="pixels">The palette-colored pixels to update.</param>
    /// <param name="additive">Whether additive drawing is requested.</param>
    private static void ApplyAdditiveBlending(Color[] pixels, bool additive)
    {
        if (!additive)
        {
            return;
        }

        // AlphaBlend uses source RGB + destination RGB * (1 - source alpha).
        // Keeping RGB and setting alpha to zero therefore adds light to the background.
        // Do not premultiply these colors again: that would erase the additive contribution.
        for (int index = 0; index < pixels.Length; index++)
        {
            pixels[index].A = 0;
        }
    }

    /// <summary>
    /// Gets a stable pixel-source identity used to share colored textures across repeated frames.
    /// </summary>
    /// <param name="frame">The frame whose source is requested.</param>
    /// <returns>The direct buffer identity, or the PNG sheet rectangle for encoded sprites.</returns>
    internal (ReadOnlyMemory<byte> IndexedPixels, Rectangle SourceRectangle) GetPixelSourceKey(
        GameSpriteFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (_indexedFramePixels is not null)
        {
            if (!_indexedFramePixels.TryGetValue(frame, out ReadOnlyMemory<byte> indexedPixels))
            {
                throw new ArgumentException("The frame does not belong to this sprite.", nameof(frame));
            }

            return (indexedPixels, default);
        }

        return (default, frame.SourceRectangle);
    }

    /// <summary>Releases the optional PNG sprite-sheet texture.</summary>
    internal void Dispose()
    {
        Texture?.Dispose();
        _indexedFramePixels?.Clear();
    }
}
