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
using GameCoreLib.Enums;

namespace GameCoreLib.Render;

/// <summary>
/// Owns the embedded texture atlas used to visualize terrain attributes.
/// </summary>
public sealed class TerrainAttributeIconAtlas : IDisposable
{
    private const string ResourceName = "Shared.TerrainAttributeIcons.png";
    private const int IconSizeInPixels = 64;
    private const int IconCount = 36;
    private readonly Rectangle[] _sourceRectangles;

    /// <summary>
    /// Gets the texture containing all terrain attribute icons.
    /// </summary>
    public Texture2D Texture
    {
        get;
    }

    private TerrainAttributeIconAtlas(Texture2D texture)
    {
        int expectedWidth = IconCount * IconSizeInPixels;
        if (texture.Width != expectedWidth || texture.Height != IconSizeInPixels)
        {
            throw new InvalidDataException(
                $"The terrain attribute icon atlas must be {expectedWidth}x{IconSizeInPixels} pixels, " +
                $"but is {texture.Width}x{texture.Height} pixels.");
        }

        ValidateTerrainAttributes();

        Texture = texture;
        _sourceRectangles = new Rectangle[IconCount];
        for (int index = 0; index < _sourceRectangles.Length; index++)
        {
            _sourceRectangles[index] = new Rectangle(
                index * IconSizeInPixels,
                0,
                IconSizeInPixels,
                IconSizeInPixels);
        }
    }

    /// <summary>
    /// Loads the terrain attribute icon atlas from the embedded Shared resource.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create the texture.</param>
    /// <returns>An atlas that owns the loaded texture.</returns>
    public static TerrainAttributeIconAtlas Load(GraphicsDevice graphicsDevice)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);

        using Stream resourceStream = typeof(TerrainAttributeIconAtlas).Assembly
            .GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException(
                $"The embedded resource '{ResourceName}' could not be found.");

        Texture2D texture = Texture2D.FromStream(graphicsDevice, resourceStream);
        try
        {
            return new TerrainAttributeIconAtlas(texture);
        }
        catch
        {
            texture.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Gets the atlas area occupied by the specified terrain attribute icon.
    /// </summary>
    /// <param name="terrainAttribute">The terrain attribute whose icon is requested.</param>
    /// <returns>The icon's source rectangle in the atlas texture.</returns>
    public Rectangle GetSourceRectangle(TerrainAttribute terrainAttribute)
    {
        int index = (int)terrainAttribute;
        if ((uint)index >= (uint)_sourceRectangles.Length)
        {
            throw new ArgumentOutOfRangeException(
                nameof(terrainAttribute),
                terrainAttribute,
                $"The terrain attribute value must be between 0 and {_sourceRectangles.Length - 1}.");
        }

        return _sourceRectangles[index];
    }

    /// <summary>
    /// Releases the atlas texture.
    /// </summary>
    public void Dispose()
    {
        Texture.Dispose();
    }

    /// <summary>
    /// Ensures that terrain attribute values can safely be used as atlas indices.
    /// </summary>
    private static void ValidateTerrainAttributes()
    {
        TerrainAttribute[] attributes = Enum.GetValues<TerrainAttribute>();
        if (attributes.Length != IconCount)
        {
            throw new InvalidDataException(
                $"The terrain attribute icon atlas contains {IconCount} icons, " +
                $"but the enum defines {attributes.Length} values.");
        }

        var occupiedIndices = new bool[IconCount];
        foreach (TerrainAttribute attribute in attributes)
        {
            int index = (int)attribute;
            if ((uint)index >= IconCount || occupiedIndices[index])
            {
                throw new InvalidDataException(
                    $"TerrainAttribute values must be unique and contiguous from 0 through {IconCount - 1}.");
            }

            occupiedIndices[index] = true;
        }
    }
}
