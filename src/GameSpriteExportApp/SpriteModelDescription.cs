/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameSpriteExportApp;

/// <summary>Identifies a model represented by a sprite and preserves its assembly hints.</summary>
/// <param name="DefinitionId">The entity-definition identifier, or null for a prototype module.</param>
/// <param name="ModuleIndex">The prototype module index, or null for an entity.</param>
/// <param name="Name">The display name from the game catalogs.</param>
/// <param name="Type">The model type, independent of the coarse sprite classification.</param>
/// <param name="ComponentRole">Whether this sprite is the primary body, secondary component, or module.</param>
/// <param name="PrimarySpriteId">The body sprite identifier.</param>
/// <param name="SecondarySpriteId">The attached component sprite identifier, if any.</param>
/// <param name="SecondarySpriteBehindPrimary">Whether the attached component is drawn behind the body.</param>
/// <param name="ModelingHints">Known footprint, movement, and building-state information.</param>
internal sealed record SpriteModelDescription(
    int? DefinitionId,
    int? ModuleIndex,
    string Name,
    string Type,
    string ComponentRole,
    int PrimarySpriteId,
    int? SecondarySpriteId,
    bool SecondarySpriteBehindPrimary,
    object ModelingHints);
