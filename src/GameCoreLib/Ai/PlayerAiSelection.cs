/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

namespace GameCoreLib.Ai;

/// <summary>
/// Selects one computer-player implementation and an optional configuration owned by it.
/// </summary>
/// <remarks>
/// The factory identifier chooses the implementation assembly. The configuration identifier is
/// deliberately opaque to the game core and may name a personality, genome, or other preset.
/// </remarks>
public sealed class PlayerAiSelection
{
    /// <summary>The factory identifier used when older data contains no explicit selection.</summary>
    public const string LegacyDefaultFactoryId = "argon";

    /// <summary>Gets the selection used for legacy lobby and save-game data.</summary>
    public static PlayerAiSelection LegacyDefault { get; } = new(LegacyDefaultFactoryId);

    /// <summary>Gets the stable identifier of the selected factory.</summary>
    public string FactoryId
    {
        get;
    }

    /// <summary>Gets the optional factory-specific configuration identifier.</summary>
    public string? ConfigurationId
    {
        get;
    }

    /// <summary>
    /// Creates a computer-player selection.
    /// </summary>
    /// <param name="factoryId">The stable identifier of the selected factory.</param>
    /// <param name="configurationId">
    /// The optional identifier of a configuration understood by that factory.
    /// </param>
    public PlayerAiSelection(string factoryId, string? configurationId = null)
    {
        if (string.IsNullOrWhiteSpace(factoryId))
        {
            throw new ArgumentException(
                "A computer-player selection requires a non-empty factory identifier.",
                nameof(factoryId));
        }

        if (configurationId is not null && string.IsNullOrWhiteSpace(configurationId))
        {
            throw new ArgumentException(
                "A computer-player configuration identifier must be non-empty or null.",
                nameof(configurationId));
        }

        FactoryId = factoryId;
        ConfigurationId = configurationId;
    }
}
