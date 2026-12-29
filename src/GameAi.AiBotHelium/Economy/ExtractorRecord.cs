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

namespace GameAi.AiBotHelium.Economy;

/// <summary>Tracks an extractor, its power station and the tankers assigned to the route.</summary>
/// <param name="extractorId">The oil extractor.</param>
internal sealed class ExtractorRecord(Guid extractorId)
{
    /// <summary>Gets the oil extractor.</summary>
    public Guid ExtractorId
    {
        get;
    } = extractorId;

    /// <summary>Gets or sets the power station paired with the extractor, or null while it has none.</summary>
    public Guid? PowerStationId
    {
        get;
        set;
    }

    /// <summary>Gets or sets the number of tankers the extractor needs, 2 to 5.</summary>
    public int TankerTarget
    {
        get;
        set;
    }

    /// <summary>Gets or sets the number of own tankers that shuttle from the extractor in this decision.</summary>
    public int TankerCount
    {
        get;
        set;
    }

    /// <summary>Gets or sets whether the source is exhausted and the extractor is recycled.</summary>
    public bool IsDormant
    {
        get;
        set;
    }
}
