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

namespace GameCoreLib.LevelFiles.Documents;

/// <summary>
/// Provides a JSON-friendly representation of a two-dimensional 32.32 fixed-point vector.
/// </summary>
internal sealed class VectorDocument
{
    /// <summary>
    /// Gets or sets the raw horizontal 32.32 component.
    /// </summary>
    public long XRaw
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the raw vertical 32.32 component.
    /// </summary>
    public long YRaw
    {
        get; set;
    }

    /// <summary>
    /// Converts a fixed-point vector into its JSON document representation.
    /// </summary>
    /// <param name="vector">The runtime vector to convert.</param>
    /// <returns>A document containing both raw vector components.</returns>
    internal static VectorDocument FromVector(FixedVector2 vector) => new()
    {
        XRaw = vector.X.RawValue,
        YRaw = vector.Y.RawValue,
    };
}
