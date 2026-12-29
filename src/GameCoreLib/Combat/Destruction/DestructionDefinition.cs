/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameCoreLib.Combat.Destruction;

/// <summary>Describes the type-specific visual destruction data of one entity definition.</summary>
internal sealed class DestructionDefinition
{
    /// <summary>Gets the stable entity definition identifier.</summary>
    internal int DefinitionId
    {
        get;
    }

    /// <summary>Gets the state-machine family.</summary>
    internal DestructionKind Kind
    {
        get;
    }

    /// <summary>Gets the replacement death sprite, or minus one.</summary>
    internal int ReplacementSpriteId
    {
        get;
    }

    /// <summary>Gets the primary raw death selector, or minus one.</summary>
    internal int PrimaryDeathSelector
    {
        get;
    }

    /// <summary>Gets the alternative raw death selector, or minus one.</summary>
    internal int AlternativeDeathSelector
    {
        get;
    }

    /// <summary>Gets whether flame damage enables the six-step burning path.</summary>
    internal bool SupportsBurningDeath
    {
        get;
    }

    /// <summary>Gets the conservative number of ticks that retains the main death image.</summary>
    internal int VisualDurationTicks
    {
        get;
    }

    /// <summary>Creates one validated destruction definition.</summary>
    internal DestructionDefinition(
        int definitionId,
        DestructionKind kind,
        int replacementSpriteId = -1,
        int primaryDeathSelector = -1,
        int alternativeDeathSelector = -1,
        bool supportsBurningDeath = false,
        int visualDurationTicks = 8)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(definitionId);
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(replacementSpriteId, -1);
        ArgumentOutOfRangeException.ThrowIfLessThan(primaryDeathSelector, -1);
        ArgumentOutOfRangeException.ThrowIfLessThan(alternativeDeathSelector, -1);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(visualDurationTicks);
        DefinitionId = definitionId;
        Kind = kind;
        ReplacementSpriteId = replacementSpriteId;
        PrimaryDeathSelector = primaryDeathSelector;
        AlternativeDeathSelector = alternativeDeathSelector;
        SupportsBurningDeath = supportsBurningDeath;
        VisualDurationTicks = visualDurationTicks;
    }
}
