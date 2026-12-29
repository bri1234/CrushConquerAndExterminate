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
/// Contains imported sprite metadata, palettes, relationships, and either archive or runtime pixel data.
/// </summary>
public sealed class GameSpriteArchiveData
{
    /// <summary>
    /// Creates archive data from imported sprites, palettes, and primary-to-secondary relationships.
    /// </summary>
    /// <param name="sprites">The sprites to store.</param>
    /// <param name="palettes">The palettes to store.</param>
    /// <param name="spriteLinks">The primary-to-secondary sprite relationships to store.</param>
    /// <param name="directionalAnimationSets">The definition-specific directional animation sets.</param>
    /// <param name="prototypeAnimationSets">The module-specific prototype upper animation sets.</param>
    public GameSpriteArchiveData(
        IEnumerable<GameSpriteData> sprites,
        IEnumerable<GameSpritePalette> palettes,
        IEnumerable<GameSpriteLink> spriteLinks,
        IEnumerable<GameSpriteDirectionalAnimationSet> directionalAnimationSets,
        IEnumerable<GameSpritePrototypeAnimationSet> prototypeAnimationSets)
    {
        ArgumentNullException.ThrowIfNull(sprites);
        ArgumentNullException.ThrowIfNull(palettes);
        ArgumentNullException.ThrowIfNull(spriteLinks);
        ArgumentNullException.ThrowIfNull(directionalAnimationSets);
        ArgumentNullException.ThrowIfNull(prototypeAnimationSets);

        Sprites = Array.AsReadOnly(sprites.ToArray());
        Palettes = Array.AsReadOnly(palettes.ToArray());
        SpriteLinks = Array.AsReadOnly(spriteLinks.ToArray());
        DirectionalAnimationSets = Array.AsReadOnly(directionalAnimationSets.ToArray());
        PrototypeAnimationSets = Array.AsReadOnly(prototypeAnimationSets.ToArray());
    }

    /// <summary>
    /// Gets the imported sprites.
    /// </summary>
    public IReadOnlyList<GameSpriteData> Sprites
    {
        get;
    }

    /// <summary>
    /// Gets the imported palettes.
    /// </summary>
    public IReadOnlyList<GameSpritePalette> Palettes
    {
        get;
    }

    /// <summary>
    /// Gets the imported primary-to-secondary sprite relationships.
    /// </summary>
    public IReadOnlyList<GameSpriteLink> SpriteLinks
    {
        get;
    }

    /// <summary>
    /// Gets the definition-specific directional animation sets.
    /// </summary>
    public IReadOnlyList<GameSpriteDirectionalAnimationSet> DirectionalAnimationSets
    {
        get;
    }

    /// <summary>
    /// Gets the module-specific directional animations of prototype upper assemblies.
    /// </summary>
    public IReadOnlyList<GameSpritePrototypeAnimationSet> PrototypeAnimationSets
    {
        get;
    }
}
