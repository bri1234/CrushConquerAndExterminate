/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameCoreLib.Headless;

/// <summary>Defines the deterministic force created for every player before the first tick.</summary>
public enum HeadlessStartingForce
{
    /// <summary>Creates the regular mobile headquarters, extractor, and two infantry units.</summary>
    Standard,

    /// <summary>Creates an operational headquarters, extractor, and two infantry units.</summary>
    DeployedBase,

    /// <summary>Creates infantry and vehicle producers without any headquarters.</summary>
    ProducersWithoutHeadquarters,

    /// <summary>Creates only two infantry units and therefore no production capability.</summary>
    UnitsWithoutProducers,
}
