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

using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;

namespace GameAssetConversionLib;

/// <summary>
/// Provides the primary-to-secondary sprite relationships required by the runtime archive.
/// </summary>
internal static class GameSpriteLinkData
{
    /// <summary>Creates and validates the required sprite relationships.</summary>
    /// <param name="sprites">The sprites available in the sprite archive.</param>
    /// <returns>The required relationships ordered by definition identifier.</returns>
    internal static IReadOnlyList<GameSpriteLink> Create(IEnumerable<GameSpriteData> sprites)
    {
        ArgumentNullException.ThrowIfNull(sprites);
        var spriteIds = new HashSet<int>();
        foreach (GameSpriteData? sprite in sprites)
        {
            if (sprite is null || !spriteIds.Add(sprite.Id))
            {
                throw new InvalidDataException(
                    "Available sprites must be non-null and have unique identifiers.");
            }
        }

        var links = UnitDefinitionCatalog.All
            .Where(definition => definition.SecondarySpriteId.HasValue)
            .Select(definition => new GameSpriteLink(
                definition.DefinitionId,
                definition.SpriteId,
                definition.SecondarySpriteId.GetValueOrDefault()))
            .ToList();
        links.AddRange(
            [
                new(103, 217, 218),
                new(104, 65, 66),
                new(105, 144, 145),
                new(106, 219, 220),
                new(107, 67, 68),
                new(108, 146, 147),
                new(109, 221, 222),
                new(110, 69, 70),
                new(111, 148, 149),
                new(112, 223, 224),
                new(113, 71, 72),
                new(114, 150, 151),
                new(148, 258, 259),
                new(149, 260, 261),
                new(150, 265, 264),
                new(154, 263, 262),
            ]);
        links.Sort((left, right) => left.DefinitionId.CompareTo(right.DefinitionId));
        foreach (GameSpriteLink link in links)
        {
            ValidateSpriteReference(link.DefinitionId, "primary", link.PrimarySpriteId, spriteIds);
            ValidateSpriteReference(link.DefinitionId, "secondary", link.SecondarySpriteId, spriteIds);
        }

        return links.AsReadOnly();
    }

    /// <summary>Validates one referenced sprite identifier.</summary>
    /// <param name="definitionId">The referencing object-definition identifier.</param>
    /// <param name="role">The role used in validation diagnostics.</param>
    /// <param name="spriteId">The referenced sprite identifier.</param>
    /// <param name="spriteIds">The available sprite identifiers.</param>
    private static void ValidateSpriteReference(
        int definitionId,
        string role,
        int spriteId,
        IReadOnlySet<int> spriteIds)
    {
        if (!spriteIds.Contains(spriteId))
        {
            throw new InvalidDataException(
                $"Object definition {definitionId} references missing {role} sprite {spriteId}.");
        }
    }
}
