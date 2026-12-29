/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameCoreLib.Entity;

/// <summary>
/// Identifies the visual cause selected when an entity receives lethal damage.
/// </summary>
public enum EntityDeathCause
{
    /// <summary>A normal weapon, wreckage blast, or other ordinary hit destroyed the entity.</summary>
    Normal,

    /// <summary>A flame weapon selected the alternative burning death path.</summary>
    Burning,

    /// <summary>A moving vehicle crushed the entity.</summary>
    Crushing,
}
