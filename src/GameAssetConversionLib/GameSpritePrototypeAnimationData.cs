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

using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;
using static GameCoreLib.SpriteFiles.GameSpriteDirectionalAnimationState;

namespace GameAssetConversionLib;

/// <summary>
/// Provides directional animation banks for modular vehicle attachments.
/// </summary>
internal static class GameSpritePrototypeAnimationData
{
    private static readonly int[] PlatformRemnants =
        [0, 2, 4, 6, 8, 10, 12, 14, 16, 18, 20, 22, 24, 26, 28, 30];
    private static readonly int[] Ashborn =
        [15, 14, 12, 10, 8, 6, 4, 2, 0, 1, 3, 5, 7, 9, 11, 13];
    private static readonly int[] Linear =
        [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15];
    private static readonly int[] Remnants =
        [0, 2, 4, 6, 8, 10, 12, 14, 15, 13, 11, 9, 7, 5, 3, 1];
    private static readonly int[] RemnantsAction =
        [16, 18, 20, 22, 24, 26, 28, 30, 31, 29, 27, 25, 23, 21, 19, 17];
    private static readonly int[] AshbornAction =
        [31, 30, 28, 26, 24, 22, 20, 18, 16, 17, 19, 21, 23, 25, 27, 29];
    private static readonly int[] Mechanoids =
        [0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2];
    private static readonly int[] MechanoidsAction =
        [16, 17, 19, 21, 23, 25, 27, 29, 31, 30, 28, 26, 24, 22, 20, 18];
    private static readonly int[] LinearAction =
        [16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31];
    private static readonly int[] Arrow =
        [0, 15, 13, 11, 9, 7, 5, 3, 1, 2, 4, 6, 8, 10, 12, 14];
    private static readonly int[] ArrowAction =
        [16, 31, 29, 27, 25, 23, 21, 19, 17, 18, 20, 22, 24, 26, 28, 30];

    private static readonly DefinitionData[] Definitions =
    [
        Set(0, 203, PlatformRemnants),
        Set(1, 53, Ashborn),
        Set(2, 131, Linear),
        Set(3, 199, PlatformRemnants),
        Set(4, 50, Ashborn),
        Set(5, 127, Linear),
        Set(6, 202, Remnants, RemnantsAction),
        Set(7, 52, Ashborn, AshbornAction),
        Set(8, 130, Mechanoids, MechanoidsAction),
        Set(9, 201, Remnants),
        Set(10, 51, Ashborn),
        Set(11, 129, Linear),
        Set(12, 197, Remnants, RemnantsAction),
        Set(13, 48, Ashborn, AshbornAction),
        Set(14, 125, Mechanoids, MechanoidsAction),
        Set(15, 196, Remnants, RemnantsAction),
        Set(16, 46, Ashborn, AshbornAction),
        Set(17, 124, Mechanoids, MechanoidsAction),
        Set(18, 200, RemnantsAction, Remnants),
        Set(19, 45, AshbornAction, Ashborn),
        Set(20, 126, Mechanoids, MechanoidsAction),
        Set(21, 206, Linear),
        Set(22, 47, Arrow, ArrowAction),
        Set(23, 128, Mechanoids, MechanoidsAction),
        Set(24, 198, Linear, LinearAction),
        Set(25, 49, Ashborn),
        Set(26, 132, Linear),
        Set(27, 204, Linear, LinearAction),
        Set(28, 204, Linear, LinearAction),
        Set(29, 204, Linear, LinearAction),
        Set(30, 205, Remnants, RemnantsAction),
        Set(31, 205, Remnants, RemnantsAction),
        Set(32, 205, Remnants, RemnantsAction),
    ];

