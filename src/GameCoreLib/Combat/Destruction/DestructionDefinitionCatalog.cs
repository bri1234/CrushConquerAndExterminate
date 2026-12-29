/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Diagnostics.CodeAnalysis;

namespace GameCoreLib.Combat.Destruction;

/// <summary>Provides destruction metadata by definition.</summary>
internal static class DestructionDefinitionCatalog
{
    /// <summary>The definition of the Orion X, which always uses its special crash path.</summary>
    internal const int OrionXDefinitionId = 147;

    /// <summary>The definition of the transport aircraft.</summary>
    internal const int TransportAircraftDefinitionId = 155;

    private const int InfantryDurationTicks = 11;

    private static readonly IReadOnlyDictionary<int, DestructionDefinition> Definitions =
        CreateDefinitions().ToDictionary(definition => definition.DefinitionId);

    /// <summary>Gets a required destruction definition.</summary>
    /// <param name="definitionId">The entity-definition identifier.</param>
    /// <returns>The matching destruction definition.</returns>
    internal static DestructionDefinition Get(int definitionId) => Definitions[definitionId];

    /// <summary>Tries to get the destruction definition of an entity.</summary>
    /// <param name="definitionId">The entity-definition identifier.</param>
    /// <param name="definition">Receives the matching definition.</param>
    /// <returns>Whether the definition has a supported destruction path.</returns>
    internal static bool TryGet(
        int definitionId,
        [NotNullWhen(true)] out DestructionDefinition? definition) =>
        Definitions.TryGetValue(definitionId, out definition);

    /// <summary>Creates the type and infantry-selector table.</summary>
    private static IEnumerable<DestructionDefinition> CreateDefinitions()
    {
        yield return Infantry(6, 207, 0x5C, 0x00, true);
        yield return Infantry(7, 54, 0x80, 0x00, true);
        yield return Infantry(8, 133, 0x30, -1, false);
        yield return Infantry(9, 207, 0x68, 0x00, true);
        yield return Infantry(10, 54, 0x5C, 0x00, true);
        yield return Infantry(11, 133, 0x58, -1, false);
        yield return Infantry(12, 207, 0x40, 0x00, true);
        yield return Infantry(13, 54, 0x34, 0x00, true);
        yield return Infantry(14, 133, 0xC8, -1, false);
        yield return Infantry(15, 207, 0x128, 0x00, true);
        yield return Infantry(16, 54, 0xB0, 0x00, true);
        yield return Infantry(17, 133, 0x80, -1, false);
        yield return Infantry(18, 207, -1, 0x00, true);
        yield return Infantry(19, 54, 0xDC, 0x00, true);
        yield return Infantry(20, 133, 0x00, -1, false);
        yield return Infantry(21, 207, 0x1A4, 0x00, true);
        yield return Infantry(22, 54, 0x108, 0x00, true);
        yield return Infantry(23, 133, 0xF8, -1, false);
        yield return Infantry(24, 207, -1, 0x00, true);
        yield return Infantry(25, 54, -1, 0x00, true);
        yield return Infantry(26, 133, -1, -1, false);
        yield return Infantry(27, 54, -1, 0x00, true);
        yield return Infantry(28, 207, 0x1A4, 0x00, true);
        yield return Infantry(29, 54, 0x108, 0x00, true);

        foreach (int definitionId in Enumerable.Range(42, 30).Concat(Enumerable.Range(133, 9)))
        {
            yield return new DestructionDefinition(definitionId, DestructionKind.GroundUnit);
        }

        foreach (int definitionId in Enumerable.Range(124, 9).Append(TransportAircraftDefinitionId))
        {
            yield return new DestructionDefinition(definitionId, DestructionKind.Aircraft);
        }

        yield return new DestructionDefinition(OrionXDefinitionId, DestructionKind.OrionX);

        foreach (int definitionId in Enumerable.Range(72, 31))
        {
            yield return new DestructionDefinition(definitionId, DestructionKind.Building);
        }

        foreach (int definitionId in Enumerable.Range(103, 18))
        {
            yield return new DestructionDefinition(definitionId, DestructionKind.SmallStructure);
        }
    }

    /// <summary>Creates one infantry definition with a shared visual duration.</summary>
    private static DestructionDefinition Infantry(
        int definitionId,
        int replacementSpriteId,
        int primarySelector,
        int alternativeSelector,
        bool supportsBurningDeath) =>
        new(
            definitionId,
            DestructionKind.Infantry,
            replacementSpriteId,
            primarySelector,
            alternativeSelector,
            supportsBurningDeath,
            InfantryDurationTicks);
}
