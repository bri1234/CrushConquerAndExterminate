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

using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Production;

/// <summary>
/// Resolves the eight modifier-selected mobile units available to debug hotkeys.
/// </summary>
public static class DebugUnitSpawnCatalog
{
    /// <summary>The number of variants addressable by three modifier bits.</summary>
    public const int VariantCount = 8;

    /// <summary>
    /// Gets one debug unit, preferring all matching definitions of the player's faction.
    /// </summary>
    /// <param name="preferredFaction">The local player's faction.</param>
    /// <param name="kind">The requested mobile-unit category.</param>
    /// <param name="variantIndex">The modifier bit mask from zero through seven.</param>
    /// <returns>The selected regular unit product.</returns>
    public static ProductionDefinition GetProduct(
        GameSpriteFaction preferredFaction,
        ProductionProductKind kind,
        int variantIndex)
    {
        if ((uint)variantIndex >= VariantCount)
        {
            throw new ArgumentOutOfRangeException(nameof(variantIndex));
        }

        ProductionDefinition[] products = GetProducts(preferredFaction, kind);
        if (products.Length < VariantCount)
        {
            throw new InvalidOperationException(
                $"The debug unit category {kind} has fewer than {VariantCount} variants.");
        }

        return products[variantIndex];
    }

    /// <summary>
    /// Determines whether a definition belongs to the modifier-addressable debug unit set.
    /// </summary>
    /// <param name="preferredFaction">The player faction defining the preferred order.</param>
    /// <param name="definitionId">The unit definition identifier to test.</param>
    /// <returns><see langword="true"/> when one modifier combination selects the definition.</returns>
    public static bool Contains(GameSpriteFaction preferredFaction, int definitionId)
    {
        if (!ProductionDefinitionCatalog.TryGet(definitionId, out ProductionDefinition? product) ||
            !IsSupportedKind(product.Kind))
        {
            return false;
        }

        return GetProducts(preferredFaction, product.Kind)
            .Take(VariantCount)
            .Any(candidate => candidate.DefinitionId == definitionId);
    }

    /// <summary>
    /// Gets the player's faction-specific building required for one debug unit category.
    /// </summary>
    /// <param name="faction">The player faction owning the producer.</param>
    /// <param name="kind">The requested mobile-unit category.</param>
    /// <returns>The required building definition identifier.</returns>
    public static int GetProducerDefinitionId(
        GameSpriteFaction faction,
        ProductionProductKind kind)
    {
        ValidateKind(kind);
        return ProductionDefinitionCatalog.All.First(product =>
            product.Faction == faction &&
            product.Kind == kind).ProducerDefinitionId;
    }

    /// <summary>
    /// Orders regular combat units with the preferred faction first and stable identifiers second.
    /// </summary>
    private static ProductionDefinition[] GetProducts(
        GameSpriteFaction preferredFaction,
        ProductionProductKind kind)
    {
        ValidateKind(kind);
        return ProductionDefinitionCatalog.All
            .Where(product => product.Kind == kind)
            .Where(product => kind != ProductionProductKind.Vehicle ||
                UnitDefinitionCatalog.Get(product.DefinitionId).CanAttack)
            .OrderBy(product => product.Faction == preferredFaction ? 0 : 1)
            .ThenBy(product => product.Faction)
            .ThenBy(product => product.DefinitionId)
            .ToArray();
    }

    /// <summary>
    /// Rejects building and prototype categories that have no direct debug hotkey.
    /// </summary>
    private static void ValidateKind(ProductionProductKind kind)
    {
        if (!IsSupportedKind(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    /// <summary>
    /// Determines whether a product kind is supported by one of the three debug hotkeys.
    /// </summary>
    private static bool IsSupportedKind(ProductionProductKind kind) =>
        kind is ProductionProductKind.Infantry or
            ProductionProductKind.Vehicle or
            ProductionProductKind.Aircraft;
}
