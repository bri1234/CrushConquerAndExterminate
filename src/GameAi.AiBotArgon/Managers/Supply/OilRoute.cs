/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Numerics;

namespace GameAi.AiBotArgon.Managers.Supply;

/// <summary>Describes one extractor and the power station and tankers currently serving it.</summary>
internal sealed record OilRoute(AiStructureObservation Extractor, AiStructureObservation? PowerStation,
    int TankerCount)
{
    /// <summary>Gets the most tankers the skill level allows on one route.</summary>
    internal int MaximumTankers { get; init; } = int.MaxValue;

    /// <summary>Gets the desired tanker count for the distance between the buildings, at most the maximum.</summary>
    internal int DesiredTankers => PowerStation is null
        ? 0
        : Math.Min(MaximumTankers, GetDesiredTankers(Extractor.Position, PowerStation.Position));

    /// <summary>Sizes a tanker fleet for one route using the game's 2-to-5-tanker range.</summary>
    /// <param name="extractor">The extractor position.</param>
    /// <param name="powerStation">The power station position.</param>
    /// <returns>The desired number of tankers.</returns>
    private static int GetDesiredTankers(FixedVector2 extractor, FixedVector2 powerStation)
    {
        long pixels = (Math.Abs(extractor.X.RawValue - powerStation.X.RawValue) +
            Math.Abs(extractor.Y.RawValue - powerStation.Y.RawValue)) >> Fixed64.FractionalBits;
        return (int)Math.Clamp(pixels / 96, 2, 5);
    }
}
