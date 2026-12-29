/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameCoreLib.Combat.Destruction;

/// <summary>Identifies the type-specific destruction state machine of an entity definition.</summary>
internal enum DestructionKind
{
    /// <summary>Infantry switches to a faction-specific death sprite.</summary>
    Infantry,

    /// <summary>A ground vehicle, beast, or modular chassis explodes and leaves transient debris.</summary>
    GroundUnit,

    /// <summary>A normal aircraft falls when airborne and produces a six-event aftermath.</summary>
    Aircraft,

    /// <summary>The Orion X always uses its special crash path.</summary>
    OrionX,

    /// <summary>A normal stationary building uses the large building explosion.</summary>
    Building,

    /// <summary>A tower, wall, barrier, or trap uses the common explosion callback.</summary>
    SmallStructure,
}
