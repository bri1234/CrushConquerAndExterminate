/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameCoreLib.Entity;

/// <summary>
/// Identifies the deterministic stage of an entity's destruction sequence.
/// </summary>
public enum DestructionPhase
{
    /// <summary>The entity has no active destruction sequence.</summary>
    None,

    /// <summary>Lethal damage was applied and type-specific initialization is pending.</summary>
    Pending,

    /// <summary>An infantry death animation is playing.</summary>
    InfantryDeath,

    /// <summary>An infantry unit is completing its burning stagger.</summary>
    InfantryBurning,

    /// <summary>A ground unit's explosion and optional final image are completing.</summary>
    GroundUnitDeath,

    /// <summary>A stationary structure's destruction effects are running.</summary>
    StructureDeath,

    /// <summary>The entity has completed its visible destruction sequence.</summary>
    Complete,
}
