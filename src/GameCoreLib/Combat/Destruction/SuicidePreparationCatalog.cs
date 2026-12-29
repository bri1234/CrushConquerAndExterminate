/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameCoreLib.Combat.Destruction;

/// <summary>Provides the direct self-destruction sequences recovered for definitions 24 to 26.</summary>
internal static class SuicidePreparationCatalog
{
    /// <summary>Gets the raw selector and visible duration of one suicide unit.</summary>
    /// <param name="definitionId">The suicide infantry definition identifier.</param>
    /// <returns>The raw MOBD selector and its simulation-tick duration.</returns>
    internal static (int RawSelector, int DurationTicks) Get(int definitionId) => definitionId switch
    {
        24 => (0x168, 12),
        25 => (0x100, 2),
        26 => (0x180, 6),
        _ => throw new ArgumentOutOfRangeException(nameof(definitionId)),
    };

    /// <summary>Gets whether a definition uses the special preparation path.</summary>
    /// <param name="definitionId">The unit definition identifier.</param>
    /// <returns>Whether the identifier is 24, 25, or 26.</returns>
    internal static bool Contains(int definitionId) => definitionId is >= 24 and <= 26;

    /// <summary>Tries to get the preparation sequence of one definition.</summary>
    /// <param name="definitionId">The unit definition identifier.</param>
    /// <param name="rawSelector">Receives the raw MOBD selector, or minus one.</param>
    /// <param name="durationTicks">Receives the visible duration, or zero.</param>
    /// <returns>Whether the definition has a recovered preparation sequence.</returns>
    internal static bool TryGet(int definitionId, out int rawSelector, out int durationTicks)
    {
        if (!Contains(definitionId))
        {
            rawSelector = -1;
            durationTicks = 0;
            return false;
        }

        (rawSelector, durationTicks) = Get(definitionId);
        return true;
    }
}