    /// <summary>Creates and validates all module-specific upper animation sets.</summary>
    /// <param name="sprites">The sprites available in the sprite archive.</param>
    /// <returns>The animation sets ordered by prototype weapon index.</returns>
    internal static IReadOnlyList<GameSpritePrototypeAnimationSet> Create(
        IEnumerable<GameSpriteData> sprites)
    {
        ArgumentNullException.ThrowIfNull(sprites);
        Dictionary<int, GameSpriteData> spritesById;
        try
        {
            spritesById = sprites.ToDictionary(sprite => sprite.Id);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException(
                "Available sprites must be non-null and have unique identifiers.",
                exception);
        }

        if (Definitions.Length != PrototypeModuleCatalog.FirstSupportIndex)
        {
            throw new InvalidDataException(
                "Prototype upper animation data must cover every weapon module.");
        }

        return Array.AsReadOnly(Definitions.Select(definition =>
            new GameSpritePrototypeAnimationSet(
                definition.WeaponIndex,
                CreateLayer(definition, spritesById))).ToArray());
    }

    /// <summary>Creates one compiled module row.</summary>
    /// <param name="weaponIndex">The module-table index.</param>
    /// <param name="spriteId">The upper sprite identifier.</param>
    /// <param name="normal">The normal animations ordered clockwise from north.</param>
    /// <param name="action">The optional action animations ordered clockwise from north.</param>
    /// <returns>The compiled row.</returns>
    private static DefinitionData Set(
        int weaponIndex,
        int spriteId,
        IReadOnlyList<int> normal,
        IReadOnlyList<int>? action = null) =>
        new(weaponIndex, spriteId, normal, action);

    /// <summary>Creates and validates one upper animation layer.</summary>
    /// <param name="definition">The compiled module row.</param>
    /// <param name="spritesById">The available sprites keyed by identifier.</param>
    /// <returns>The validated directional layer.</returns>
    private static GameSpriteDirectionalAnimationLayer CreateLayer(
        DefinitionData definition,
        IReadOnlyDictionary<int, GameSpriteData> spritesById)
    {
        if (!spritesById.TryGetValue(definition.SpriteId, out GameSpriteData? sprite))
        {
            throw new InvalidDataException(
                $"Prototype animation data references missing sprite {definition.SpriteId}.");
        }

        var banks = new List<GameSpriteDirectionalAnimationBank>
        {
            CreateBank(Normal, definition.Normal),
        };
        if (definition.Action is not null)
        {
            banks.Add(CreateBank(Fire, definition.Action));
        }

        HashSet<int> animationIndices = sprite.Animations
            .Select(animation => animation.Index)
            .ToHashSet();
        int? missingIndex = banks
            .SelectMany(bank => bank.AnimationIndicesByDirection)
            .FirstOrDefault(index => index.HasValue && !animationIndices.Contains(index.Value));
        if (missingIndex.HasValue)
        {
            throw new InvalidDataException(
                $"Prototype animation data references missing animation {missingIndex.Value} " +
                $"in sprite {definition.SpriteId}.");
        }

        return new GameSpriteDirectionalAnimationLayer(definition.SpriteId, banks);
    }

    /// <summary>Creates one non-null 16-direction animation bank.</summary>
    /// <param name="state">The state selecting the bank.</param>
    /// <param name="indices">The animation indices ordered clockwise from north.</param>
    /// <returns>The directional bank.</returns>
    private static GameSpriteDirectionalAnimationBank CreateBank(
        GameSpriteDirectionalAnimationState state,
        IEnumerable<int> indices) =>
        new(state, indices.Select(index => (int?)index));

    /// <summary>One compiled prototype upper animation row.</summary>
    /// <param name="WeaponIndex">The module-table index.</param>
    /// <param name="SpriteId">The upper sprite identifier.</param>
    /// <param name="Normal">The normal animation indices.</param>
    /// <param name="Action">The optional action animation indices.</param>
    private sealed record DefinitionData(
        int WeaponIndex,
        int SpriteId,
        IReadOnlyList<int> Normal,
        IReadOnlyList<int>? Action);
}
