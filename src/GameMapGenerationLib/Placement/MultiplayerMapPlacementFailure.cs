/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

namespace GameMapGenerationLib.Placement;

/// <summary>
/// Classifies why imported terrain could not produce a complete multiplayer layout.
/// </summary>
internal enum MultiplayerMapPlacementFailureKind
{
    None,
    NoStartingLayout,
}

/// <summary>
/// Describes one deterministic multiplayer-layout planning failure.
/// </summary>
/// <param name="Kind">The machine-readable failure category.</param>
/// <param name="Message">The user-facing English explanation.</param>
internal readonly record struct MultiplayerMapPlacementFailure(
    MultiplayerMapPlacementFailureKind Kind,
    string Message)
{
    /// <summary>Gets the value returned after successful planning.</summary>
    internal static MultiplayerMapPlacementFailure None
    {
        get;
    } =
        new(MultiplayerMapPlacementFailureKind.None, string.Empty);
}
