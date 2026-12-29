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

/// <summary>Classifies known sprite metadata and supports explicit per-sprite overrides.</summary>
public sealed class SpriteClassifier
{
    private static readonly IReadOnlyDictionary<int, GameSpriteCategory> KnownCategories =
        CreateKnownCategories();

    private readonly IReadOnlyDictionary<int, GameSpriteCategory> _overrides;

    /// <summary>Creates the default classifier for known buildings, vehicles, and aircraft.</summary>
    public SpriteClassifier()
        : this(new Dictionary<int, GameSpriteCategory>())
    {
    }

    /// <summary>Creates a classifier with explicit categories that override the built-in mapping.</summary>
    /// <param name="overrides">The categories keyed by sprite identifier.</param>
    public SpriteClassifier(IReadOnlyDictionary<int, GameSpriteCategory> overrides)
    {
        ArgumentNullException.ThrowIfNull(overrides);
        foreach ((int spriteId, GameSpriteCategory category) in overrides)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(spriteId);
            if (!Enum.IsDefined(category))
            {
                throw new ArgumentOutOfRangeException(nameof(overrides), "A sprite category is invalid.");
            }
        }

        _overrides = new Dictionary<int, GameSpriteCategory>(overrides);
    }

    /// <summary>
    /// Gets the category for one sprite.
    /// </summary>
    /// <param name="spriteId">The stable sprite identifier.</param>
    /// <returns>The explicit or built-in category.</returns>
    public GameSpriteCategory Classify(int spriteId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(spriteId);

        if (_overrides.TryGetValue(spriteId, out GameSpriteCategory category))
        {
            return category;
        }

        return KnownCategories.GetValueOrDefault(spriteId, GameSpriteCategory.Other);
    }

    /// <summary>Gets the faction encoded by the sprite identifiers.</summary>
    /// <param name="spriteId">The stable sprite identifier.</param>
    /// <returns>The associated faction, or <see cref="GameSpriteFaction.None"/>.</returns>
    public static GameSpriteFaction ClassifyFaction(int spriteId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(spriteId);

        if (spriteId == 23)
        {
            return GameSpriteFaction.Ashborn;
        }

        if (spriteId is >= 178 and <= 251)
        {
            return GameSpriteFaction.Remnants;
        }

        if (spriteId is >= 26 and <= 96)
        {
            return GameSpriteFaction.Ashborn;
        }

        if (spriteId is >= 106 and <= 177)
        {
            return GameSpriteFaction.Mechanoids;
        }

        return GameSpriteFaction.None;
    }

    /// <summary>Creates the built-in category mapping for game objects.</summary>
    /// <returns>The category mapping keyed by sprite identifier.</returns>
    private static IReadOnlyDictionary<int, GameSpriteCategory> CreateKnownCategories()
    {
        var categories = new Dictionary<int, GameSpriteCategory>();

        Add(categories, GameSpriteCategory.Building,
            13, 17, 23, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40,
            65, 66, 67, 68, 69, 70, 71, 72, 95, 96,
            110, 111, 112, 113, 114, 115, 116, 117, 118, 119,
            144, 145, 146, 147, 148, 149, 150, 151, 176, 177,
            182, 183, 184, 185, 186, 187, 188, 189, 190, 191,
            217, 218, 219, 220, 221, 222, 223, 224, 249, 250, 252);

        Add(categories, GameSpriteCategory.Vehicle,
            42, 43, 44,
            73, 74, 75, 76, 81, 82, 85, 86, 87, 88, 93, 94,
            83, 84, 121, 122, 123, 152, 153, 154, 159, 160, 161, 162, 163, 164, 165, 166, 167,
            168, 173, 174, 175, 193, 194, 195, 225, 226, 227, 228, 229, 230, 235, 236, 237, 238,
            239, 240, 241, 242, 243, 248,
            258, 259, 260, 261, 262, 263, 264, 265);

        Add(categories, GameSpriteCategory.Aircraft,
            26, 28, 29, 30, 106, 108, 109, 178, 180, 181, 253, 266);

        return categories;
    }

    /// <summary>
    /// Adds sprite identifiers to a category mapping.
    /// </summary>
    /// <param name="categories">The mapping to update.</param>
    /// <param name="category">The category assigned to every identifier.</param>
    /// <param name="spriteIds">The sprite identifiers to add.</param>
    private static void Add(
        IDictionary<int, GameSpriteCategory> categories,
        GameSpriteCategory category,
        params int[] spriteIds)
    {
        foreach (int spriteId in spriteIds)
        {
            categories.Add(spriteId, category);
        }
    }
}
